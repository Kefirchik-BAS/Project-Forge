find_package(Threads REQUIRED)

add_executable(forge_core_unit_tests
    main.cpp
)

target_link_libraries(forge_core_unit_tests
    PRIVATE
        forge_core
        Threads::Threads
)

target_compile_features(forge_core_unit_tests PRIVATE cxx_std_20)

add_test(NAME core.unit COMMAND forge_core_unit_tests)

add_executable(forge_abi_layout_tests
    abi_layout_tests.cpp
)

target_link_libraries(forge_abi_layout_tests PRIVATE forge_abi)
target_compile_features(forge_abi_layout_tests PRIVATE cxx_std_20)

add_test(NAME core.abi.layout COMMAND forge_abi_layout_tests)

add_executable(forge_abi_header_c_test
    abi_header_c_test.c
)

target_compile_features(forge_abi_header_c_test PRIVATE c_std_11)
target_link_libraries(forge_abi_header_c_test PRIVATE forge_abi)

add_test(NAME core.abi.c_header COMMAND forge_abi_header_c_test)

add_executable(forge_abi_version_tests
    abi_version_tests.cpp
)

target_link_libraries(forge_abi_version_tests PRIVATE forge_abi)
target_compile_features(forge_abi_version_tests PRIVATE cxx_std_20)
if(FORGE_ENABLE_BOX2D)
    target_compile_definitions(forge_abi_version_tests PRIVATE FORGE_EXPECT_BOX2D)
endif()

if(FORGE_ENABLE_JOLT)
    target_compile_definitions(forge_abi_version_tests PRIVATE FORGE_EXPECT_JOLT)
endif()

add_test(NAME core.abi.version_query COMMAND forge_abi_version_tests)

add_executable(forge_transaction_tests
    transaction_tests.cpp
)

target_link_libraries(forge_transaction_tests PRIVATE forge_core)
target_compile_features(forge_transaction_tests PRIVATE cxx_std_20)

add_test(NAME core.transactions COMMAND forge_transaction_tests)

add_executable(forge_journal_codec_tests
    journal_codec_tests.cpp
)

target_link_libraries(forge_journal_codec_tests PRIVATE forge_core)
target_compile_features(forge_journal_codec_tests PRIVATE cxx_std_20)

add_test(NAME core.journal_codec COMMAND forge_journal_codec_tests)

add_executable(forge_recovery_tests
    recovery_tests.cpp
)

target_link_libraries(forge_recovery_tests PRIVATE forge_core)
target_compile_features(forge_recovery_tests PRIVATE cxx_std_20)

add_test(NAME core.recovery COMMAND forge_recovery_tests)

add_executable(forge_recovery_executor_tests
    recovery_executor_tests.cpp
)

target_link_libraries(forge_recovery_executor_tests PRIVATE forge_core)
target_compile_features(forge_recovery_executor_tests PRIVATE cxx_std_20)

add_test(NAME core.recovery.executor COMMAND forge_recovery_executor_tests)

# Exercise the exact internal ABI component codecs through the real ECS snapshot contract.
add_executable(forge_runtime_components_tests runtime_components_tests.cpp)
target_include_directories(forge_runtime_components_tests PRIVATE ${PROJECT_SOURCE_DIR}/engine/native/abi/src)
target_link_libraries(forge_runtime_components_tests PRIVATE forge_abi)
target_compile_features(forge_runtime_components_tests PRIVATE cxx_std_20)
add_test(NAME core.abi.runtime_components COMMAND forge_runtime_components_tests)
