# Project Forge's pinned, opt-in bgfx dependency.
#
# The default editor/runtime build does not download or compile third-party code.
# Enable explicitly with -DFORGE_ENABLE_BGFX_RENDERER=ON when preparing renderer work.

include(FetchContent)

# Disable optional tools, examples, tests, video and image decoders/parsers.
# Project Forge owns asset decoding/import and only uploads validated pixel data.
set(BGFX_BUILD_TOOLS OFF CACHE BOOL "" FORCE)
set(BGFX_BUILD_TOOLS_BIN2C OFF CACHE BOOL "" FORCE)
set(BGFX_BUILD_TOOLS_SHADER OFF CACHE BOOL "" FORCE)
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

FetchContent_Declare(
    forge_bgfx
    GIT_REPOSITORY https://github.com/bkaradzic/bgfx.cmake.git
    GIT_TAG bde764cb5c705241fb9cb1bab22cc9e7327e61cb
    GIT_SHALLOW FALSE
)

FetchContent_MakeAvailable(forge_bgfx)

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
foreach(forge_bgfx_target IN ITEMS bx bimg bgfx)
    if(TARGET ${forge_bgfx_target})
        if(MSVC)
            target_compile_options(${forge_bgfx_target} PRIVATE /WX-)
        elseif(CMAKE_CXX_COMPILER_ID MATCHES "GNU|Clang|AppleClang")
            target_compile_options(${forge_bgfx_target} PRIVATE -Wno-error)
        endif()
    endif()
endforeach()
