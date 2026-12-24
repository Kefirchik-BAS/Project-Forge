add_library(forge_physics2d STATIC src/world.cpp)
target_include_directories(forge_physics2d PUBLIC include)
target_compile_features(forge_physics2d PUBLIC cxx_std_20)
target_link_libraries(forge_physics2d PRIVATE box2d::box2d)
