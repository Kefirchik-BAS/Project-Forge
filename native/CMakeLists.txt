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

    add_executable(forge_abi_layout_tests
        tests/abi_layout_tests.cpp
    )

    target_include_directories(forge_abi_layout_tests PRIVATE ${CMAKE_CURRENT_SOURCE_DIR}/include)
    target_compile_features(forge_abi_layout_tests PRIVATE cxx_std_20)

    add_test(
        NAME abi.layout.contract
        COMMAND forge_abi_layout_tests
    )

    add_executable(forge_abi_header_c_test
        tests/abi_header_c_test.c
    )

    target_include_directories(forge_abi_header_c_test PRIVATE ${CMAKE_CURRENT_SOURCE_DIR}/include)
    target_compile_features(forge_abi_header_c_test PRIVATE c_std_11)

    add_test(
        NAME abi.c_header.compatibility
        COMMAND forge_abi_header_c_test
    )
endif()
