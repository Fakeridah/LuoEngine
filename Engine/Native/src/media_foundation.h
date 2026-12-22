#pragma once
#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#include <mfapi.h>
#include <mfidl.h>
#include <mfreadwrite.h>

// Keep successfully loaded modules alive for the process lifetime. COM objects
// created by Media Foundation may outlive an individual decode operation.
class LuoMediaFoundationApi {
public:
    using Load = HMODULE (WINAPI*)(LPCWSTR, HANDLE, DWORD);
    using Resolve = FARPROC (WINAPI*)(HMODULE, LPCSTR);
    using Release = BOOL (WINAPI*)(HMODULE);

    explicit LuoMediaFoundationApi(Load load = ::LoadLibraryExW,
        Resolve resolve = ::GetProcAddress, Release release = ::FreeLibrary);
    bool Available() const { return platform_ != nullptr && reader_ != nullptr; }

    decltype(&::MFStartup) Startup = nullptr;
    decltype(&::MFShutdown) Shutdown = nullptr;
    decltype(&::MFCreateAttributes) CreateAttributes = nullptr;
    decltype(&::MFCreateMediaType) CreateMediaType = nullptr;
    decltype(&::MFCreateSourceReaderFromURL) CreateSourceReaderFromURL = nullptr;
    decltype(&::MFGetStrideForBitmapInfoHeader) GetStrideForBitmapInfoHeader = nullptr;

private:
    HMODULE platform_ = nullptr;
    HMODULE reader_ = nullptr;
};

const LuoMediaFoundationApi& LuoMediaFoundation();
