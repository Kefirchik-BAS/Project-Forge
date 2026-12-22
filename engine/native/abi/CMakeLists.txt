add_library(forge_abi STATIC
    src/abi.cpp
)

target_include_directories(forge_abi
    PUBLIC
        ${CMAKE_CURRENT_SOURCE_DIR}/include
)

target_link_libraries(forge_abi
    PUBLIC
        forge_engine_host
        forge_platform_host
        forge_core
)

target_compile_features(forge_abi PUBLIC cxx_std_20)

target_compile_definitions(forge_abi
    PUBLIC
        FORGE_STATIC
    PRIVATE
        FORGE_ENGINE_VERSION_MAJOR=${PROJECT_VERSION_MAJOR}
        FORGE_ENGINE_VERSION_MINOR=${PROJECT_VERSION_MINOR}
        FORGE_ENGINE_VERSION_PATCH=${PROJECT_VERSION_PATCH}
)
