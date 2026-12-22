add_library(forge_core STATIC
    src/lifecycle.cpp
)

target_include_directories(forge_core
    PUBLIC
        ${CMAKE_CURRENT_SOURCE_DIR}/include
)

target_compile_features(forge_core PUBLIC cxx_std_20)

if(BUILD_TESTING)
    add_executable(forge_core_tests
        tests/lifecycle_tests.cpp
    )

    target_link_libraries(forge_core_tests PRIVATE forge_core)

    add_test(
        NAME core.lifecycle.contract
        COMMAND forge_core_tests
    )
endif()
