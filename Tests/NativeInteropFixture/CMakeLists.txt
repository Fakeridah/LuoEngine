cmake_minimum_required(VERSION 3.20)
project(LuoNativeInteropFixture LANGUAGES CXX)
add_library(FixtureMathNative SHARED Add.cpp)
target_compile_features(FixtureMathNative PRIVATE cxx_std_20)
