add_executable(forge_ecs_tests
    ecs_tests.cpp
)

target_link_libraries(forge_ecs_tests PRIVATE forge_ecs)
target_compile_features(forge_ecs_tests PRIVATE cxx_std_20)

add_test(NAME ecs.identity_registry COMMAND forge_ecs_tests)

add_executable(forge_ecs_system_tests system_scheduler_tests.cpp)
target_link_libraries(forge_ecs_system_tests PRIVATE forge_ecs)
target_compile_features(forge_ecs_system_tests PRIVATE cxx_std_20)

add_test(NAME ecs.system_scheduler COMMAND forge_ecs_system_tests)

add_executable(forge_ecs_frame_tests frame_runner_tests.cpp)
target_link_libraries(forge_ecs_frame_tests PRIVATE forge_ecs)
target_compile_features(forge_ecs_frame_tests PRIVATE cxx_std_20)

add_test(NAME ecs.frame_runner COMMAND forge_ecs_frame_tests)
