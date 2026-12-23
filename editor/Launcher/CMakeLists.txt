cmake_minimum_required(VERSION 3.20)
project(ForgeLauncher LANGUAGES CXX)
add_executable(ForgeLauncher WIN32 launcher.cpp)
target_compile_features(ForgeLauncher PRIVATE cxx_std_17)
target_compile_options(ForgeLauncher PRIVATE /utf-8)
set_target_properties(ForgeLauncher PROPERTIES
    MSVC_RUNTIME_LIBRARY "MultiThreaded"
    OUTPUT_NAME "Project Forge")
