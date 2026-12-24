add_library(forge_abi STATIC
    src/abi.cpp
    src/runtime_components.cpp
)

target_include_directories(forge_abi
    PUBLIC
        ${CMAKE_CURRENT_SOURCE_DIR}/include
)

target_link_libraries(forge_abi
    PUBLIC
        forge_engine_host
        forge_platform_host
        forge_ecs
        forge_input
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

# Build the same C ABI surface as a shared library for native/managed interop.
# Static dependencies are position-independent so they can be linked into the shared host.
set_target_properties(forge_core forge_ecs forge_platform_host forge_engine_host forge_input PROPERTIES
    POSITION_INDEPENDENT_CODE ON
)

add_library(forge_abi_shared SHARED
    src/abi.cpp
    src/runtime_components.cpp
)

target_include_directories(forge_abi_shared
    PUBLIC
        ${CMAKE_CURRENT_SOURCE_DIR}/include
)

target_link_libraries(forge_abi_shared
    PRIVATE
        forge_engine_host
        forge_platform_host
        forge_ecs
        forge_input
        forge_core
)

target_compile_features(forge_abi_shared PUBLIC cxx_std_20)

target_compile_definitions(forge_abi_shared
    PRIVATE
        FORGE_BUILDING_ENGINE
        FORGE_ENGINE_VERSION_MAJOR=${PROJECT_VERSION_MAJOR}
        FORGE_ENGINE_VERSION_MINOR=${PROJECT_VERSION_MINOR}
        FORGE_ENGINE_VERSION_PATCH=${PROJECT_VERSION_PATCH}
)

set_target_properties(forge_abi_shared PROPERTIES
    OUTPUT_NAME forge_abi
    CXX_VISIBILITY_PRESET hidden
    VISIBILITY_INLINES_HIDDEN YES
    RUNTIME_OUTPUT_DIRECTORY "${CMAKE_BINARY_DIR}/bin"
    LIBRARY_OUTPUT_DIRECTORY "${CMAKE_BINARY_DIR}/bin"
    ARCHIVE_OUTPUT_DIRECTORY "${CMAKE_BINARY_DIR}/lib"
)

foreach(configuration IN ITEMS DEBUG RELEASE RELWITHDEBINFO MINSIZEREL)
    set_target_properties(forge_abi_shared PROPERTIES
        RUNTIME_OUTPUT_DIRECTORY_${configuration} "${CMAKE_BINARY_DIR}/bin"
        LIBRARY_OUTPUT_DIRECTORY_${configuration} "${CMAKE_BINARY_DIR}/bin"
        ARCHIVE_OUTPUT_DIRECTORY_${configuration} "${CMAKE_BINARY_DIR}/lib"
    )
endforeach()

file(GENERATE
    OUTPUT "${CMAKE_BINARY_DIR}/forge_abi_shared_path.txt"
    CONTENT "$<TARGET_FILE:forge_abi_shared>"
)
