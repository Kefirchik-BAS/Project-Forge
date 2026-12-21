add_library(forge_abi_c_header_smoke OBJECT
    header_c_smoke.c
)
target_include_directories(forge_abi_c_header_smoke PRIVATE
    ${PROJECT_SOURCE_DIR}/engine/native/api/include
)

add_executable(forge_native_abi_tests
    main.cpp
)
target_link_libraries(forge_native_abi_tests PRIVATE Forge.Native)
target_include_directories(forge_native_abi_tests PRIVATE
    ${PROJECT_SOURCE_DIR}/engine/native/api/include
)
target_compile_features(forge_native_abi_tests PRIVATE cxx_std_20)

add_test(NAME abi.native.lifecycle COMMAND forge_native_abi_tests)

set_target_properties(forge_native_abi_tests PROPERTIES
    RUNTIME_OUTPUT_DIRECTORY "${CMAKE_BINARY_DIR}/bin/$<CONFIG>"
)
