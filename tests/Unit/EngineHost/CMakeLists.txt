add_executable(forge_engine_host_tests
    engine_host_tests.cpp
)

target_link_libraries(forge_engine_host_tests PRIVATE forge_engine_host)
target_compile_features(forge_engine_host_tests PRIVATE cxx_std_20)

add_test(NAME engine_host.startup COMMAND forge_engine_host_tests)
