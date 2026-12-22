cmake_minimum_required(VERSION 3.20)
project(LuoProductionAntialiasing LANGUAGES CXX)
if(NOT WIN32 OR NOT CMAKE_SIZEOF_VOID_P EQUAL 8 OR NOT DEFINED LUO_SNAPSHOT)
    message(FATAL_ERROR "Windows x64 and LUO_SNAPSHOT are required")
endif()
add_executable(LuoProductionAntialiasing ProductionAntialiasing.cpp)
target_compile_features(LuoProductionAntialiasing PRIVATE cxx_std_20)
target_include_directories(LuoProductionAntialiasing PRIVATE "${LUO_SNAPSHOT}/Engine/Native/include")
include("${CMAKE_CURRENT_LIST_DIR}/../PublishedNative.cmake")
target_link_libraries(LuoProductionAntialiasing PRIVATE LuoPublishedNative user32)
add_custom_command(TARGET LuoProductionAntialiasing POST_BUILD
    COMMAND ${CMAKE_COMMAND} -E copy_if_different
    "${LUO_NATIVE_DLL}" "$<TARGET_FILE_DIR:LuoProductionAntialiasing>")
