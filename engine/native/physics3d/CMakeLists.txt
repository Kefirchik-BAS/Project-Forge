add_library(forge_physics3d STATIC src/world.cpp)
target_include_directories(forge_physics3d PUBLIC include)
target_compile_features(forge_physics3d PUBLIC cxx_std_20)
target_link_libraries(forge_physics3d PRIVATE Jolt::Jolt)
set_target_properties(forge_physics3d PROPERTIES POSITION_INDEPENDENT_CODE ON)

# Identical stable ABI exports are present in both dependency configurations.
foreach(abi IN ITEMS forge_abi forge_abi_shared)
    target_link_libraries(${abi} PRIVATE forge_physics3d)
    target_compile_definitions(${abi} PRIVATE FORGE_PHYSICS_HAS_JOLT)
endforeach()
