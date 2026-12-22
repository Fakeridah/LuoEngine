#pragma once
#include "luo_api.h"
#ifdef __cplusplus
extern "C" {
#endif
/* All calls use the owning simulation thread. PCM is copied on upload. */
LUO_API void* LUO_CALL LuoAudioCreate(void);
LUO_API void LUO_CALL LuoAudioDestroy(void* audio);
LUO_API uint32_t LUO_CALL LuoAudioAddPcm(void* audio, const float* samples, int32_t frames, int32_t channels, int32_t sampleRate);
LUO_API int32_t LUO_CALL LuoAudioInspectFile(const wchar_t* path, int32_t* frames, int32_t* channels, int32_t* rate);
LUO_API uint32_t LUO_CALL LuoAudioAddFile(void* audio, const wchar_t* path);
LUO_API void LUO_CALL LuoAudioRemove(void* audio, uint32_t sound);
LUO_API uint32_t LUO_CALL LuoAudioPlay(void* audio, uint32_t sound, float volume, float pitch, int32_t loop, int32_t spatial, float pan);
/* Position counts source sample frames, including repetitions. Returns 0 for an inactive voice. */
LUO_API int32_t LUO_CALL LuoAudioGetVoicePosition(void* audio, uint32_t voice, uint64_t* framesPlayed, int32_t* sampleRate, int32_t* frameCount, int32_t* loop);
LUO_API void LUO_CALL LuoAudioStop(void* audio, uint32_t voice);
/* Pauses or resumes a queued voice without discarding its buffers. Returns 0 for an inactive voice. */
LUO_API int32_t LUO_CALL LuoAudioSetVoicePaused(void* audio, uint32_t voice, int32_t paused);
LUO_API int32_t LUO_CALL LuoAudioSetVoice(void* audio, uint32_t voice, float volume, float pitch, int32_t spatial, float pan);
LUO_API void LUO_CALL LuoAudioUpdate(void* audio);
#ifdef __cplusplus
}
#endif
