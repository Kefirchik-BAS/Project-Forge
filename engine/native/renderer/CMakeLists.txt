add_library(forge_renderer STATIC
    src/bgfx_renderer.cpp
)

target_include_directories(forge_renderer
    PUBLIC
        ${CMAKE_CURRENT_SOURCE_DIR}/include
)

target_link_libraries(forge_renderer
    PUBLIC
        bgfx
)

target_compile_features(forge_renderer PUBLIC cxx_std_20)
target_compile_definitions(forge_renderer PUBLIC FORGE_RENDERER_HAS_BGFX=1)

set_target_properties(forge_renderer PROPERTIES POSITION_INDEPENDENT_CODE ON)

# A real native-window smoke executable validates device creation, frame submission, resize and teardown.
add_executable(forge_renderer_smoke tests/renderer_smoke.cpp)
target_compile_features(forge_renderer_smoke PRIVATE cxx_std_20)
target_link_libraries(forge_renderer_smoke PRIVATE forge_abi_shared)
if(WIN32)
    target_compile_definitions(forge_renderer_smoke PRIVATE WIN32_LEAN_AND_MEAN NOMINMAX)
    target_link_libraries(forge_renderer_smoke PRIVATE user32)
elseif(UNIX AND NOT APPLE)
    find_package(X11 REQUIRED)
    target_link_libraries(forge_renderer_smoke PRIVATE X11::X11)
endif()
set_target_properties(forge_renderer_smoke PROPERTIES
    RUNTIME_OUTPUT_DIRECTORY "${CMAKE_BINARY_DIR}/renderer-smoke"
    RUNTIME_OUTPUT_DIRECTORY_RELEASE "${CMAKE_BINARY_DIR}/renderer-smoke"
)
add_custom_command(TARGET forge_renderer_smoke POST_BUILD
    COMMAND ${CMAKE_COMMAND} -E copy_if_different
        $<TARGET_FILE:forge_abi_shared>
        $<TARGET_FILE_DIR:forge_renderer_smoke>
)
