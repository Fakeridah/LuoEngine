// Renderer extension for URP premultiplied transparency with preserved specular.
// Set only with LUO_TRANSPARENT on a lit, non-alpha-clipped material.
// RGB is premultiplied in the shader and blended with ONE, INV_SRC_ALPHA.
#pragma once
#include <stdint.h>
constexpr uint32_t LuoPreserveTransparentSpecular = 64u;
