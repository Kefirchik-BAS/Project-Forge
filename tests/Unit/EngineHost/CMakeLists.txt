add_executable(forge_engine_host_tests
    engine_host_tests.cpp
)

target_link_libraries(forge_engine_host_tests PRIVATE forge_engine_host)
target_compile_features(forge_engine_host_tests PRIVATE cxx_std_20)

add_test(NAME engine_host.startup COMMAND forge_engine_host_tests)

add_executable(forge_module_manager_tests
    module_manager_tests.cpp
)

target_link_libraries(forge_module_manager_tests PRIVATE forge_engine_host)
target_compile_features(forge_module_manager_tests PRIVATE cxx_std_20)

add_test(NAME engine_host.module_manager COMMAND forge_module_manager_tests)
