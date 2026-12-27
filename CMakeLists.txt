cmake_minimum_required(VERSION 3.28)
cmake_policy(SET CMP0091 NEW)

project(ProjectForge
    VERSION 0.1.0
    DESCRIPTION "Project Forge native engine and build infrastructure"
    LANGUAGES C CXX
)

include(CTest)

set(CMAKE_C_STANDARD 11)
set(CMAKE_C_STANDARD_REQUIRED ON)
set(CMAKE_C_EXTENSIONS OFF)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

if(MSVC)
    # Link the static MSVC runtime so the editor's native ABI DLL does not require
    # separately installed VCRUNTIME140/MSVCP140 redistributables.
    set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>" CACHE STRING "MSVC runtime library" FORCE)
    add_compile_options(/W4 /WX)
    add_compile_options("$<$<COMPILE_LANGUAGE:CXX>:/permissive->")
else()
    add_compile_options(-Wall -Wextra -Wpedantic -Werror)
endif()

# Dependency direction is explicit: Contracts -> Core -> Platform.Host -> Engine.Host -> ABI.
add_subdirectory(engine/native/platform/contracts)
add_subdirectory(engine/native/core)
add_subdirectory(engine/native/ecs)
add_subdirectory(engine/native/input)
add_subdirectory(engine/native/platform/host)
add_subdirectory(engine/native/engine_host)
add_subdirectory(engine/native/abi)

option(FORGE_ENABLE_BGFX_RENDERER "Fetch and build the pinned bgfx renderer dependency" OFF)
option(FORGE_ENABLE_BGFX_SHADER_COMPILER "Build the pinned bgfx shader compiler and Forge sprite shaders" OFF)
if(FORGE_ENABLE_BGFX_SHADER_COMPILER AND NOT FORGE_ENABLE_BGFX_RENDERER)
    message(FATAL_ERROR "FORGE_ENABLE_BGFX_SHADER_COMPILER requires FORGE_ENABLE_BGFX_RENDERER=ON")
endif()
if(FORGE_ENABLE_BGFX_RENDERER)
    include(cmake/ForgeBgfx.cmake)
    add_subdirectory(engine/native/renderer)
    target_link_libraries(forge_abi PUBLIC forge_renderer)
    target_link_libraries(forge_abi_shared PRIVATE forge_renderer)
endif()

option(FORGE_ENABLE_BOX2D "Fetch and build the pinned experimental 2D physics backend" OFF)
if(FORGE_ENABLE_BOX2D)
    include(cmake/ForgeBox2D.cmake)
    add_subdirectory(engine/native/physics2d)
    if(BUILD_TESTING)
        add_subdirectory(tests/Unit/Physics2D)
    endif()
endif()

option(FORGE_ENABLE_JOLT "Fetch and build the pinned experimental 3D physics backend" OFF)
if(FORGE_ENABLE_JOLT)
    include(cmake/ForgeJolt.cmake)
    add_subdirectory(engine/native/physics3d)
    if(BUILD_TESTING)
        add_subdirectory(tests/Unit/Physics3D)
    endif()
endif()

option(FORGE_BUILD_BENCHMARKS "Build standalone Project Forge performance benchmarks" OFF)
if(FORGE_BUILD_BENCHMARKS)
    add_subdirectory(benchmarks/native/ecs)
    add_subdirectory(benchmarks/native/snapshot2d)
endif()

if(BUILD_TESTING)
    add_subdirectory(tests/BuildSmoke/native)
    add_subdirectory(tests/Unit/Core)
    add_subdirectory(tests/Unit/ECS)
    add_subdirectory(tests/Unit/Input)
    add_subdirectory(tests/Unit/Platform)
    add_subdirectory(tests/Unit/EngineHost)
endif()
