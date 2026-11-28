#pragma once
#include <mfidl.h>
#include <string>
#include <vector>
// Per-session capability: only the producer user, SYSTEM and LocalService can
// access its random channel file and mutex. Never read arbitrary paths.
inline constexpr GUID APEX_CHANNEL_FILE={0xc9a93657,0x2608,0x4b15,{0x8a,0x5e,0x8c,0x24,0x4a,0x92,0x9b,0x24}};
inline constexpr GUID APEX_CHANNEL_MUTEX={0x33a226da,0xe415,0x4293,{0x8a,0xaf,0x16,0x4e,0x29,0xa1,0x10,0xe8}};
inline constexpr GUID APEX_OUTPUT_WIDTH={0xc9a93658,0x2608,0x4b15,{0x8a,0x5e,0x8c,0x24,0x4a,0x92,0x9b,0x24}};
inline constexpr GUID APEX_OUTPUT_HEIGHT={0xc9a93659,0x2608,0x4b15,{0x8a,0x5e,0x8c,0x24,0x4a,0x92,0x9b,0x24}};
inline constexpr GUID APEX_OUTPUT_FPS={0xc9a9365a,0x2608,0x4b15,{0x8a,0x5e,0x8c,0x24,0x4a,0x92,0x9b,0x24}};
class FrameChannel {
    std::wstring file,mutexName;HANDLE handle=INVALID_HANDLE_VALUE,mapping=nullptr,mutex=nullptr;BYTE* view=nullptr;ULONGLONG retry=0;
    void Close();bool Open();
    std::vector<BYTE> snapshot,cachedPixels;ULONGLONG cachedTime=0;UINT cachedWidth=0,cachedHeight=0;
public:
    ~FrameChannel(){Close();}
    void Configure(IMFAttributes* attributes);
    static bool CopyPixels(const BYTE* input,size_t bytes,BYTE* output,DWORD length,LONG pitch,UINT width,UINT height);
    void Copy(BYTE* buffer,DWORD length,LONG pitch,UINT width,UINT height);
    void RenderSnapshot(const BYTE* packet,size_t bytes,BYTE* buffer,DWORD length,LONG pitch,UINT width,UINT height);
};
