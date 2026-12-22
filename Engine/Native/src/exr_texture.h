#pragma once
// TinyEXR and its bundled miniz are compiled once with the renderer.
// Fixed upstream revision and licenses are recorded beside the vendored files.
#ifdef _MSC_VER
#pragma warning(push, 0)
#endif
#include "third_party/TinyEXR/miniz.c"
#define TINYEXR_USE_MINIZ 0
#define TINYEXR_IMPLEMENTATION
#include "third_party/TinyEXR/tinyexr.h"
#ifdef _MSC_VER
#pragma warning(pop)
#endif

