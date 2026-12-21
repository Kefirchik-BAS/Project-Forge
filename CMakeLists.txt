cmake_minimum_required(VERSION 3.28)

project(ProjectForgeBuildInfrastructure
    VERSION 0.1.0
    DESCRIPTION "Project Forge native build and test bootstrap"
    LANGUAGES CXX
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

# Dependency direction is explicit: Contracts -> Core -> Platform.Host.
add_subdirectory(engine/native/platform/contracts)
add_subdirectory(engine/native/core)
add_subdirectory(engine/native/platform/host)

if(BUILD_TESTING)
    add_subdirectory(tests/BuildSmoke/native)
    add_subdirectory(tests/Unit/Core)
    add_subdirectory(tests/Unit/Platform)
endif()
