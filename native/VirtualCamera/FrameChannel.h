#pragma once
#include <mfidl.h>
#include <string>
// Per-session capability: only the producer user, SYSTEM and LocalService can
// access its random channel file and mutex. Never read arbitrary paths.
inline constexpr GUID APEX_CHANNEL_FILE={0xc9a93657,0x2608,0x4b15,{0x8a,0x5e,0x8c,0x24,0x4a,0x92,0x9b,0x24}};
inline constexpr GUID APEX_CHANNEL_MUTEX={0x33a226da,0xe415,0x4293,{0x8a,0xaf,0x16,0x4e,0x29,0xa1,0x10,0xe8}};
class FrameChannel {
    std::wstring file,mutexName;HANDLE handle=INVALID_HANDLE_VALUE,mapping=nullptr,mutex=nullptr;BYTE* view=nullptr;ULONGLONG retry=0;
    void Close();bool Open();
public:
    ~FrameChannel(){Close();}
    void Configure(IMFAttributes* attributes);
    static bool CopyPixels(const BYTE* input,size_t bytes,BYTE* output,DWORD length,LONG pitch,UINT width,UINT height);
    void Copy(BYTE* buffer,DWORD length,LONG pitch,UINT width,UINT height);
};
