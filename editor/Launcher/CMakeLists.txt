cmake_minimum_required(VERSION 3.20)
project(ForgeLauncher LANGUAGES CXX RC)
add_executable(ForgeLauncher WIN32 launcher.cpp launcher.rc)
target_include_directories(ForgeLauncher PRIVATE "${CMAKE_CURRENT_SOURCE_DIR}/../ProjectForge.Editor/Assets")
target_compile_features(ForgeLauncher PRIVATE cxx_std_17)
target_compile_options(ForgeLauncher PRIVATE /utf-8)
set_target_properties(ForgeLauncher PROPERTIES
    MSVC_RUNTIME_LIBRARY "MultiThreaded"
    OUTPUT_NAME "Project Forge")
