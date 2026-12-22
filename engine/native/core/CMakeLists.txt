find_package(Threads REQUIRED)

add_library(forge_core STATIC
    src/abi.cpp
    src/time.cpp
    src/lifecycle.cpp
    src/job_system.cpp
    src/memory.cpp
    src/logger.cpp
    src/uuid.cpp
    src/transaction.cpp
    src/journal_codec.cpp
    src/recovery.cpp
    src/recovery_executor.cpp
)

target_include_directories(forge_core
    PUBLIC
        ${CMAKE_CURRENT_SOURCE_DIR}/include
)

target_link_libraries(forge_core
    PUBLIC
        forge_platform_contracts
        Threads::Threads
)

target_compile_features(forge_core PUBLIC cxx_std_20)

target_compile_definitions(forge_core
    PUBLIC
        FORGE_STATIC
    PRIVATE
        FORGE_ENGINE_VERSION_MAJOR=${PROJECT_VERSION_MAJOR}
        FORGE_ENGINE_VERSION_MINOR=${PROJECT_VERSION_MINOR}
        FORGE_ENGINE_VERSION_PATCH=${PROJECT_VERSION_PATCH}
)
