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
