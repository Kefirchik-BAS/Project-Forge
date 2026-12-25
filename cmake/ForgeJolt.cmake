# Experimental opt-in 3D CPU solver. Exact immutable upstream commit and archive SHA.
include(FetchContent)
function(forge_configure_jolt)
# Keep Jolt private, CPU-only, portable x64 (no optional AVX/SSE4 ISA requirement).
# Normal variables are scoped to this dependency, not global CACHE options for other backends.
foreach(option IN ITEMS JPH_BUILD_SHARED_LIBS DOUBLE_PRECISION INTERPROCEDURAL_OPTIMIZATION
        OVERRIDE_CXX_FLAGS GENERATE_DEBUG_SYMBOLS ENABLE_ALL_WARNINGS ENABLE_INSTALL
        USE_SSE4_1 USE_SSE4_2 USE_AVX USE_AVX2 USE_AVX512 USE_LZCNT USE_TZCNT USE_F16C USE_FMADD
        JPH_USE_DX12 JPH_USE_VK JPH_USE_MTL JPH_USE_CPU_COMPUTE
        DEBUG_RENDERER_IN_DEBUG_AND_RELEASE DEBUG_RENDERER_IN_DISTRIBUTION
        PROFILER_IN_DEBUG_AND_RELEASE PROFILER_IN_DISTRIBUTION FLOATING_POINT_EXCEPTIONS_ENABLED)
    set(${option} OFF)
endforeach()
# Upstream Jolt is included as a subproject, so examples/tests/viewer are not configured.
FetchContent_Declare(forge_jolt
    URL https://codeload.github.com/jrouwe/JoltPhysics/tar.gz/cf16769bb0ede9c45d57d06068ff0689e9702f5c
    URL_HASH SHA256=4a6b3fed152fd0fa3d9a855f0e8ed06e74ecd5fa1021ae2e1fc3249c30d769bd
    DOWNLOAD_EXTRACT_TIMESTAMP FALSE
    SOURCE_SUBDIR Build
)
FetchContent_MakeAvailable(forge_jolt)
set_target_properties(Jolt PROPERTIES POSITION_INDEPENDENT_CODE ON)
if(MSVC)
    target_compile_options(Jolt PRIVATE /WX-)
else()
    target_compile_options(Jolt PRIVATE -Wno-error)
endif()
endfunction()
forge_configure_jolt()
