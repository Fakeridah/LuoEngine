#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <mfapi.h>
#include <mfidl.h>
#include <mfreadwrite.h>
#include <wrl/client.h>
#include "audio_decode.h"
#include "media_foundation.h"
#include "luo_error.h"
#include <cstdio>
#include <cstring>
#include <limits>

using Microsoft::WRL::ComPtr;
namespace {
void DecodeError(const char* operation, HRESULT hr) {
    char message[160];
    std::snprintf(message, sizeof(message), "%s failed (0x%08lX)", operation, static_cast<unsigned long>(hr));
    LuoSetError(message);
}
}
bool LuoDecodeAudioFile(const wchar_t* path, std::vector<float>& samples, int& channels, int& rate) {
    if (!path || !*path) { LuoSetError("Audio file path is empty"); return false; }
    if (!LuoMediaFoundation().Available()) { LuoSetError("Windows Media Foundation is unavailable"); return false; }
    HRESULT hr = LuoMediaFoundation().Startup(MF_VERSION, MFSTARTUP_LITE);
    if (FAILED(hr)) { DecodeError("MFStartup", hr); return false; }
    bool ok = false;
    {
        ComPtr<IMFAttributes> attributes;
        ComPtr<IMFSourceReader> reader;
        ComPtr<IMFMediaType> requested, actual;
        do {
            hr = LuoMediaFoundation().CreateAttributes(&attributes, 1);
            if (FAILED(hr)) break;

            if (FAILED(hr)) break;
            hr = LuoMediaFoundation().CreateSourceReaderFromURL(path, attributes.Get(), &reader);
            if (FAILED(hr)) break;
            hr = reader->SetStreamSelection(MF_SOURCE_READER_ALL_STREAMS, FALSE);
            if (FAILED(hr)) break;
            hr = reader->SetStreamSelection(MF_SOURCE_READER_FIRST_AUDIO_STREAM, TRUE);
            if (FAILED(hr)) break;
            hr = LuoMediaFoundation().CreateMediaType(&requested);
            if (FAILED(hr)) break;
            hr = requested->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Audio);
            if (FAILED(hr)) break;
            hr = requested->SetGUID(MF_MT_SUBTYPE, MFAudioFormat_Float);
            if (FAILED(hr)) break;

            if (FAILED(hr)) break;
            hr = reader->SetCurrentMediaType(MF_SOURCE_READER_FIRST_AUDIO_STREAM, nullptr, requested.Get());
            if (FAILED(hr)) break;
            hr = reader->GetCurrentMediaType(MF_SOURCE_READER_FIRST_AUDIO_STREAM, &actual);
            if (FAILED(hr)) break;
            UINT32 ch = 0, hz = 0, bits = 0;
            if (FAILED(actual->GetUINT32(MF_MT_AUDIO_NUM_CHANNELS, &ch)) ||
                FAILED(actual->GetUINT32(MF_MT_AUDIO_SAMPLES_PER_SECOND, &hz)) ||
                FAILED(actual->GetUINT32(MF_MT_AUDIO_BITS_PER_SAMPLE, &bits)) ||
                (ch != 1 && ch != 2) || hz < 8000 || hz > 192000 || bits != 32) {
                hr = E_INVALIDARG; break;
            }
            channels = int(ch); rate = int(hz);
            while (true) {
                DWORD flags = 0;
                ComPtr<IMFSample> sample;
                hr = reader->ReadSample(MF_SOURCE_READER_FIRST_AUDIO_STREAM, 0, nullptr, &flags, nullptr, &sample);
                if (FAILED(hr)) break;
                if (flags & (MF_SOURCE_READERF_ERROR | MF_SOURCE_READERF_CURRENTMEDIATYPECHANGED)) { hr = E_FAIL; break; }
                if (sample) {
                    ComPtr<IMFMediaBuffer> buffer;
                    hr = sample->ConvertToContiguousBuffer(&buffer);
                    if (FAILED(hr)) break;
                    BYTE* data = nullptr; DWORD length = 0;
                    hr = buffer->Lock(&data, nullptr, &length);
                    if (FAILED(hr)) break;
                    size_t previous = samples.size();
                    if (length % sizeof(float) != 0 || previous * sizeof(float) + length > 256ull * 1024 * 1024) {
                        buffer->Unlock(); hr = E_OUTOFMEMORY; break;
                    }
                    try {
                        samples.resize(previous + length / sizeof(float));
                        std::memcpy(samples.data() + previous, data, length);
                    } catch (...) { buffer->Unlock(); hr = E_OUTOFMEMORY; break; }
                    buffer->Unlock();
                }
                if (flags & MF_SOURCE_READERF_ENDOFSTREAM) { ok = !samples.empty() && samples.size() % ch == 0; break; }
            }
        } while (false);
    }
    LuoMediaFoundation().Shutdown();
    if (!ok) DecodeError("Media Foundation audio decode", FAILED(hr) ? hr : E_FAIL);
    return ok;
}
