cmake_minimum_required(VERSION 3.20)
project(LuoRenderingTests LANGUAGES CXX)
if(NOT WIN32 OR NOT CMAKE_SIZEOF_VOID_P EQUAL 8)
    message(FATAL_ERROR "Rendering tests require Windows x64.")
endif()
get_filename_component(LUO_ROOT "${CMAKE_CURRENT_LIST_DIR}/../.." ABSOLUTE)
# These test sources include the production renderer. Track it explicitly for
# Ninja builds when the compiler's localized include output is not recognized.
set_property(SOURCE RenderingTests.cpp CaptureNative.cpp APPEND PROPERTY OBJECT_DEPENDS
    "${LUO_ROOT}/Engine/Native/src/renderer.cpp"
    "${LUO_ROOT}/Engine/Native/src/media_foundation.h"
    "${LUO_ROOT}/Engine/Native/src/renderer_bloom.h"
    "${LUO_ROOT}/Engine/Native/src/renderer_samples.h"
    "${LUO_ROOT}/Engine/Native/src/renderer_ambient_probe.h"
    "${LUO_ROOT}/Engine/Native/src/renderer_fxaa.h"
    "${LUO_ROOT}/Engine/ThirdParty/SMAA/AreaTex.h"
    "${LUO_ROOT}/Engine/ThirdParty/SMAA/SearchTex.h"
    "${LUO_ROOT}/Engine/Native/src/renderer_dithering.h"
    "${LUO_ROOT}/Engine/Native/src/renderer_blue_noise.h"
    "${LUO_ROOT}/Engine/Native/src/renderer_extensions.h"
    "${LUO_ROOT}/Engine/Native/src/renderer_sprites.h"
    "${LUO_ROOT}/Engine/Native/src/renderer_particles.h"
    "${LUO_ROOT}/Engine/Native/include/luo_particles.h"
    "${LUO_ROOT}/Engine/Native/src/renderer_surface_effects.h"
    "${LUO_ROOT}/Engine/Native/src/renderer_transparency.h"
    "${LUO_ROOT}/Engine/Native/src/renderer_video.h"
    "${LUO_ROOT}/Engine/Native/src/renderer_video.inc"
    "${LUO_ROOT}/Engine/Native/src/exr_texture.h"
    "${LUO_ROOT}/Engine/Native/src/luo_error.h"
    "${LUO_ROOT}/Engine/Native/include/luo_api.h"
    "${LUO_ROOT}/Engine/Native/src/third_party/TinyEXR/tinyexr.h"
    "${LUO_ROOT}/Engine/Native/src/third_party/TinyEXR/miniz.c"
    "${LUO_ROOT}/Engine/Native/src/third_party/TinyEXR/miniz.h")

add_executable(LuoRenderingTests RenderingTests.cpp "${LUO_ROOT}/Engine/Native/src/media_foundation.cpp")
target_compile_features(LuoRenderingTests PRIVATE cxx_std_20)
target_compile_definitions(LuoRenderingTests PRIVATE LUO_BUILD)
target_include_directories(LuoRenderingTests PRIVATE "${LUO_ROOT}/Engine/Native/include" "${LUO_ROOT}/Engine/Native/src")
target_link_libraries(LuoRenderingTests PRIVATE d3d11 dxgi d3dcompiler user32 gdi32 mfplat mfreadwrite mfuuid ole32)
# Optional synthetic H.264 fixture generator for video texture tests.
add_executable(LuoVideoFixture EXCLUDE_FROM_ALL VideoTexture/VideoFixture.cpp)
target_compile_features(LuoVideoFixture PRIVATE cxx_std_20)
target_link_libraries(LuoVideoFixture PRIVATE mfplat mfreadwrite mfuuid ole32)
enable_testing()
add_test(NAME RenderingReadback COMMAND LuoRenderingTests "${LUO_ROOT}/Engine/Shaders")
# Optional capture tool. It uses the same renderer and a test-only readback export.
add_library(LuoCaptureNative SHARED EXCLUDE_FROM_ALL CaptureNative.cpp "${LUO_ROOT}/Engine/Native/src/media_foundation.cpp")
target_compile_features(LuoCaptureNative PRIVATE cxx_std_20)
target_compile_definitions(LuoCaptureNative PRIVATE LUO_BUILD)
target_include_directories(LuoCaptureNative PRIVATE "${LUO_ROOT}/Engine/Native/include" "${LUO_ROOT}/Engine/Native/src")
target_link_libraries(LuoCaptureNative PRIVATE d3d11 dxgi d3dcompiler user32 gdi32 mfplat mfreadwrite mfuuid ole32)

# Fixed-scene captures for deferred renderer parity.
add_executable(LuoDeferredParity EXCLUDE_FROM_ALL DeferredParity.cpp "${LUO_ROOT}/Engine/Native/src/media_foundation.cpp")
target_compile_features(LuoDeferredParity PRIVATE cxx_std_20)
target_compile_definitions(LuoDeferredParity PRIVATE LUO_BUILD)
target_include_directories(LuoDeferredParity PRIVATE "${LUO_ROOT}/Engine/Native/include" "${LUO_ROOT}/Engine/Native/src")
target_link_libraries(LuoDeferredParity PRIVATE d3d11 dxgi d3dcompiler user32 gdi32 mfplat mfreadwrite mfuuid ole32)

get_property(LUO_RENDER_TEST_DEPS SOURCE RenderingTests.cpp PROPERTY OBJECT_DEPENDS)
set_property(SOURCE DeferredParity.cpp APPEND PROPERTY OBJECT_DEPENDS
    ${LUO_RENDER_TEST_DEPS} "${CMAKE_CURRENT_LIST_DIR}/RenderingTests.cpp")

# Fixed-scene captures for temporal upscaling.
add_executable(LuoTemporalUpscaleParity EXCLUDE_FROM_ALL TemporalUpscaleParity.cpp "${LUO_ROOT}/Engine/Native/src/media_foundation.cpp")
target_compile_features(LuoTemporalUpscaleParity PRIVATE cxx_std_20)
target_compile_definitions(LuoTemporalUpscaleParity PRIVATE LUO_BUILD)
target_include_directories(LuoTemporalUpscaleParity PRIVATE "${LUO_ROOT}/Engine/Native/include" "${LUO_ROOT}/Engine/Native/src")
target_link_libraries(LuoTemporalUpscaleParity PRIVATE d3d11 dxgi d3dcompiler user32 gdi32 mfplat mfreadwrite mfuuid ole32)
set_property(SOURCE TemporalUpscaleParity.cpp APPEND PROPERTY OBJECT_DEPENDS
    ${LUO_RENDER_TEST_DEPS} "${CMAKE_CURRENT_LIST_DIR}/RenderingTests.cpp")
