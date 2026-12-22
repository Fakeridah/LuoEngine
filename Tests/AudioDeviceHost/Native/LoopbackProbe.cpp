#include <windows.h>
#include <audioclient.h>
#include <audioclientactivationparams.h>
#include <mmdeviceapi.h>
#include <wrl/client.h>
#include <atomic>
#include <cstdint>
#include <cmath>
#include <new>

using Microsoft::WRL::ComPtr;

// The callback is agile because Windows completes activation on an MTA worker.
class Activation final : public IActivateAudioInterfaceCompletionHandler, public IAgileObject {
    std::atomic<ULONG> refs{1};
public:
    HANDLE ready = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    HRESULT result = E_PENDING;
    ComPtr<IAudioClient> client;
    ~Activation() { if (ready) CloseHandle(ready); }
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID iid, void** out) override {
        if (!out) return E_POINTER;
        *out = nullptr;
        if (iid == __uuidof(IUnknown) || iid == __uuidof(IActivateAudioInterfaceCompletionHandler))
            *out = static_cast<IActivateAudioInterfaceCompletionHandler*>(this);
        else if (iid == __uuidof(IAgileObject)) *out = static_cast<IAgileObject*>(this);
        else return E_NOINTERFACE;
        AddRef();
        return S_OK;
    }
    ULONG STDMETHODCALLTYPE AddRef() override { return ++refs; }
    ULONG STDMETHODCALLTYPE Release() override { ULONG n = --refs; if (!n) delete this; return n; }
    HRESULT STDMETHODCALLTYPE ActivateCompleted(IActivateAudioInterfaceAsyncOperation* operation) override {
        HRESULT activation = E_UNEXPECTED;
        ComPtr<IUnknown> unknown;
        result = operation->GetActivateResult(&activation, &unknown);
        if (SUCCEEDED(result)) result = activation;
        if (SUCCEEDED(result)) result = unknown.As(&client);
        SetEvent(ready);
        return S_OK;
    }
};

struct Probe {
    ComPtr<IAudioClient> client;
    ComPtr<IAudioCaptureClient> capture;
};

extern "C" __declspec(dllexport) HRESULT __cdecl LuoProbeStart(DWORD processId, void** output) {
    if (!output) return E_POINTER;
    *output = nullptr;
    if (processId != GetCurrentProcessId()) return E_ACCESSDENIED;
    HRESULT hr = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    if (FAILED(hr)) return hr;
    auto* probe = new (std::nothrow) Probe;
    auto* activation = new (std::nothrow) Activation;
    if (!probe || !activation || !activation->ready) {
        delete probe; if (activation) activation->Release(); CoUninitialize(); return E_OUTOFMEMORY;
    }
    AUDIOCLIENT_ACTIVATION_PARAMS parameters{};
    parameters.ActivationType = AUDIOCLIENT_ACTIVATION_TYPE_PROCESS_LOOPBACK;
    parameters.ProcessLoopbackParams.TargetProcessId = processId;
    parameters.ProcessLoopbackParams.ProcessLoopbackMode = PROCESS_LOOPBACK_MODE_INCLUDE_TARGET_PROCESS_TREE;
    PROPVARIANT prop{};
    prop.vt = VT_BLOB;
    prop.blob.cbSize = sizeof(parameters);
    prop.blob.pBlobData = reinterpret_cast<BYTE*>(&parameters);
    ComPtr<IActivateAudioInterfaceAsyncOperation> operation;
    hr = ActivateAudioInterfaceAsync(VIRTUAL_AUDIO_DEVICE_PROCESS_LOOPBACK, __uuidof(IAudioClient), &prop, activation, &operation);
    if (SUCCEEDED(hr)) {
        DWORD wait = WaitForSingleObject(activation->ready, 10000);
        hr = wait == WAIT_OBJECT_0 ? activation->result : HRESULT_FROM_WIN32(ERROR_TIMEOUT);
        if (SUCCEEDED(hr)) probe->client = activation->client;
    }
    activation->Release();
    if (SUCCEEDED(hr)) {
        WAVEFORMATEX format{};
        format.wFormatTag = WAVE_FORMAT_PCM;
        format.nChannels = 2;
        format.nSamplesPerSec = 44100;
        format.wBitsPerSample = 16;
        format.nBlockAlign = 4;
        format.nAvgBytesPerSec = 176400;
        hr = probe->client->Initialize(AUDCLNT_SHAREMODE_SHARED,
            AUDCLNT_STREAMFLAGS_LOOPBACK | AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM, 0, 0, &format, nullptr);
    }
    if (SUCCEEDED(hr)) hr = probe->client->GetService(IID_PPV_ARGS(&probe->capture));
    if (SUCCEEDED(hr)) hr = probe->client->Start();
    if (FAILED(hr)) { delete probe; CoUninitialize(); return hr; }
    *output = probe;
    return S_OK;
}

extern "C" __declspec(dllexport) HRESULT __cdecl LuoProbeDrain(void* handle, uint64_t* samples, double* peak, double* squares) {
    if (!handle || !samples || !peak || !squares) return E_POINTER;
    auto* probe = static_cast<Probe*>(handle);
    *samples = 0; *peak = 0; *squares = 0;
    UINT32 available = 0;
    HRESULT hr = probe->capture->GetNextPacketSize(&available);
    while (SUCCEEDED(hr) && available) {
        BYTE* data = nullptr;
        UINT32 frames = 0;
        DWORD flags = 0;
        hr = probe->capture->GetBuffer(&data, &frames, &flags, nullptr, nullptr);
        if (FAILED(hr) || !frames) return hr;
        uint64_t count = static_cast<uint64_t>(frames) * 2;
        *samples += count;
        if (!(flags & AUDCLNT_BUFFERFLAGS_SILENT) && data) {
            auto* pcm = reinterpret_cast<const int16_t*>(data);
            for (uint64_t i = 0; i < count; ++i) {
                double value = std::abs(static_cast<double>(pcm[i]) / 32768.0);
                if (value > *peak) *peak = value;
                *squares += value * value;
            }
        }
        hr = probe->capture->ReleaseBuffer(frames);
        if (SUCCEEDED(hr)) hr = probe->capture->GetNextPacketSize(&available);
    }
    return hr;
}

extern "C" __declspec(dllexport) void __cdecl LuoProbeStop(void* handle) {
    if (!handle) return;
    auto* probe = static_cast<Probe*>(handle);
    probe->client->Stop();
    delete probe;
    CoUninitialize();
}
