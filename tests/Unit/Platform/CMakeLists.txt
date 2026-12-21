add_executable(forge_platform_unit_tests
    main.cpp
)

target_link_libraries(forge_platform_unit_tests
    PRIVATE
        forge_platform_host
)

target_compile_features(forge_platform_unit_tests PRIVATE cxx_std_20)

add_test(NAME platform.unit COMMAND forge_platform_unit_tests)
