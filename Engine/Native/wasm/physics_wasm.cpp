// Jolt physics WASM subset (T-W3). Build with emsdk on PATH:
// emcmake cmake -S . -B build && cmake --build build
#include <emscripten.h>

extern "C" {
EMSCRIPTEN_KEEPALIVE int luo_physics_wasm_probe() { return 1; }
}