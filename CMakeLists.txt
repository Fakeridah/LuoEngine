cmake_minimum_required(VERSION 3.20)
project(LuoEngine VERSION 0.1.0 LANGUAGES CXX)
if(NOT WIN32 OR NOT CMAKE_SIZEOF_VOID_P EQUAL 8)
    message(FATAL_ERROR "LuoEngine currently requires Windows x64.")
endif()
set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(BUILD_SHARED_LIBS OFF CACHE BOOL "" FORCE)
set(JPH_BUILD_SHARED_LIBS OFF CACHE BOOL "" FORCE)
set(USE_STATIC_MSVC_RUNTIME_LIBRARY OFF CACHE BOOL "" FORCE)
set(INTERPROCEDURAL_OPTIMIZATION OFF CACHE BOOL "" FORCE)
set(ENABLE_ALL_WARNINGS OFF CACHE BOOL "" FORCE)
set(ENABLE_INSTALL OFF CACHE BOOL "" FORCE)
set(JPH_USE_DX12 OFF CACHE BOOL "" FORCE)
set(JPH_USE_VK OFF CACHE BOOL "" FORCE)
set(JPH_USE_MTL OFF CACHE BOOL "" FORCE)
set(DEBUG_RENDERER_IN_DEBUG_AND_RELEASE OFF CACHE BOOL "" FORCE)
set(PROFILER_IN_DEBUG_AND_RELEASE OFF CACHE BOOL "" FORCE)
set(GENERATE_DEBUG_SYMBOLS OFF CACHE BOOL "" FORCE)
set(USE_AVX OFF CACHE BOOL "" FORCE)
set(USE_AVX2 OFF CACHE BOOL "" FORCE)
set(USE_F16C OFF CACHE BOOL "" FORCE)
set(USE_FMADD OFF CACHE BOOL "" FORCE)
set(USE_LZCNT OFF CACHE BOOL "" FORCE)
set(USE_TZCNT OFF CACHE BOOL "" FORCE)
add_subdirectory(ThirdParty/JoltPhysics-5.7.0/Build JoltBuild EXCLUDE_FROM_ALL)
add_library(LuoNative SHARED Engine/Native/src/physics.cpp Engine/Native/src/audio.cpp Engine/Native/src/audio_decode.cpp Engine/Native/src/media_foundation.cpp)
target_include_directories(LuoNative PUBLIC Engine/Native/include PRIVATE Engine/Native/src)
target_compile_definitions(LuoNative PRIVATE LUO_BUILD)
target_link_libraries(LuoNative PRIVATE Jolt::Jolt xaudio2 ole32 mfuuid)
if(EXISTS "${PROJECT_SOURCE_DIR}/Engine/Native/src/renderer.cpp")
    target_sources(LuoNative PRIVATE Engine/Native/src/renderer.cpp)
    # Track renderer includes for localized MSVC dependency output.
    set_property(SOURCE Engine/Native/src/renderer.cpp APPEND PROPERTY OBJECT_DEPENDS
        "${PROJECT_SOURCE_DIR}/Engine/Native/include/luo_api.h"
        "${PROJECT_SOURCE_DIR}/Engine/Native/src/luo_error.h"
        "${PROJECT_SOURCE_DIR}/Engine/Native/src/exr_texture.h"
        "${PROJECT_SOURCE_DIR}/Engine/Native/src/third_party/TinyEXR/tinyexr.h"
        "${PROJECT_SOURCE_DIR}/Engine/Native/src/third_party/TinyEXR/miniz.c"
        "${PROJECT_SOURCE_DIR}/Engine/Native/src/third_party/TinyEXR/miniz.h"
        "${PROJECT_SOURCE_DIR}/Engine/Native/src/renderer_ambient_probe.h"
        "${PROJECT_SOURCE_DIR}/Engine/Native/src/renderer_bloom.h"
        "${PROJECT_SOURCE_DIR}/Engine/Native/src/renderer_blue_noise.h"
        "${PROJECT_SOURCE_DIR}/Engine/Native/src/renderer_dithering.h"
        "${PROJECT_SOURCE_DIR}/Engine/Native/src/renderer_extensions.h"
        "${PROJECT_SOURCE_DIR}/Engine/Native/src/renderer_fxaa.h"
        "${PROJECT_SOURCE_DIR}/Engine/ThirdParty/SMAA/AreaTex.h"
        "${PROJECT_SOURCE_DIR}/Engine/ThirdParty/SMAA/SearchTex.h"
        "${PROJECT_SOURCE_DIR}/Engine/Native/src/renderer_samples.h"
        "${PROJECT_SOURCE_DIR}/Engine/Native/src/renderer_sprites.h"
        "${PROJECT_SOURCE_DIR}/Engine/Native/src/renderer_particles.h"
        "${PROJECT_SOURCE_DIR}/Engine/Native/include/luo_particles.h"
        "${PROJECT_SOURCE_DIR}/Engine/Native/src/renderer_surface_effects.h"
        "${PROJECT_SOURCE_DIR}/Engine/Native/src/renderer_transparency.h"
        "${PROJECT_SOURCE_DIR}/Engine/Native/src/renderer_video.h"
        "${PROJECT_SOURCE_DIR}/Engine/Native/src/renderer_video.inc"
        "${PROJECT_SOURCE_DIR}/Engine/Shaders/Lit.hlsl"
        "${PROJECT_SOURCE_DIR}/Engine/Shaders/Occlusion.hlsl"
        "${PROJECT_SOURCE_DIR}/Engine/Shaders/PortalAperture.hlsl"
    )
    target_link_libraries(LuoNative PRIVATE d3d11 dxgi d3dcompiler user32 gdi32)
endif()

if(EXISTS "${PROJECT_SOURCE_DIR}/Tests/MediaFoundationLoader/LoaderTests.cpp")
    add_executable(MediaFoundationLoaderTests Tests/MediaFoundationLoader/LoaderTests.cpp Engine/Native/src/media_foundation.cpp)
    target_include_directories(MediaFoundationLoaderTests PRIVATE Engine/Native/src)
endif()
