# Project Forge's pinned, opt-in bgfx dependency.
#
# The default editor/runtime build does not download or compile third-party code.
# Enable explicitly with -DFORGE_ENABLE_BGFX_RENDERER=ON when preparing renderer work.

include(FetchContent)

# Keep optional tools disabled unless the renderer explicitly needs the shader compiler.
# The shader compiler is build-time only; the editor/runtime does not execute shaderc.
if(FORGE_ENABLE_BGFX_SHADER_COMPILER)
    set(BGFX_BUILD_TOOLS ON CACHE BOOL "" FORCE)
    set(BGFX_BUILD_TOOLS_SHADER ON CACHE BOOL "" FORCE)
else()
    set(BGFX_BUILD_TOOLS OFF CACHE BOOL "" FORCE)
    set(BGFX_BUILD_TOOLS_SHADER OFF CACHE BOOL "" FORCE)
endif()
set(BGFX_BUILD_TOOLS_BIN2C OFF CACHE BOOL "" FORCE)
set(BGFX_BUILD_TOOLS_GEOMETRY OFF CACHE BOOL "" FORCE)
set(BGFX_BUILD_TOOLS_TEXTURE OFF CACHE BOOL "" FORCE)
set(BGFX_BUILD_EXAMPLES OFF CACHE BOOL "" FORCE)
set(BGFX_BUILD_TESTS OFF CACHE BOOL "" FORCE)
set(BGFX_INSTALL OFF CACHE BOOL "" FORCE)
set(BGFX_CUSTOM_TARGETS OFF CACHE BOOL "" FORCE)
set(BGFX_CONFIG_VIDEO OFF CACHE BOOL "" FORCE)
set(BGFX_CONFIG_RENDERER_WEBGPU OFF CACHE BOOL "" FORCE)
# The first Linux surface adapter uses X11; do not link an unimplemented Wayland path.
set(BGFX_WITH_WAYLAND OFF CACHE BOOL "" FORCE)
set(BGFX_LIBRARY_TYPE STATIC CACHE STRING "" FORCE)
set(BIMG_CONFIG_DECODE_ENABLE OFF CACHE BOOL "" FORCE)
set(BIMG_CONFIG_PARSE_ENABLE OFF CACHE BOOL "" FORCE)
set(BIMG_CONFIG_USE_WIC OFF CACHE BOOL "" FORCE)
set(BIMG_CONFIG_USE_STB_IMAGE OFF CACHE BOOL "" FORCE)

# The wrapper declares these three exact commits itself. Declare them first so CMake
# fetches bounded, SHA256-checked source archives rather than cloning four full histories.
# Local FETCHCONTENT_SOURCE_DIR_* overrides remain available for offline builds.
FetchContent_Declare(bx
    URL https://codeload.github.com/bkaradzic/bx/tar.gz/48c6256c69b6e365357ff5d7c05dbafe91ad7b9a
    URL_HASH SHA256=c405d024c9dc11c5bbe8227c073b33f2d927ffc57927a6489283905172231e58
    DOWNLOAD_EXTRACT_TIMESTAMP FALSE)
FetchContent_Declare(bimg
    URL https://codeload.github.com/bkaradzic/bimg/tar.gz/8ac8ecf85671fb4923bf8e4ca53c1af38563298a
    URL_HASH SHA256=9b294fc76ca5adef5cadb72bc3a8a1b58d333735a2dfd79ef8ff3ec29978e8d6
    DOWNLOAD_EXTRACT_TIMESTAMP FALSE)
FetchContent_Declare(bgfx
    URL https://codeload.github.com/bkaradzic/bgfx/tar.gz/991098b5e9bd56d09c09c8d97ed144b098557d86
    URL_HASH SHA256=f4151c2b454d8aa18ddf878be7348ca713bab38ecf87bf400e1807749a1ac9e0
    DOWNLOAD_EXTRACT_TIMESTAMP FALSE)
FetchContent_Declare(forge_bgfx
    URL https://codeload.github.com/bkaradzic/bgfx.cmake/tar.gz/bde764cb5c705241fb9cb1bab22cc9e7327e61cb
    URL_HASH SHA256=8413ae2c14d713ccbeb88fe5ef7af95f2f64600f9bfa34707439d0c10e5055f4
    DOWNLOAD_EXTRACT_TIMESTAMP FALSE)

FetchContent_MakeAvailable(forge_bgfx)

if(FORGE_ENABLE_BGFX_SHADER_COMPILER)
    if(NOT TARGET shaderc)
        message(FATAL_ERROR "The pinned bgfx shader compiler target was not created.")
    endif()

    # Forge only targets HLSL/DXBC and desktop GLSL for the current D3D11/OpenGL backends.
    # Exclude the optional WGSL frontend so its Dawn/Tint implementation is not built or linked.
    get_target_property(forge_shaderc_sources shaderc SOURCES)
    list(FILTER forge_shaderc_sources EXCLUDE REGEX "shaderc_wgsl\\.cpp$")
    set_property(TARGET shaderc PROPERTY SOURCES "${forge_shaderc_sources}")
    # The upstream dispatcher still references compileWgslShader without Tint.
    target_sources(shaderc PRIVATE "${CMAKE_CURRENT_LIST_DIR}/shaderc_wgsl_disabled.cpp")
    get_target_property(forge_shaderc_links shaderc LINK_LIBRARIES)
    list(REMOVE_ITEM forge_shaderc_links tint)
    set_property(TARGET shaderc PROPERTY LINK_LIBRARIES "${forge_shaderc_links}")
    if(TARGET tint)
        set_target_properties(tint PROPERTIES EXCLUDE_FROM_ALL TRUE)
    endif()

    # The wrapper populates bgfx as a nested FetchContent dependency.
    FetchContent_GetProperties(bgfx SOURCE_DIR FORGE_BGFX_SOURCE_DIR)
    if(NOT FORGE_BGFX_SOURCE_DIR OR NOT EXISTS "${FORGE_BGFX_SOURCE_DIR}/src/bgfx_shader.sh")
        message(FATAL_ERROR "Could not locate the pinned bgfx shader include directory.")
    endif()
    target_include_directories(shaderc PRIVATE "${FORGE_BGFX_SOURCE_DIR}/tools/shaderc")
endif()

# bgfx/bx/bimg are static libraries linked into forge_abi_shared.
# Build them as PIC on ELF platforms so the shared ABI can safely include them.
foreach(forge_bgfx_target IN ITEMS bx bimg bgfx)
    if(TARGET ${forge_bgfx_target})
        set_target_properties(${forge_bgfx_target} PROPERTIES POSITION_INDEPENDENT_CODE ON)
    endif()
endforeach()

# The parent project treats its own warnings as errors. Do not impose that policy
# on independently maintained upstream sources: compilers can emit new warnings
# for unchanged third-party code as toolchains evolve.
foreach(forge_bgfx_target IN ITEMS
        bx bimg bgfx bgfx-vertexlayout
        shaderc glslang spirv-opt spirv-cross
        spirv-cross-core spirv-cross-glsl spirv-cross-hlsl
        SPIRV-Tools-static SPIRV-Tools-opt)
    if(TARGET ${forge_bgfx_target})
        get_target_property(forge_bgfx_target_type ${forge_bgfx_target} TYPE)
        if(NOT forge_bgfx_target_type STREQUAL "INTERFACE_LIBRARY")
            # Third-party code keeps its own warnings visible without inheriting Forge's /WX or -Werror policy.
            if(MSVC)
                target_compile_options(${forge_bgfx_target} PRIVATE /WX-)
            elseif(CMAKE_CXX_COMPILER_ID MATCHES "GNU|Clang|AppleClang")
                target_compile_options(${forge_bgfx_target} PRIVATE -Wno-error)
            endif()
        endif()
    endif()
endforeach()
