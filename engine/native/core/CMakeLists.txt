add_library(Forge.Core STATIC
    src/engine_core.cpp
    src/job_system.cpp
    src/logger.cpp
    src/memory_tracker.cpp
)

target_include_directories(Forge.Core
    PUBLIC
        ${CMAKE_CURRENT_SOURCE_DIR}/include
)

target_compile_features(Forge.Core PUBLIC cxx_std_20)
set_target_properties(Forge.Core PROPERTIES
    CXX_EXTENSIONS OFF
    POSITION_INDEPENDENT_CODE ON
)
