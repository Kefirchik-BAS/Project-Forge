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

# Build the project-owned sprite and mesh shaders for the active native backend.
# Shader compilation is opt-in and happens at build time, never in the runtime process.
if(FORGE_ENABLE_BGFX_SHADER_COMPILER)
    if(WIN32)
        set(FORGE_SHADER_PLATFORM windows)
        set(FORGE_SHADER_PROFILE s_5_0)
    elseif(UNIX AND NOT APPLE)
        set(FORGE_SHADER_PLATFORM linux)
        set(FORGE_SHADER_PROFILE 330)
    else()
        message(FATAL_ERROR "Forge sprite shaders are not configured for this platform.")
    endif()

    set(FORGE_RENDERER_SHADER_OUTPUT_DIR "${CMAKE_BINARY_DIR}/forge-renderer-shaders")
    set(FORGE_RENDERER_SHADER_INPUT_DIR "${CMAKE_CURRENT_SOURCE_DIR}/shaders")
    set(FORGE_RENDERER_SHADER_INCLUDE_DIR "${FORGE_BGFX_SOURCE_DIR}/src")

    # Reuse only the host tool. Each build still compiles all shaders from source.
    if(FORGE_HOST_SHADERC)
        if(NOT IS_ABSOLUTE "${FORGE_HOST_SHADERC}" OR NOT EXISTS "${FORGE_HOST_SHADERC}")
            message(FATAL_ERROR "FORGE_HOST_SHADERC must point to an existing absolute executable path.")
        endif()
        set(forge_shader_command "${FORGE_HOST_SHADERC}")
        set(forge_shader_dependency "${FORGE_HOST_SHADERC}")
        message(STATUS "Using cached host shaderc: ${FORGE_HOST_SHADERC}")
    else()
        set(forge_shader_command "$<TARGET_FILE:shaderc>")
        set(forge_shader_dependency shaderc)
    endif()

    set(FORGE_RENDERER_SHADER_OUTPUTS)
    foreach(shader_kind IN ITEMS sprite mesh)
        foreach(shader_stage IN ITEMS vertex fragment)
            if(shader_stage STREQUAL "vertex")
                set(shader_source "${FORGE_RENDERER_SHADER_INPUT_DIR}/vs_${shader_kind}.sc")
                set(shader_output "${FORGE_RENDERER_SHADER_OUTPUT_DIR}/vs_${shader_kind}.bin")
            else()
                set(shader_source "${FORGE_RENDERER_SHADER_INPUT_DIR}/fs_${shader_kind}.sc")
                set(shader_output "${FORGE_RENDERER_SHADER_OUTPUT_DIR}/fs_${shader_kind}.bin")
            endif()

            set(shader_output "${shader_output}.h")
            add_custom_command(
                OUTPUT "${shader_output}"
                COMMAND ${CMAKE_COMMAND} -E make_directory "${FORGE_RENDERER_SHADER_OUTPUT_DIR}"
                COMMAND "${forge_shader_command}"
                    --bin2c forge_${shader_kind}_${shader_stage}
                    --platform ${FORGE_SHADER_PLATFORM}
                    --type ${shader_stage}
                    --varyingdef "${FORGE_RENDERER_SHADER_INPUT_DIR}/varying.def.sc"
                    -i "${FORGE_RENDERER_SHADER_INCLUDE_DIR}"
                    -f "${shader_source}"
                    -o "${shader_output}"
                    -p ${FORGE_SHADER_PROFILE}
                DEPENDS "${forge_shader_dependency}" "${shader_source}" "${FORGE_RENDERER_SHADER_INPUT_DIR}/varying.def.sc"
                COMMENT "Compiling Forge ${shader_stage} ${shader_kind} shader for ${FORGE_SHADER_PLATFORM}"
                VERBATIM
            )
            list(APPEND FORGE_RENDERER_SHADER_OUTPUTS "${shader_output}")
        endforeach()
    endforeach()

    add_custom_target(forge_renderer_shaders DEPENDS ${FORGE_RENDERER_SHADER_OUTPUTS})
    add_dependencies(forge_renderer forge_renderer_shaders)
    target_include_directories(forge_renderer PRIVATE "${FORGE_RENDERER_SHADER_OUTPUT_DIR}")
    target_compile_definitions(forge_renderer PRIVATE FORGE_SPRITES=1)
    target_compile_definitions(forge_renderer_smoke PRIVATE FORGE_SPRITES=1)
    target_link_libraries(forge_renderer_smoke PRIVATE forge_renderer)
endif()
