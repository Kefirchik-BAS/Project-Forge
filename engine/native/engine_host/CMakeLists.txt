add_library(forge_engine_host STATIC
    src/engine_host.cpp
    src/module_manager.cpp
)

target_include_directories(forge_engine_host
    PUBLIC
        ${CMAKE_CURRENT_SOURCE_DIR}/include
)

target_link_libraries(forge_engine_host
    PUBLIC
        forge_core
        forge_platform_host
)

target_compile_features(forge_engine_host PUBLIC cxx_std_20)
