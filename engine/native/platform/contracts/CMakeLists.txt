add_library(forge_platform_contracts INTERFACE)

target_include_directories(forge_platform_contracts
    INTERFACE
        ${CMAKE_CURRENT_SOURCE_DIR}/include
)

target_compile_features(forge_platform_contracts INTERFACE cxx_std_20)
