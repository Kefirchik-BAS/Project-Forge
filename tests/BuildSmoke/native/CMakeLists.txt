add_executable(forge_native_build_smoke
    main.cpp
)

add_test(
    NAME build.native.smoke
    COMMAND forge_native_build_smoke --self-test
)
