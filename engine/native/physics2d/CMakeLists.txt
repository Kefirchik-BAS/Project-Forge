add_library(forge_physics2d STATIC src/world.cpp)
target_include_directories(forge_physics2d PUBLIC include)
target_compile_features(forge_physics2d PUBLIC cxx_std_20)
target_link_libraries(forge_physics2d PRIVATE box2d::box2d)

# Both ABI targets expose the same capability when enabled; the default build
# retains stable exports that return FORGE_UNSUPPORTED.
set_target_properties(forge_physics2d PROPERTIES POSITION_INDEPENDENT_CODE ON)
foreach(abi IN ITEMS forge_abi forge_abi_shared)
    target_link_libraries(${abi} PRIVATE forge_physics2d)
    target_compile_definitions(${abi} PRIVATE FORGE_PHYSICS_HAS_BOX2D)
endforeach()
