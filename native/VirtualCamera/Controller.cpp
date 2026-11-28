#include "pch.h"
#include "FrameChannel.h"
struct Controller {
    wil::com_ptr_nothrow<IMFVirtualCamera> camera;
    CO_MTA_USAGE_COOKIE cookie=nullptr;bool mf=false;
    ~Controller(){if(camera){camera->Stop();camera->Remove();camera->Shutdown();camera.reset();}if(mf)MFShutdown();if(cookie)CoDecrementMTAUsage(cookie);}
};
extern "C" HRESULT __stdcall ApexVcamStart(const wchar_t* file,const wchar_t* mutexName,void** result) noexcept try {
    RETURN_HR_IF_NULL(E_POINTER,result);*result=nullptr;RETURN_HR_IF_NULL(E_INVALIDARG,file);RETURN_HR_IF_NULL(E_INVALIDARG,mutexName);
    HRESULT apartment=CoInitializeEx(nullptr,COINIT_MULTITHREADED);if(FAILED(apartment))return apartment;auto uninit=wil::scope_exit([]{CoUninitialize();});auto owner=std::make_unique<Controller>();
    RETURN_IF_FAILED(CoIncrementMTAUsage(&owner->cookie));RETURN_IF_FAILED(MFStartup(MF_VERSION,MFSTARTUP_LITE));owner->mf=true;
    RETURN_IF_FAILED(MFCreateVirtualCamera(MFVirtualCameraType_SoftwareCameraSource,MFVirtualCameraLifetime_Session,MFVirtualCameraAccess_CurrentUser,L"APEX CameraD",L"{D7F90BB3-C29C-4F31-A7DD-79F40334B106}",nullptr,0,&owner->camera));
    RETURN_IF_FAILED(owner->camera->SetString(APEX_CHANNEL_FILE,file));RETURN_IF_FAILED(owner->camera->SetString(APEX_CHANNEL_MUTEX,mutexName));RETURN_IF_FAILED(owner->camera->Start(nullptr));*result=owner.release();return S_OK;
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
