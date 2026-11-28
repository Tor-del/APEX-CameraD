#include "pch.h"
#include "FrameChannel.h"
struct Controller {
    wil::com_ptr_nothrow<IMFVirtualCamera> camera;
    CO_MTA_USAGE_COOKIE cookie=nullptr;bool mf=false;
    ~Controller(){if(camera){camera->Stop();camera->Remove();camera->Shutdown();camera.reset();}if(mf)MFShutdown();if(cookie)CoDecrementMTAUsage(cookie);}
};
extern "C" HRESULT __stdcall ApexVcamStart(const wchar_t* file,const wchar_t* mutexName,UINT width,UINT height,UINT fps,void** result) noexcept try {
    RETURN_HR_IF_NULL(E_POINTER,result);*result=nullptr;RETURN_HR_IF(E_INVALIDARG,width<2||height<2||width>3840||height>3840||width%2||height%2||static_cast<ULONGLONG>(width)*height>3840ULL*2160||fps<1||fps>60);RETURN_HR_IF_NULL(E_INVALIDARG,file);RETURN_HR_IF_NULL(E_INVALIDARG,mutexName);
    HRESULT apartment=CoInitializeEx(nullptr,COINIT_MULTITHREADED);if(FAILED(apartment))return apartment;auto uninit=wil::scope_exit([]{CoUninitialize();});auto owner=std::make_unique<Controller>();
    RETURN_IF_FAILED(CoIncrementMTAUsage(&owner->cookie));RETURN_IF_FAILED(MFStartup(MF_VERSION,MFSTARTUP_LITE));owner->mf=true;
    RETURN_IF_FAILED(MFCreateVirtualCamera(MFVirtualCameraType_SoftwareCameraSource,MFVirtualCameraLifetime_Session,MFVirtualCameraAccess_CurrentUser,L"APEX CameraD",L"{D7F90BB3-C29C-4F31-A7DD-79F40334B106}",nullptr,0,&owner->camera));
    RETURN_IF_FAILED(owner->camera->SetString(APEX_CHANNEL_FILE,file));RETURN_IF_FAILED(owner->camera->SetString(APEX_CHANNEL_MUTEX,mutexName));RETURN_IF_FAILED(owner->camera->SetUINT32(APEX_OUTPUT_WIDTH,width));RETURN_IF_FAILED(owner->camera->SetUINT32(APEX_OUTPUT_HEIGHT,height));RETURN_IF_FAILED(owner->camera->SetUINT32(APEX_OUTPUT_FPS,fps));RETURN_IF_FAILED(owner->camera->Start(nullptr));*result=owner.release();return S_OK;
} CATCH_RETURN()
extern "C" void __stdcall ApexVcamStop(void* handle) noexcept {HRESULT hr=CoInitializeEx(nullptr,COINIT_MULTITHREADED);delete static_cast<Controller*>(handle);if(SUCCEEDED(hr))CoUninitialize();}
extern "C" HRESULT __stdcall ApexVcamTestSource() noexcept try {
    HRESULT hr=CoInitializeEx(nullptr,COINIT_MULTITHREADED);RETURN_IF_FAILED(hr);auto co=wil::scope_exit([]{CoUninitialize();});RETURN_IF_FAILED(MFStartup(MF_VERSION));auto mf=wil::scope_exit([]{MFShutdown();});
    auto activate=winrt::make_self<winrt::WindowsSample::implementation::VirtualCameraMediaSourceActivate>();RETURN_IF_FAILED(activate->Initialize());wil::com_ptr_nothrow<IMFMediaSource> source;RETURN_IF_FAILED(activate->ActivateObject(IID_PPV_ARGS(&source)));auto close=wil::scope_exit([&]{source->Shutdown();});wil::com_ptr_nothrow<IMFPresentationDescriptor> descriptor;RETURN_IF_FAILED(source->CreatePresentationDescriptor(&descriptor));DWORD streams=0;RETURN_IF_FAILED(descriptor->GetStreamDescriptorCount(&streams));RETURN_HR_IF(E_UNEXPECTED,streams!=1);BOOL selected=FALSE;wil::com_ptr_nothrow<IMFStreamDescriptor> stream;RETURN_IF_FAILED(descriptor->GetStreamDescriptorByIndex(0,&selected,&stream));wil::com_ptr_nothrow<IMFMediaTypeHandler> types;RETURN_IF_FAILED(stream->GetMediaTypeHandler(&types));DWORD count=0;RETURN_IF_FAILED(types->GetMediaTypeCount(&count));RETURN_HR_IF(E_UNEXPECTED,count!=2);return S_OK;
} CATCH_RETURN()
extern "C" HRESULT __stdcall ApexVcamTestChannel(BYTE* buffer,DWORD bytes,BOOL nv12) noexcept try {
    RETURN_HR_IF_NULL(E_POINTER,buffer);HRESULT co=CoInitializeEx(nullptr,COINIT_MULTITHREADED);RETURN_IF_FAILED(co);auto apartment=wil::scope_exit([]{CoUninitialize();});RETURN_IF_FAILED(MFStartup(MF_VERSION));auto shutdown=wil::scope_exit([]{MFShutdown();});wil::com_ptr_nothrow<IMFMediaType> type;RETURN_IF_FAILED(MFCreateMediaType(&type));type->SetGUID(MF_MT_MAJOR_TYPE,MFMediaType_Video);type->SetGUID(MF_MT_SUBTYPE,nv12?MFVideoFormat_NV12:MFVideoFormat_RGB32);MFSetAttributeSize(type.get(),MF_MT_FRAME_SIZE,1280,720);SimpleFrameGenerator generator;RETURN_IF_FAILED(generator.Initialize(type.get()));return generator.CreateFrame(buffer,bytes,nv12?1280:1280*4,0x00ffffff);
} CATCH_RETURN()

extern "C" HRESULT __stdcall ApexVcamTestFrame(const BYTE* input,DWORD inputBytes,BYTE* output,DWORD outputBytes) noexcept {return FrameChannel::CopyPixels(input,inputBytes,output,outputBytes,16,4,2)?S_OK:S_FALSE;}
extern "C" HRESULT __stdcall ApexVcamTestCache(const BYTE* input,DWORD inputBytes) noexcept try {
    FrameChannel channel;BYTE first[32]{},busy[32]{},empty[32]{};channel.RenderSnapshot(input,inputBytes,first,32,16,4,2);channel.RenderSnapshot(nullptr,0,busy,32,16,4,2);
    RETURN_HR_IF(E_UNEXPECTED,memcmp(first,busy,32)!=0);
    BYTE cleared[64]{};channel.RenderSnapshot(cleared,64,empty,32,16,4,2);channel.RenderSnapshot(nullptr,0,busy,32,16,4,2);
    for(int i=0;i<32;i++)RETURN_HR_IF(E_UNEXPECTED,empty[i]!=0||busy[i]!=0);return S_OK;
} CATCH_RETURN()

// Exercise the actual source -> stream -> generator path. Enumeration alone
// cannot detect recursive source-lock acquisition during stream startup.
extern "C" HRESULT __stdcall ApexVcamTestStream(const wchar_t* file,const wchar_t* mutexName,BOOL nv12,UINT width,UINT height,UINT fps,BYTE* pixels,DWORD bytes) noexcept try {
    RETURN_HR_IF_NULL(E_POINTER,pixels);HRESULT co=CoInitializeEx(nullptr,COINIT_MULTITHREADED);RETURN_IF_FAILED(co);auto apartment=wil::scope_exit([]{CoUninitialize();});RETURN_IF_FAILED(MFStartup(MF_VERSION));auto mf=wil::scope_exit([]{MFShutdown();});
    auto activate=winrt::make_self<winrt::WindowsSample::implementation::VirtualCameraMediaSourceActivate>();RETURN_IF_FAILED(activate->Initialize());RETURN_IF_FAILED(activate->SetString(APEX_CHANNEL_FILE,file));RETURN_IF_FAILED(activate->SetString(APEX_CHANNEL_MUTEX,mutexName));RETURN_IF_FAILED(activate->SetUINT32(APEX_OUTPUT_WIDTH,width));RETURN_IF_FAILED(activate->SetUINT32(APEX_OUTPUT_HEIGHT,height));RETURN_IF_FAILED(activate->SetUINT32(APEX_OUTPUT_FPS,fps));
    wil::com_ptr_nothrow<IMFMediaSource> source;RETURN_IF_FAILED(activate->ActivateObject(IID_PPV_ARGS(&source)));auto close=wil::scope_exit([&]{source->Shutdown();});
    wil::com_ptr_nothrow<IMFPresentationDescriptor> presentation;RETURN_IF_FAILED(source->CreatePresentationDescriptor(&presentation));BOOL selected=FALSE;wil::com_ptr_nothrow<IMFStreamDescriptor> descriptor;RETURN_IF_FAILED(presentation->GetStreamDescriptorByIndex(0,&selected,&descriptor));RETURN_IF_FAILED(presentation->SelectStream(0));wil::com_ptr_nothrow<IMFMediaTypeHandler> types;RETURN_IF_FAILED(descriptor->GetMediaTypeHandler(&types));wil::com_ptr_nothrow<IMFMediaType> type;RETURN_IF_FAILED(types->GetMediaTypeByIndex(nv12?0:1,&type));RETURN_IF_FAILED(types->SetCurrentMediaType(type.get()));
    wil::com_ptr_nothrow<IMFVideoSampleAllocator> allocator;RETURN_IF_FAILED(MFCreateVideoSampleAllocatorEx(IID_PPV_ARGS(&allocator)));wil::com_ptr_nothrow<IMFSampleAllocatorControl> control;RETURN_IF_FAILED(source->QueryInterface(IID_PPV_ARGS(&control)));RETURN_IF_FAILED(control->SetDefaultAllocator(0,allocator.get()));
    wil::unique_prop_variant position;RETURN_IF_FAILED(source->Start(presentation.get(),nullptr,&position));
    wil::com_ptr_nothrow<IMFMediaStream> stream;
    for(int i=0;i<8&&!stream;i++){wil::com_ptr_nothrow<IMFMediaEvent> event;RETURN_IF_FAILED(source->GetEvent(MF_EVENT_FLAG_NO_WAIT,&event));MediaEventType kind;RETURN_IF_FAILED(event->GetType(&kind));if(kind==MENewStream){wil::unique_prop_variant value;RETURN_IF_FAILED(event->GetValue(&value));RETURN_IF_FAILED(value.punkVal->QueryInterface(IID_PPV_ARGS(&stream)));}}
    RETURN_HR_IF_NULL(E_UNEXPECTED,stream);RETURN_IF_FAILED(stream->RequestSample(nullptr));wil::com_ptr_nothrow<IMFSample> sample;
    for(int i=0;i<8&&!sample;i++){wil::com_ptr_nothrow<IMFMediaEvent> event;RETURN_IF_FAILED(stream->GetEvent(MF_EVENT_FLAG_NO_WAIT,&event));MediaEventType kind;RETURN_IF_FAILED(event->GetType(&kind));if(kind==MEMediaSample){wil::unique_prop_variant value;RETURN_IF_FAILED(event->GetValue(&value));RETURN_IF_FAILED(value.punkVal->QueryInterface(IID_PPV_ARGS(&sample)));}}
    RETURN_HR_IF_NULL(E_UNEXPECTED,sample);LONGLONG duration=0;RETURN_IF_FAILED(sample->GetSampleDuration(&duration));RETURN_HR_IF(E_UNEXPECTED,duration!=10000000LL/fps);UINT actualWidth=0,actualHeight=0;RETURN_IF_FAILED(MFGetAttributeSize(type.get(),MF_MT_FRAME_SIZE,&actualWidth,&actualHeight));RETURN_HR_IF(E_UNEXPECTED,width!=actualWidth||height!=actualHeight);wil::com_ptr_nothrow<IMFMediaBuffer> buffer;RETURN_IF_FAILED(sample->GetBufferByIndex(0,&buffer));wil::com_ptr_nothrow<IMF2DBuffer> image;RETURN_IF_FAILED(buffer->QueryInterface(IID_PPV_ARGS(&image)));RETURN_IF_FAILED(image->ContiguousCopyTo(pixels,bytes));RETURN_IF_FAILED(source->Stop());return S_OK;
} CATCH_RETURN()
