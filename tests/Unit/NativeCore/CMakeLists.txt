add_executable(forge_native_core_tests
    main.cpp
)

target_link_libraries(forge_native_core_tests PRIVATE Forge.Core)
target_compile_features(forge_native_core_tests PRIVATE cxx_std_20)

add_test(NAME core.native.unit COMMAND forge_native_core_tests)
