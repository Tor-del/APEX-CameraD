#include "pch.h"
#include <shlobj.h>
#include <KnownFolders.h>
#include "FrameChannel.h"
void FrameChannel::Close(){if(view)UnmapViewOfFile(view);if(mapping)CloseHandle(mapping);if(handle!=INVALID_HANDLE_VALUE)CloseHandle(handle);if(mutex)CloseHandle(mutex);view=nullptr;mapping=mutex=nullptr;handle=INVALID_HANDLE_VALUE;}
void FrameChannel::Configure(IMFAttributes* attrs){
    wil::unique_cotaskmem_string path,name;UINT32 count=0;
    if(SUCCEEDED(attrs->GetAllocatedString(APEX_CHANNEL_FILE,&path,&count))&&SUCCEEDED(attrs->GetAllocatedString(APEX_CHANNEL_MUTEX,&name,&count))){file=path.get();mutexName=name.get();}
}
bool FrameChannel::Open(){
    if(view)return true;auto now=GetTickCount64();if(now<retry)return false;retry=now+1000;
    PWSTR data=nullptr;if(FAILED(SHGetKnownFolderPath(FOLDERID_ProgramData,0,nullptr,&data)))return false;std::wstring root=std::wstring(data)+L"\\APEX CameraD\\channels\\";CoTaskMemFree(data);
    if(file.size()<root.size()||_wcsnicmp(file.c_str(),root.c_str(),root.size())!=0||file.find(L"..")!=std::wstring::npos||file.find(L':',3)!=std::wstring::npos)return false;
    auto slash=file.find_last_of(L'\\');if(slash==std::wstring::npos)return false;auto token=file.substr(slash+1);if(token.size()!=68||token.substr(64)!=L".bin"||token.substr(0,64).find_first_not_of(L"0123456789abcdef")!=std::wstring::npos||mutexName!=L"Global\\APEXCameraD.Video."+token.substr(0,64))return false;
    handle=CreateFileW(file.c_str(),GENERIC_READ|GENERIC_WRITE,FILE_SHARE_READ|FILE_SHARE_WRITE|FILE_SHARE_DELETE,nullptr,OPEN_EXISTING,FILE_FLAG_OPEN_REPARSE_POINT,nullptr);if(handle==INVALID_HANDLE_VALUE)return false;
    BY_HANDLE_FILE_INFORMATION info{};LARGE_INTEGER bytes{};if(!GetFileInformationByHandle(handle,&info)||(info.dwFileAttributes&FILE_ATTRIBUTE_REPARSE_POINT)||!GetFileSizeEx(handle,&bytes)||bytes.QuadPart!=64+3840LL*2160*4){Close();return false;}
    wchar_t actual[32768];DWORD chars=GetFinalPathNameByHandleW(handle,actual,32768,FILE_NAME_NORMALIZED);std::wstring expected=L"\\\\?\\"+file;if(!chars||chars>=32768||_wcsicmp(actual,expected.c_str())){Close();return false;}
    mapping=CreateFileMappingW(handle,nullptr,PAGE_READWRITE,0,0,nullptr);if(!mapping){Close();return false;}view=static_cast<BYTE*>(MapViewOfFile(mapping,FILE_MAP_READ|FILE_MAP_WRITE,0,0,0));mutex=OpenMutexW(SYNCHRONIZE|MUTEX_MODIFY_STATE,FALSE,mutexName.c_str());if(!view||!mutex){Close();return false;}return true;
}
void FrameChannel::Copy(BYTE* out,DWORD length,LONG pitch,UINT width,UINT height){
    if(!out||abs(pitch)<static_cast<LONG>(width*4)||length<static_cast<ULONGLONG>(abs(pitch))*height)return;
    auto black=[&]{for(UINT y=0;y<height;y++)memset(out+static_cast<ptrdiff_t>(y)*pitch,0,width*4);};
    if(!Open()){black();return;}
    // Heartbeat must not disappear just because the producer is writing.
    InterlockedExchange64(reinterpret_cast<volatile LONG64*>(view+32),GetTickCount64());
    DWORD wait=WaitForSingleObject(mutex,0);
    if(wait==WAIT_OBJECT_0||wait==WAIT_ABANDONED){
        auto header=reinterpret_cast<const UINT32*>(view);UINT w=header[2],h=header[3];size_t bytes=64;
        if(w>0&&h>0&&w<=3840&&h<=3840&&static_cast<ULONGLONG>(w)*h<=3840ULL*2160&&header[4]==w*h*4)bytes+=static_cast<size_t>(w)*h*4;
        try{snapshot.resize(bytes);memcpy(snapshot.data(),view,bytes);}catch(...){ReleaseMutex(mutex);throw;}
        ReleaseMutex(mutex);
        RenderSnapshot(snapshot.data(),snapshot.size(),out,length,pitch,width,height);
    }else RenderSnapshot(nullptr,0,out,length,pitch,width,height);
}
void FrameChannel::RenderSnapshot(const BYTE* packet,size_t bytes,BYTE* out,DWORD length,LONG pitch,UINT width,UINT height){
    if(!out||abs(pitch)<static_cast<LONG>(width*4)||length<static_cast<ULONGLONG>(abs(pitch))*height)return;
    if(packet){
        ULONGLONG captured=bytes>=64?*reinterpret_cast<const ULONGLONG*>(packet+24):0;
        if(!captured||captured!=cachedTime||width!=cachedWidth||height!=cachedHeight){
            cachedPixels.resize(static_cast<size_t>(width)*height*4);
            if(CopyPixels(packet,bytes,cachedPixels.data(),static_cast<DWORD>(cachedPixels.size()),width*4,width,height)){cachedTime=captured;cachedWidth=width;cachedHeight=height;}else{cachedTime=0;cachedPixels.clear();}
        }
    }
    auto now=GetTickCount64();bool valid=cachedTime&&now>=cachedTime&&now-cachedTime<=1000&&width==cachedWidth&&height==cachedHeight;
    for(UINT y=0;y<height;y++){auto row=out+static_cast<ptrdiff_t>(y)*pitch;if(valid)memcpy(row,cachedPixels.data()+static_cast<size_t>(y)*width*4,width*4);else memset(row,0,width*4);}
}

bool FrameChannel::CopyPixels(const BYTE* input,size_t bytes,BYTE* out,DWORD length,LONG pitch,UINT width,UINT height){
    if(!input||bytes<64||!out||abs(pitch)<static_cast<LONG>(width*4)||length<static_cast<ULONGLONG>(abs(pitch))*height)return false;
    for(UINT y=0;y<height;y++)memset(out+static_cast<ptrdiff_t>(y)*pitch,0,width*4);
    auto header=reinterpret_cast<const UINT32*>(input);auto captured=*reinterpret_cast<const ULONGLONG*>(input+24);
    if(header[0]!=0x44585041||header[1]!=1)return false;UINT w=header[2],h=header[3];auto now=GetTickCount64();if(w<1||h<1||w>3840||h>3840||static_cast<ULONGLONG>(w)*h>3840ULL*2160||header[4]!=w*h*4||64ULL+w*h*4>bytes||!captured||now<captured||now-captured>1000)return false;
    float scale=(std::min)(width/static_cast<float>(w),height/static_cast<float>(h));UINT dw=(std::max)(1u,static_cast<UINT>(w*scale)),dh=(std::max)(1u,static_cast<UINT>(h*scale));UINT ox=(width-dw)/2,oy=(height-dh)/2;const BYTE* pixels=input+64;
    for(UINT y=0;y<dh;y++){auto row=out+static_cast<ptrdiff_t>(y+oy)*pitch+ox*4;UINT sy=(std::min)(h-1,static_cast<UINT>(y/scale));for(UINT x=0;x<dw;x++){UINT sx=(std::min)(w-1,static_cast<UINT>(x/scale));auto src=pixels+(static_cast<size_t>(sy)*w+sx)*4;UINT alpha=src[3];for(int c=0;c<3;c++)row[x*4+c]=static_cast<BYTE>((src[c]*alpha+127)/255);row[x*4+3]=255;}}
    return true;
}
