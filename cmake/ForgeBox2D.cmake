# Experimental opt-in backend. The default editor build remains dependency-free.
include(FetchContent)
set(BOX2D_DISABLE_SIMD ON CACHE BOOL "" FORCE)
set(BOX2D_DOUBLE_PRECISION OFF CACHE BOOL "" FORCE)
set(BOX2D_PROFILE OFF CACHE BOOL "" FORCE)
set(BOX2D_SAMPLES OFF CACHE BOOL "" FORCE)
set(BOX2D_BENCHMARKS OFF CACHE BOOL "" FORCE)
set(BOX2D_DOCS OFF CACHE BOOL "" FORCE)
set(BOX2D_UNIT_TESTS OFF CACHE BOOL "" FORCE)
set(BUILD_SHARED_LIBS OFF)
FetchContent_Declare(
    forge_box2d
    URL https://codeload.github.com/erincatto/box2d/tar.gz/178495ba35695aefe9c321e569d2277f06db3b90
    URL_HASH SHA256=f226d0684c46d06ddbc947c2ab33758cb220eca6624549778250e94f845097c9
    DOWNLOAD_EXTRACT_TIMESTAMP FALSE
)
FetchContent_MakeAvailable(forge_box2d)
set_target_properties(box2d PROPERTIES POSITION_INDEPENDENT_CODE ON)
# Keep strict warnings for Forge itself, not upstream code.
if(MSVC)
    target_compile_options(box2d PRIVATE /WX-)
else()
    target_compile_options(box2d PRIVATE -Wno-error)
endif()
