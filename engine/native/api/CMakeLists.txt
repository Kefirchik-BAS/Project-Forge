add_library(Forge.Native SHARED
    src/forge_api.cpp
)

target_compile_definitions(Forge.Native PRIVATE FORGE_BUILDING_ENGINE)
target_include_directories(Forge.Native
    PUBLIC
        ${CMAKE_CURRENT_SOURCE_DIR}/include
)
target_link_libraries(Forge.Native PRIVATE Forge.Core)
target_compile_features(Forge.Native PUBLIC cxx_std_20)
set_target_properties(Forge.Native PROPERTIES
    CXX_EXTENSIONS OFF
    OUTPUT_NAME "Forge.Native"
    RUNTIME_OUTPUT_DIRECTORY "${CMAKE_BINARY_DIR}/bin/$<CONFIG>"
    LIBRARY_OUTPUT_DIRECTORY "${CMAKE_BINARY_DIR}/bin/$<CONFIG>"
    ARCHIVE_OUTPUT_DIRECTORY "${CMAKE_BINARY_DIR}/lib/$<CONFIG>"
)
