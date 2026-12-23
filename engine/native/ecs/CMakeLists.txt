add_library(forge_ecs STATIC
    src/world.cpp
    src/component_registry.cpp
    src/component_chunk.cpp
    src/archetype.cpp
    src/archetype_storage.cpp
    src/entity_command_buffer.cpp
    src/system_scheduler.cpp
    src/frame_runner.cpp
    src/serialization.cpp
)

target_include_directories(forge_ecs
    PUBLIC
        ${CMAKE_CURRENT_SOURCE_DIR}/include
)

target_link_libraries(forge_ecs
    PUBLIC
        forge_core
)

target_compile_features(forge_ecs PUBLIC cxx_std_20)

target_compile_definitions(forge_ecs
    PUBLIC
        FORGE_STATIC
)
