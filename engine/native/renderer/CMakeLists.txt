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
