add_library(forge_platform_host STATIC
    src/system_monotonic_clock.cpp
)

target_include_directories(forge_platform_host
    PUBLIC
        ${CMAKE_CURRENT_SOURCE_DIR}/include
)

target_link_libraries(forge_platform_host
    PUBLIC
        forge_core
        forge_platform_contracts
)

target_compile_features(forge_platform_host PUBLIC cxx_std_20)
