#include "media_foundation.h"

LuoMediaFoundationApi::LuoMediaFoundationApi(Load load, Resolve resolve, Release release) {
    if (!load || !resolve || !release) return;
    HMODULE platform = load(L"mfplat.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
    if (!platform) return;
    HMODULE reader = load(L"mfreadwrite.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
    if (!reader) {
        release(platform);
        return;
    }
    auto startup = reinterpret_cast<decltype(Startup)>(resolve(platform, "MFStartup"));
    auto shutdown = reinterpret_cast<decltype(Shutdown)>(resolve(platform, "MFShutdown"));
    auto attributes = reinterpret_cast<decltype(CreateAttributes)>(resolve(platform, "MFCreateAttributes"));
    auto mediaType = reinterpret_cast<decltype(CreateMediaType)>(resolve(platform, "MFCreateMediaType"));
    auto sourceReader = reinterpret_cast<decltype(CreateSourceReaderFromURL)>(resolve(reader, "MFCreateSourceReaderFromURL"));
    auto stride = reinterpret_cast<decltype(GetStrideForBitmapInfoHeader)>(resolve(platform, "MFGetStrideForBitmapInfoHeader"));
    if (!startup || !shutdown || !attributes || !mediaType || !sourceReader || !stride) {
        release(reader);
        release(platform);
        return;
    }
    Startup = startup;
    Shutdown = shutdown;
    CreateAttributes = attributes;
    CreateMediaType = mediaType;
    CreateSourceReaderFromURL = sourceReader;
    GetStrideForBitmapInfoHeader = stride;
    platform_ = platform;
    reader_ = reader;
}

const LuoMediaFoundationApi& LuoMediaFoundation() {
    static const LuoMediaFoundationApi api;
    return api;
}
