#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <xaudio2.h>
#include <mmreg.h>
#include "luo_audio.h"
#include "luo_error.h"
#include "audio_decode.h"
#include <algorithm>
#include <array>
#include <cmath>
#include <cstdio>
#include <cstdint>
#include <limits>
#include <unordered_map>
#include <vector>

namespace {
void Error(const char* operation, HRESULT hr) {
    char buffer[160];
    std::snprintf(buffer, sizeof(buffer), "%s failed (0x%08lX)", operation, static_cast<unsigned long>(hr));
    LuoSetError(buffer);
}
struct Sound { std::vector<float> samples; int channels, rate, frames; };
struct Voice { IXAudio2SourceVoice* source; uint32_t sound; int channels; bool loop; bool paused = false; };
struct Audio {
    IXAudio2* engine = nullptr;
    IXAudio2MasteringVoice* master = nullptr;
    bool com = false;
    unsigned channels = 2;
    int left = 0, right = 1;
    uint32_t nextSound = 1, nextVoice = 1;
    std::unordered_map<uint32_t, Sound> sounds;
    std::unordered_map<uint32_t, Voice> voices;
    ~Audio() {
        for (auto& item : voices) item.second.source->DestroyVoice();
        if (master) master->DestroyVoice();
        if (engine) engine->Release();
        if (com) CoUninitialize();
    }
    void Apply(Voice& voice, float volume, float pitch, bool spatial, float pan) {
        voice.source->SetVolume(std::clamp(volume, 0.0f, 4.0f));
        voice.source->SetFrequencyRatio(std::clamp(pitch, .5f, 2.0f));
        // Restore the default routing for non-spatial sounds.
        std::array<float, XAUDIO2_MAX_AUDIO_CHANNELS * 2> matrix{};
        if (!spatial) {
            if (channels == 1) for (int s = 0; s < voice.channels; ++s) matrix[s] = 1.0f / voice.channels;
            else if (voice.channels == 1) {
                matrix[left] = 1; matrix[right] = 1;
            } else {
                matrix[left] = 1; matrix[channels + right] = 1;
            }
        } else if (channels == 1) {
            for (int s = 0; s < voice.channels; ++s) matrix[s] = 1.0f / voice.channels;
        } else {
            pan = std::clamp(pan, -1.0f, 1.0f);
            if (voice.channels == 1) {
                matrix[left] = std::sqrt((1.0f - pan) * .5f);
                matrix[right] = std::sqrt((1.0f + pan) * .5f);
            } else {
                matrix[left] = pan > 0 ? 1 - pan : 1;
                matrix[channels + right] = pan < 0 ? 1 + pan : 1;
            }
        }
        voice.source->SetOutputMatrix(master, voice.channels, channels, matrix.data());
    }
};
bool ValidMix(float volume, float pitch, float pan) {
    return std::isfinite(volume) && volume >= 0 && std::isfinite(pitch) && pitch > 0 && std::isfinite(pan);
}
}
extern "C" void* LUO_CALL LuoAudioCreate() {
    Audio* a = nullptr;
    try {
        a = new Audio();
        HRESULT hr = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
        a->com = SUCCEEDED(hr);
        if (FAILED(hr) && hr != RPC_E_CHANGED_MODE) { Error("CoInitializeEx", hr); delete a; return nullptr; }
        hr = XAudio2Create(&a->engine);
        if (FAILED(hr)) { Error("XAudio2Create", hr); delete a; return nullptr; }
        hr = a->engine->CreateMasteringVoice(&a->master);
        if (FAILED(hr)) { Error("CreateMasteringVoice", hr); delete a; return nullptr; }
        XAUDIO2_VOICE_DETAILS details{};
        a->master->GetVoiceDetails(&details);
        a->channels = std::max(1u, details.InputChannels);
        DWORD mask = 0;
        if (SUCCEEDED(a->master->GetChannelMask(&mask)) && a->channels > 1) {
            int index = 0;
            for (DWORD bit = 1; bit != 0; bit <<= 1) if (mask & bit) {
                if (bit == SPEAKER_FRONT_LEFT) a->left = index;
                if (bit == SPEAKER_FRONT_RIGHT) a->right = index;
                ++index;
            }
        }
        if (a->right >= int(a->channels)) a->right = 1;
        return a;
    } catch (...) { delete a; LuoSetError("Could not create audio system"); return nullptr; }
}
extern "C" void LUO_CALL LuoAudioDestroy(void* p) { delete static_cast<Audio*>(p); }
extern "C" uint32_t LUO_CALL LuoAudioAddPcm(void* p, const float* samples, int32_t frames, int32_t channels, int32_t rate) {
    auto* a = static_cast<Audio*>(p);
    if (!a || !samples || frames <= 0 || (channels != 1 && channels != 2) || rate < 8000 || rate > 192000 ||
        uint64_t(frames) * channels * sizeof(float) > XAUDIO2_MAX_BUFFER_BYTES) { LuoSetError("Invalid PCM data"); return 0; }
    try {
        uint32_t id = a->nextSound++;
        if (id == 0 || a->sounds.contains(id)) { LuoSetError("Sound handle exhausted"); return 0; }
        Sound sound;
        sound.channels = channels; sound.rate = rate; sound.frames = frames;
        sound.samples.assign(samples, samples + size_t(frames) * channels);
        a->sounds.emplace(id, std::move(sound));
        return id;
    } catch (...) { LuoSetError("Could not allocate PCM data"); return 0; }
}
extern "C" int32_t LUO_CALL LuoAudioInspectFile(const wchar_t* path, int32_t* frames, int32_t* channels, int32_t* rate) {
    if (!frames || !channels || !rate) { LuoSetError("Invalid audio information output"); return 0; }
    HRESULT hr = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    if (FAILED(hr) && hr != RPC_E_CHANGED_MODE) { Error("CoInitializeEx", hr); return 0; }
    bool ok = false;
    {
        std::vector<float> samples; int ch = 0, hz = 0;
        ok = LuoDecodeAudioFile(path, samples, ch, hz);
        if (ok && ch > 0 && samples.size() / ch <= INT32_MAX) {
            *frames = int32_t(samples.size() / ch); *channels = ch; *rate = hz;
        } else ok = false;
    }
    if (SUCCEEDED(hr)) CoUninitialize();
    return ok ? 1 : 0;
}
extern "C" uint32_t LUO_CALL LuoAudioAddFile(void* p, const wchar_t* path) {
    if (!p) { LuoSetError("Invalid audio system"); return 0; }
    std::vector<float> samples; int channels = 0, rate = 0;
    if (!LuoDecodeAudioFile(path, samples, channels, rate)) return 0;
    if (channels <= 0 || samples.size() / channels > INT32_MAX) { LuoSetError("Audio file is too large"); return 0; }
    return LuoAudioAddPcm(p, samples.data(), int32_t(samples.size() / channels), channels, rate);
}
extern "C" void LUO_CALL LuoAudioRemove(void* p, uint32_t sound) {
    auto* a = static_cast<Audio*>(p); if (!a) return;
    for (auto it = a->voices.begin(); it != a->voices.end();) {
        if (it->second.sound == sound) { it->second.source->DestroyVoice(); it = a->voices.erase(it); }
        else ++it;
    }
    a->sounds.erase(sound);
}
extern "C" uint32_t LUO_CALL LuoAudioPlay(void* p, uint32_t sound, float volume, float pitch, int32_t loop, int32_t spatial, float pan) {
    auto* a = static_cast<Audio*>(p);
    if (!a || !ValidMix(volume, pitch, pan)) { LuoSetError("Invalid audio playback"); return 0; }
    auto it = a->sounds.find(sound);
    if (it == a->sounds.end()) { LuoSetError("Unknown sound handle"); return 0; }
    auto& s = it->second;
    WAVEFORMATEX format{};
    format.wFormatTag = WAVE_FORMAT_IEEE_FLOAT;
    format.nChannels = WORD(s.channels); format.nSamplesPerSec = DWORD(s.rate); format.wBitsPerSample = 32;
    format.nBlockAlign = WORD(s.channels * sizeof(float)); format.nAvgBytesPerSec = format.nSamplesPerSec * format.nBlockAlign;
    IXAudio2SourceVoice* source = nullptr;
    HRESULT hr = a->engine->CreateSourceVoice(&source, &format);
    if (FAILED(hr)) { Error("CreateSourceVoice", hr); return 0; }
    XAUDIO2_BUFFER buffer{};
    buffer.Flags = XAUDIO2_END_OF_STREAM;
    buffer.AudioBytes = UINT32(s.samples.size() * sizeof(float));
    buffer.pAudioData = reinterpret_cast<const BYTE*>(s.samples.data());
    buffer.LoopCount = loop ? XAUDIO2_LOOP_INFINITE : 0;
    hr = source->SubmitSourceBuffer(&buffer);
    if (FAILED(hr)) { Error("SubmitSourceBuffer", hr); source->DestroyVoice(); return 0; }
    try {
        uint32_t id = a->nextVoice++;
        if (id == 0 || a->voices.contains(id)) { source->DestroyVoice(); LuoSetError("Voice handle exhausted"); return 0; }
        auto [voice, inserted] = a->voices.emplace(id, Voice{source, sound, s.channels, loop != 0});
        a->Apply(voice->second, volume, pitch, spatial != 0, pan);
        hr = source->Start();
        if (FAILED(hr)) { Error("Start", hr); source->DestroyVoice(); a->voices.erase(voice); return 0; }
        return id;
    } catch (...) { source->DestroyVoice(); LuoSetError("Could not start audio voice"); return 0; }
}
extern "C" int32_t LUO_CALL LuoAudioGetVoicePosition(void* p, uint32_t id, uint64_t* framesPlayed,
        int32_t* sampleRate, int32_t* frameCount, int32_t* loop) {
    auto* a = static_cast<Audio*>(p);
    if (!a || !framesPlayed || !sampleRate || !frameCount || !loop) return 0;
    auto voice = a->voices.find(id);
    if (voice == a->voices.end()) return 0;
    auto sound = a->sounds.find(voice->second.sound);
    if (sound == a->sounds.end()) return 0;
    XAUDIO2_VOICE_STATE state{};
    voice->second.source->GetState(&state, 0);
    if (state.BuffersQueued == 0) return 0;
    *framesPlayed = state.SamplesPlayed;
    *sampleRate = sound->second.rate;
    *frameCount = sound->second.frames;
    *loop = voice->second.loop ? 1 : 0;
    return 1;
}
extern "C" void LUO_CALL LuoAudioStop(void* p, uint32_t id) {
    auto* a = static_cast<Audio*>(p); if (!a) return;
    auto it = a->voices.find(id);
    if (it != a->voices.end()) { it->second.source->DestroyVoice(); a->voices.erase(it); }
}
extern "C" int32_t LUO_CALL LuoAudioSetVoicePaused(void* p, uint32_t id, int32_t paused) {
    auto* a = static_cast<Audio*>(p);
    if (!a || (paused != 0 && paused != 1)) return 0;
    auto it = a->voices.find(id);
    if (it == a->voices.end()) return 0;
    auto& voice = it->second;
    XAUDIO2_VOICE_STATE state{};
    voice.source->GetState(&state, XAUDIO2_VOICE_NOSAMPLESPLAYED);
    if (state.BuffersQueued == 0) return 0;
    bool requested = paused != 0;
    if (voice.paused == requested) return 1;
    HRESULT hr = requested ? voice.source->Stop(0) : voice.source->Start(0);
    if (FAILED(hr)) { Error(requested ? "Pause voice" : "Resume voice", hr); return 0; }
    voice.paused = requested;
    return 1;
}
extern "C" int32_t LUO_CALL LuoAudioSetVoice(void* p, uint32_t id, float volume, float pitch, int32_t spatial, float pan) {
    auto* a = static_cast<Audio*>(p); if (!a || !ValidMix(volume, pitch, pan)) return 0;
    auto it = a->voices.find(id); if (it == a->voices.end()) return 0;
    a->Apply(it->second, volume, pitch, spatial != 0, pan); return 1;
}
extern "C" void LUO_CALL LuoAudioUpdate(void* p) {
    auto* a = static_cast<Audio*>(p); if (!a) return;
    for (auto it = a->voices.begin(); it != a->voices.end();) {
        XAUDIO2_VOICE_STATE state{};
        it->second.source->GetState(&state, XAUDIO2_VOICE_NOSAMPLESPLAYED);
        if (state.BuffersQueued == 0) { it->second.source->DestroyVoice(); it = a->voices.erase(it); }
        else ++it;
    }
}
