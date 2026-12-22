// Read-only multisample capability query.
#pragma once
#include "luo_api.h"
#ifdef __cplusplus
extern "C" {
#endif
// Returns a bit mask containing the supported sample counts 1, 2, 4 and 8.
// Zero indicates an error. This query does not change the renderer state.
LUO_API uint32_t LUO_CALL LuoRendererGetSupportedSamples(void* renderer);
#ifdef __cplusplus
}
#endif
