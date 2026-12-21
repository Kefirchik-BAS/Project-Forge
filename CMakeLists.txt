cmake_minimum_required(VERSION 3.28)

project(ProjectForgeBuildInfrastructure
    VERSION 0.1.0
    DESCRIPTION "Project Forge native build and test bootstrap"
    LANGUAGES C CXX
)

include(CTest)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

if(MSVC)
    add_compile_options(/W4 /WX /permissive-)
else()
    add_compile_options(-Wall -Wextra -Wpedantic -Werror)
endif()

add_subdirectory(engine/native/core)
add_subdirectory(engine/native/api)

if(BUILD_TESTING)
    add_subdirectory(tests/BuildSmoke/native)
    add_subdirectory(tests/Unit/NativeCore)
    add_subdirectory(tests/Integration/NativeAbi)
endif()
