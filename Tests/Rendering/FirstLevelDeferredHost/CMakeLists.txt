cmake_minimum_required(VERSION 3.20)
project(LuoFirstLevelDeferredCapture LANGUAGES CXX)
if(NOT WIN32 OR NOT CMAKE_SIZEOF_VOID_P EQUAL 8 OR NOT IS_DIRECTORY "${LUO_STAGE}/Tests/Rendering")
    message(FATAL_ERROR "Windows x64 and a frozen LUO_STAGE are required.")
endif()
add_library(LuoFirstLevelDeferredCapture SHARED CaptureDeferred.cpp
    "${LUO_STAGE}/Engine/Native/src/media_foundation.cpp")
target_compile_features(LuoFirstLevelDeferredCapture PRIVATE cxx_std_20)
target_compile_definitions(LuoFirstLevelDeferredCapture PRIVATE LUO_BUILD)
target_include_directories(LuoFirstLevelDeferredCapture PRIVATE
    "${LUO_STAGE}/Tests/Rendering" "${LUO_STAGE}/Engine/Native/include" "${LUO_STAGE}/Engine/Native/src")
target_link_libraries(LuoFirstLevelDeferredCapture PRIVATE d3d11 dxgi d3dcompiler user32 gdi32 mfplat mfreadwrite mfuuid ole32)
