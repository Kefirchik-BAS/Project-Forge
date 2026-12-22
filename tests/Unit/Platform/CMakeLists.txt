add_executable(forge_platform_unit_tests
    main.cpp
)

target_link_libraries(forge_platform_unit_tests
    PRIVATE
        forge_platform_host
)

target_compile_features(forge_platform_unit_tests PRIVATE cxx_std_20)

add_test(NAME platform.unit COMMAND forge_platform_unit_tests)

add_executable(forge_platform_path_tests
    path_tests.cpp
)

target_link_libraries(forge_platform_path_tests PRIVATE forge_platform_contracts)
target_compile_features(forge_platform_path_tests PRIVATE cxx_std_20)

add_test(NAME platform.project_paths COMMAND forge_platform_path_tests)

add_executable(forge_platform_filesystem_contract_tests
    filesystem_contract_tests.cpp
)

target_link_libraries(forge_platform_filesystem_contract_tests PRIVATE forge_platform_contracts)
target_compile_features(forge_platform_filesystem_contract_tests PRIVATE cxx_std_20)

add_test(NAME platform.filesystem_contracts COMMAND forge_platform_filesystem_contract_tests)

add_executable(forge_platform_sandboxed_filesystem_tests
    sandboxed_filesystem_tests.cpp
)

target_link_libraries(forge_platform_sandboxed_filesystem_tests PRIVATE forge_platform_host)
target_compile_features(forge_platform_sandboxed_filesystem_tests PRIVATE cxx_std_20)

add_test(NAME platform.sandboxed_filesystem COMMAND forge_platform_sandboxed_filesystem_tests)
