#include <forge/abi/forge_abi.h>

#include <array>
#include <cmath>
#include <limits>
#include <cstdint>
#include <cstring>
#include <filesystem>
#include <string>
#include <iostream>
#include <thread>
#include <vector>

/// @brief Exercises mixed 2D/3D Worlds, explicit creation, atomic validation and handle lifetime.
bool verify_transform3d(ForgeEngineHandle engine)
{
    ForgeWorldConfig config{sizeof(ForgeWorldConfig), FORGE_WORLD_KIND_2D, 1.0/60.0, 4, 1, 0};
    ForgeWorldHandle world{}, other{};
    if (Forge_CreateWorld(engine,&config,&world)!=FORGE_OK) return false;
    config.world_kind=FORGE_WORLD_KIND_3D;
    if (Forge_CreateWorld(engine,&config,&other)!=FORGE_OK) return false;
    ForgeEntityHandle two{}, three{}, distant{}, duplicate=77;
    ForgeTransform3D initial{sizeof(ForgeTransform3D),0,1.25,-2,3,10,20,-30,.5,2,4};
    ForgeTransform3D out{sizeof(ForgeTransform3D),0,99,0,0,0,0,0,1,1,1};
    ForgeTransform2D old{sizeof(ForgeTransform2D),0,0,0,1,1};
    if (Forge_CreateEntity(engine,world,nullptr,&two)!=FORGE_OK ||
        Forge_CreateEntity3D(engine,world,nullptr,&initial,&three)!=FORGE_OK ||
        Forge_CreateEntity3D(engine,other,nullptr,nullptr,&distant)!=FORGE_OK ||
        !two||!three||!distant||three==two||three==distant ||
        Forge_GetEntityTransform3D(engine,world,three,&out)!=FORGE_OK ||
        out.position_x!=1.25||out.position_y!=-2||out.position_z!=3||out.rotation_z_degrees!=-30||out.scale_y!=2 ||
        Forge_GetEntityTransform3D(engine,other,distant,&out)!=FORGE_OK ||
        out.position_x!=0||out.rotation_x_degrees!=0||out.scale_x!=1||out.scale_y!=1||out.scale_z!=1 ||
        Forge_GetEntityTransform2D(engine,world,three,&old)!=FORGE_NOT_FOUND ||
        Forge_SetEntityTransform2D(engine,world,three,&old)!=FORGE_NOT_FOUND ||
        Forge_SetEntitySprite2D(engine,world,three,"Assets/Sprites/test.png",23)!=FORGE_NOT_FOUND ||
        Forge_SetEntityTransform3D(engine,world,two,&initial)!=FORGE_NOT_FOUND ||
        Forge_GetEntityTransform3D(engine,world,two,&out)!=FORGE_NOT_FOUND ||
        Forge_GetEntityTransform2D(engine,world,two,&old)!=FORGE_OK) return false;
    ForgeUuid uuid{}, found{};
    if (Forge_GetEntityUuid(engine,world,three,&uuid)!=FORGE_OK ||
        Forge_CreateEntity3D(engine,world,&uuid,&initial,&duplicate)!=FORGE_CONFLICT || duplicate!=0 ||
        Forge_GetEntityUuid(engine,world,three,&found)!=FORGE_OK ||
        std::memcmp(uuid.bytes,found.bytes,sizeof(uuid.bytes))!=0) return false;
    auto bad=initial; bad.scale_x=0;
    if (Forge_CreateEntity3D(engine,world,nullptr,&bad,&duplicate)!=FORGE_INVALID_ARGUMENT || duplicate!=0 ||
        Forge_SetEntityTransform3D(engine,world,three,&bad)!=FORGE_INVALID_ARGUMENT) return false;
    bad=initial; bad.position_z=std::numeric_limits<double>::quiet_NaN();
    if (Forge_SetEntityTransform3D(engine,world,three,&bad)!=FORGE_INVALID_ARGUMENT) return false;
    bad=initial; bad.rotation_x_degrees=361;
    if (Forge_SetEntityTransform3D(engine,world,three,&bad)!=FORGE_INVALID_ARGUMENT) return false;
    bad=initial; bad.reserved=1;
    if (Forge_SetEntityTransform3D(engine,world,three,&bad)!=FORGE_INVALID_ARGUMENT) return false;
    bad=initial; bad.struct_size=8;
    if (Forge_SetEntityTransform3D(engine,world,three,&bad)!=FORGE_BUFFER_TOO_SMALL) return false;
    out.struct_size=8;out.position_x=123;
    if (Forge_GetEntityTransform3D(engine,world,three,&out)!=FORGE_BUFFER_TOO_SMALL || out.position_x!=123) return false;
    out.struct_size=sizeof(out);
    if (Forge_GetEntityTransform3D(engine,other,three,&out)!=FORGE_INVALID_HANDLE || out.position_x!=123 ||
        Forge_GetEntityTransform3D(engine,world,three,&out)!=FORGE_OK || out.position_x!=initial.position_x ||
        out.scale_x!=initial.scale_x || out.rotation_x_degrees!=initial.rotation_x_degrees) return false;
    initial.position_x=-100;initial.rotation_y_degrees=360;initial.scale_z=20;
    if (Forge_SetWorldPaused(engine,world,1)!=FORGE_OK ||
        Forge_SetEntityTransform3D(engine,world,three,&initial)!=FORGE_OK ||
        Forge_StepWorld(engine,world)!=FORGE_OK ||
        Forge_GetEntityTransform3D(engine,world,three,&out)!=FORGE_OK ||
        out.position_x!=-100||out.rotation_y_degrees!=360||out.scale_z!=20 ||
        Forge_CreateEntity3D(engine,world,nullptr,nullptr,&duplicate)!=FORGE_INVALID_STATE || duplicate!=0 ||
        Forge_SetWorldPaused(engine,world,0)!=FORGE_OK ||
        Forge_DestroyEntity(engine,world,three)!=FORGE_OK ||
        Forge_GetEntityTransform3D(engine,world,three,&out)!=FORGE_INVALID_HANDLE || out.position_x!=-100 ||
        Forge_CreateEntity3D(engine,world,&uuid,nullptr,&duplicate)!=FORGE_OK || duplicate==three ||
        Forge_GetEntityTransform3D(engine,world,duplicate,&out)!=FORGE_OK || out.scale_z!=1 ||
        Forge_DestroyWorld(engine,world)!=FORGE_OK ||
        Forge_SetEntityTransform3D(engine,world,duplicate,&initial)!=FORGE_INVALID_HANDLE ||
        Forge_DestroyWorld(engine,other)!=FORGE_OK) return false;
    return true;
}

/// @brief Exercises the complete digital action ABI against separate live Worlds.
bool verify_input(ForgeEngineHandle engine)
{
    ForgeWorldConfig config{sizeof(ForgeWorldConfig), FORGE_WORLD_KIND_2D, 1.0 / 60.0, 4, 1.0, 0};
    ForgeWorldHandle world{}, other{};
    if (Forge_CreateWorld(engine, &config, &world) != FORGE_OK ||
        Forge_CreateWorld(engine, &config, &other) != FORGE_OK) return false;
    const ForgeDigitalBinding bindings[]{{7, FORGE_INPUT_KEYBOARD, 4}, {7, FORGE_INPUT_MOUSE, 1}};
    uint32_t flags{};
    ForgeUpdateResult frame{sizeof(ForgeUpdateResult), 0, 0, {}, 0};
    const auto query = [&](uint32_t expected) {
        return Forge_GetDigitalAction(engine, world, 7, &flags) == FORGE_OK && flags == expected;
    };
    const auto update = [&]() {
        return Forge_UpdateWorld(engine, world, 1.0 / 60.0, &frame) == FORGE_OK;
    };
    if (Forge_ConfigureDigitalInput(engine, world, bindings, 2) != FORGE_OK ||
        Forge_ConfigureDigitalInput(engine, other, bindings, 2) != FORGE_OK ||
        Forge_ConfigureDigitalInput(engine, world, nullptr, 1) != FORGE_INVALID_ARGUMENT ||
        Forge_QueueInputButton(engine, world, FORGE_INPUT_MOUSE, 9, 1) != FORGE_INVALID_ARGUMENT ||
        Forge_QueueInputFocus(engine, world, 2) != FORGE_INVALID_ARGUMENT ||
        Forge_QueueInputFocus(engine, world, 1) != FORGE_OK ||
        Forge_ConfigureDigitalInput(engine, world, bindings, 2) != FORGE_INVALID_STATE ||
        Forge_QueueInputButton(engine, world, FORGE_INPUT_KEYBOARD, 4, 1) != FORGE_OK ||
        !query(0) || !update() || !query(FORGE_INPUT_HELD | FORGE_INPUT_PRESSED) ||
        Forge_GetDigitalAction(engine, other, 7, &flags) != FORGE_OK || flags != 0 ||
        !update() || !query(FORGE_INPUT_HELD)) return false;
    if (Forge_QueueInputFocus(engine, world, 0) != FORGE_OK ||
        Forge_StepWorld(engine, world) != FORGE_OK || !query(FORGE_INPUT_RELEASED) ||
        Forge_QueueInputButton(engine, world, FORGE_INPUT_KEYBOARD, 4, 1) != FORGE_OK ||
        Forge_StepWorld(engine, world) != FORGE_OK || !query(0) ||
        Forge_GetDigitalAction(engine, world, 99, &flags) != FORGE_NOT_FOUND ||
        Forge_SetWorldPaused(engine, world, 0) != FORGE_OK ||
        Forge_QueueInputFocus(engine, world, 1) != FORGE_OK ||
        Forge_QueueInputButton(engine, world, FORGE_INPUT_MOUSE, 1, 1) != FORGE_OK ||
        !update() || !query(FORGE_INPUT_HELD | FORGE_INPUT_PRESSED)) return false;
    for (uint32_t i = 0; i < 256; ++i) {
        if (Forge_QueueInputButton(engine, world, FORGE_INPUT_MOUSE, 1, 1) != FORGE_OK) return false;
    }
    if (Forge_QueueInputFocus(engine, world, 0) != FORGE_RESOURCE_EXHAUSTED ||
        !update() || !query(FORGE_INPUT_RELEASED) ||
        Forge_QueueInputButton(engine, world, FORGE_INPUT_MOUSE, 1, 1) != FORGE_OK ||
        !update() || !query(0) ||
        Forge_DestroyWorld(engine, world) != FORGE_OK ||
        Forge_GetDigitalAction(engine, world, 7, &flags) != FORGE_INVALID_HANDLE ||
        Forge_DestroyWorld(engine, other) != FORGE_OK) return false;
    return true;
}

/// @brief Exercises optional physics exports and ECS pose synchronization.
bool verify_physics(ForgeEngineHandle engine)
{
    ForgeWorldConfig config{sizeof(ForgeWorldConfig), FORGE_WORLD_KIND_2D, 1.0 / 60.0, 4, 1.0, 0};
    ForgeWorldHandle world{};
    if (Forge_CreateWorld(engine, &config, &world) != FORGE_OK) return false;
    ForgePhysics2DConfig settings{sizeof(ForgePhysics2DConfig), 0, -9.81f, 10};
#ifndef FORGE_EXPECT_BOX2D
    // Default builds retain ABI exports, without silently pretending physics is active.
    uint32_t count = 77;
    ForgeEntityHandle marker = 123;
    return Forge_GetPhysicsContacts2D(engine, world, 0, &marker, 1, &count) == FORGE_UNSUPPORTED &&
        count == 77 && marker == 123 &&
        Forge_GetPhysicsSensorOverlaps2D(engine, world, 0, &marker, 1, &count) == FORGE_UNSUPPORTED &&
        count == 77 && marker == 123 && Forge_EnablePhysics2D(engine, world, &settings) == FORGE_UNSUPPORTED &&
        Forge_DestroyWorld(engine, world) == FORGE_OK;
#else
    ForgeWorldHandle other{};
    if (Forge_CreateWorld(engine, &config, &other) != FORGE_OK ||
        Forge_EnablePhysics2D(engine, world, &settings) != FORGE_OK ||
        Forge_EnablePhysics2D(engine, other, &settings) != FORGE_OK ||
        Forge_EnablePhysics2D(engine, world, &settings) != FORGE_INVALID_STATE) return false;
    ForgeEntityHandle floor{}, box{};
    if (Forge_CreateEntity(engine, world, nullptr, &floor) != FORGE_OK ||
        Forge_CreateEntity(engine, world, nullptr, &box) != FORGE_OK) return false;
    ForgeTransform2D floor_pose{sizeof(ForgeTransform2D), 0, -5, 0, 1, 1};
    ForgeTransform2D box_pose{sizeof(ForgeTransform2D), 0, 50, 0, 2, 2};
    ForgePhysics2DBodyDesc ground{sizeof(ForgePhysics2DBodyDesc), FORGE_PHYSICS_STATIC, 0, 0, 0, 0, 1, 0, 0};
    ForgePhysics2DBodyDesc moving{sizeof(ForgePhysics2DBodyDesc), FORGE_PHYSICS_DYNAMIC,
        FORGE_PHYSICS_FIXED_ROTATION, 0, 0, 0, 1, 0, 0};
    ForgePhysics2DBox slab{0,0,20,0.5f,0,1,0.3f,0,0,255,0};
    ForgePhysics2DBox shape{0,0,0.5f,0.5f,0,2,0.3f,0,0,255,0};
    if (Forge_SetEntityTransform2D(engine, world, floor, &floor_pose) != FORGE_OK ||
        Forge_SetEntityTransform2D(engine, world, box, &box_pose) != FORGE_OK ||
        Forge_AttachPhysicsBody2D(engine, world, floor, &ground, &slab, 1) != FORGE_OK ||
        Forge_AttachPhysicsBody2D(engine, other, box, &moving, &shape, 1) != FORGE_INVALID_HANDLE ||
        Forge_AttachPhysicsBody2D(engine, world, box, &moving, &shape, 1) != FORGE_OK ||
        Forge_AttachPhysicsBody2D(engine, world, box, &moving, &shape, 1) != FORGE_CONFLICT ||
        Forge_SetEntityTransform2D(engine, world, box, &box_pose) != FORGE_INVALID_STATE)
        return false;
    ForgePhysics2DBodyState state{sizeof(ForgePhysics2DBodyState),0,0,0,0};
    if (Forge_GetPhysicsBodyState2D(engine, world, box, &state) != FORGE_OK ||
        std::abs(state.mass - 2) > 0.05f) return false;
    ForgeUpdateResult frame{sizeof(ForgeUpdateResult),0,0,{},0};
    for (int i = 0; i < 180; ++i) {
        if (Forge_UpdateWorld(engine, world, 1.0/60.0, &frame) != FORGE_OK ||
            frame.steps_executed != 1) return false;
    }
    if (Forge_GetEntityTransform2D(engine, world, box, &box_pose) != FORGE_OK ||
        std::abs(box_pose.position_y - 5) > 0.8 || box_pose.scale_x != 2 || box_pose.scale_y != 2)
        return false;
    uint32_t count = 77;
    ForgeEntityHandle contacts[2]{123, 456};
    if (Forge_GetPhysicsContacts2D(engine, world, box, nullptr, 0, &count) != FORGE_BUFFER_TOO_SMALL ||
        count != 1 ||
        Forge_GetPhysicsContacts2D(engine, world, box, contacts, 0, &count) != FORGE_BUFFER_TOO_SMALL ||
        count != 1 || contacts[0] != 123 ||
        Forge_GetPhysicsContacts2D(engine, world, box, contacts, 2, &count) != FORGE_OK ||
        count != 1 || contacts[0] != floor || contacts[1] != 456 ||
        Forge_GetPhysicsContacts2D(engine, world, floor, contacts, 2, &count) != FORGE_OK ||
        count != 1 || contacts[0] != box ||
        Forge_GetPhysicsContacts2D(engine, other, box, contacts, 2, &count) != FORGE_INVALID_HANDLE ||
        count != 1 || contacts[0] != box ||
        Forge_GetPhysicsContacts2D(engine, world, box, nullptr, 1, &count) != FORGE_INVALID_ARGUMENT ||
        Forge_GetPhysicsContacts2D(engine, world, box, contacts, 4097, &count) != FORGE_INVALID_ARGUMENT ||
        Forge_GetPhysicsContacts2D(engine, world, box, contacts, 2, nullptr) != FORGE_INVALID_ARGUMENT)
        return false;
    const auto rest = box_pose.position_y;
    if (Forge_SetWorldPaused(engine, world, 1) != FORGE_OK ||
        Forge_ApplyPhysicsImpulse2D(engine, world, box, 0, 10) != FORGE_OK ||
        Forge_GetEntityTransform2D(engine, world, box, &box_pose) != FORGE_OK ||
        box_pose.position_y != rest ||
        Forge_StepWorld(engine, world) != FORGE_OK ||
        Forge_GetEntityTransform2D(engine, world, box, &box_pose) != FORGE_OK ||
        box_pose.position_y <= rest ||
        Forge_SetPhysicsVelocity2D(engine, world, box, 2, 0) != FORGE_OK ||
        Forge_SetPhysicsVelocity2D(engine, world, box, std::numeric_limits<float>::infinity(), 0) != FORGE_INVALID_ARGUMENT ||
        Forge_SetPhysicsVelocity2D(engine, world, floor, 2, 0) != FORGE_INVALID_ARGUMENT ||
        Forge_RemovePhysicsBody2D(engine, world, box) != FORGE_OK ||
        Forge_GetPhysicsBodyState2D(engine, world, box, &state) != FORGE_NOT_FOUND ||
        Forge_GetPhysicsContacts2D(engine, world, box, contacts, 2, &count) != FORGE_NOT_FOUND ||
        Forge_GetPhysicsContacts2D(engine, world, floor, nullptr, 0, &count) != FORGE_OK || count != 0 ||
        Forge_SetEntityTransform2D(engine, world, box, &box_pose) != FORGE_OK ||
        Forge_AttachPhysicsBody2D(engine, world, box, &moving, &shape, 1) != FORGE_OK ||
        Forge_SetWorldPaused(engine, world, 0) != FORGE_OK ||
        Forge_DestroyEntity(engine, world, box) != FORGE_OK ||
        Forge_GetPhysicsBodyState2D(engine, world, box, &state) != FORGE_INVALID_HANDLE ||
        Forge_StepWorld(engine, world) != FORGE_OK ||
        Forge_DestroyWorld(engine, world) != FORGE_OK ||
        Forge_DestroyWorld(engine, other) != FORGE_OK) return false;
    return true;
#endif
}

/// @brief ABI 1.11: angular commands preserve linear motion and obey world/rotation ownership.
bool verify_angular_commands(ForgeEngineHandle engine)
{
#ifndef FORGE_EXPECT_BOX2D
    return Forge_SetPhysicsAngularVelocity2D(engine, 0, 0, 1) == FORGE_UNSUPPORTED &&
        Forge_ApplyPhysicsAngularImpulse2D(engine, 0, 0, 1) == FORGE_UNSUPPORTED;
#else
    ForgeWorldConfig config{sizeof(ForgeWorldConfig), FORGE_WORLD_KIND_2D, 1.0 / 60.0, 4, 1.0, 0};
    ForgeWorldHandle world{}, other{};
    ForgePhysics2DConfig settings{sizeof(ForgePhysics2DConfig), 0, 0, 10};
    if (Forge_CreateWorld(engine, &config, &world) != FORGE_OK ||
        Forge_CreateWorld(engine, &config, &other) != FORGE_OK ||
        Forge_EnablePhysics2D(engine, world, &settings) != FORGE_OK ||
        Forge_EnablePhysics2D(engine, other, &settings) != FORGE_OK) return false;
    ForgeEntityHandle body{}, locked{};
    ForgePhysics2DBodyDesc moving{sizeof(ForgePhysics2DBodyDesc), FORGE_PHYSICS_DYNAMIC, 0, 0, 0, 0, 0, 0, 0};
    ForgePhysics2DBox shape{0,0,.5f,.5f,0,1,.3f,0,0,255,0};
    ForgeTransform2D pose{sizeof(ForgeTransform2D), 0, 0, 0, 1, 1};
    if (Forge_CreateEntity(engine, world, nullptr, &body) != FORGE_OK ||
        Forge_CreateEntity(engine, world, nullptr, &locked) != FORGE_OK ||
        Forge_SetEntityTransform2D(engine, world, body, &pose) != FORGE_OK ||
        Forge_AttachPhysicsBody2D(engine, world, body, &moving, &shape, 1) != FORGE_OK) return false;
    moving.flags = FORGE_PHYSICS_FIXED_ROTATION;
    pose.position_x = 50;
    if (Forge_SetEntityTransform2D(engine, world, locked, &pose) != FORGE_OK ||
        Forge_AttachPhysicsBody2D(engine, world, locked, &moving, &shape, 1) != FORGE_OK ||
        Forge_SetWorldPaused(engine, world, 1) != FORGE_OK) return false;
    ForgePhysics2DBodyState state{sizeof(ForgePhysics2DBodyState),0,0,0,0};
    if (Forge_SetPhysicsAngularVelocity2D(engine, world, locked, 2) != FORGE_INVALID_ARGUMENT ||
        Forge_ApplyPhysicsAngularImpulse2D(engine, world, locked, .5f) != FORGE_INVALID_ARGUMENT ||
        Forge_SetPhysicsAngularVelocity2D(engine, other, body, 1) != FORGE_INVALID_HANDLE ||
        Forge_SetPhysicsAngularVelocity2D(engine, world, body, 1) != FORGE_OK ||
        Forge_ApplyPhysicsAngularImpulse2D(engine, world, body, .5f) != FORGE_OK ||
        Forge_ApplyPhysicsAngularImpulse2D(engine, world, body, 10000) != FORGE_INVALID_ARGUMENT ||
        Forge_SetPhysicsAngularVelocity2D(engine, world, body, std::numeric_limits<float>::infinity()) != FORGE_INVALID_ARGUMENT ||
        Forge_GetPhysicsBodyState2D(engine, world, body, &state) != FORGE_OK ||
        std::abs(state.angular_velocity - 4) > .05f || std::abs(state.velocity_x) > .001f ||
        std::abs(state.velocity_y) > .001f ||
        Forge_GetEntityTransform2D(engine, world, body, &pose) != FORGE_OK || pose.rotation_degrees != 0 ||
        Forge_StepWorld(engine, world) != FORGE_OK ||
        Forge_GetEntityTransform2D(engine, world, body, &pose) != FORGE_OK ||
        pose.rotation_degrees < 3 || pose.rotation_degrees > 5 || std::abs(pose.position_x) > .001 ||
        Forge_SetPhysicsAngularVelocity2D(engine, world, body, 0) != FORGE_OK ||
        Forge_GetPhysicsBodyState2D(engine, world, body, &state) != FORGE_OK ||
        std::abs(state.angular_velocity) > .001f ||
        Forge_SetWorldPaused(engine, world, 0) != FORGE_OK ||
        Forge_DestroyEntity(engine, world, body) != FORGE_OK ||
        Forge_ApplyPhysicsAngularImpulse2D(engine, world, body, 1) != FORGE_INVALID_HANDLE ||
        Forge_DestroyWorld(engine, world) != FORGE_OK ||
        Forge_DestroyWorld(engine, other) != FORGE_OK) return false;
    return true;
#endif
}

/// @brief Exercises bounded sensor-overlap ABI with a dynamic visitor and real solver steps.
bool verify_sensor_overlaps(ForgeEngineHandle engine)
{
#ifndef FORGE_EXPECT_BOX2D
    (void)engine;
    return true;
#else
    ForgeWorldConfig config{sizeof(ForgeWorldConfig), FORGE_WORLD_KIND_2D, 1.0 / 60.0, 4, 1.0, 0};
    ForgeWorldHandle world{}, other{};
    ForgePhysics2DConfig settings{sizeof(ForgePhysics2DConfig), 0, 0, 10};
    if (Forge_CreateWorld(engine, &config, &world) != FORGE_OK ||
        Forge_CreateWorld(engine, &config, &other) != FORGE_OK ||
        Forge_EnablePhysics2D(engine, world, &settings) != FORGE_OK ||
        Forge_EnablePhysics2D(engine, other, &settings) != FORGE_OK) return false;
    ForgeEntityHandle sensor{}, visitor{};
    ForgeTransform2D zone{sizeof(ForgeTransform2D), 0, 0, 0, 1, 1};
    ForgeTransform2D pose{sizeof(ForgeTransform2D), -30, 0, 0, 1, 1};
    ForgePhysics2DBodyDesc fixed{sizeof(ForgePhysics2DBodyDesc), FORGE_PHYSICS_STATIC, 0, 0, 0, 0, 0, 0, 0};
    ForgePhysics2DBodyDesc moving{sizeof(ForgePhysics2DBodyDesc), FORGE_PHYSICS_DYNAMIC,
        FORGE_PHYSICS_FIXED_ROTATION, 2, 0, 0, 0, 0, 0};
    ForgePhysics2DBox trigger{0,0,1.5f,1.5f,0,1,0.3f,0,0,255,FORGE_PHYSICS_SENSOR};
    ForgePhysics2DBox shape{0,0,0.2f,0.2f,0,1,0.3f,0,0,255,0};
    if (Forge_CreateEntity(engine, world, nullptr, &sensor) != FORGE_OK ||
        Forge_CreateEntity(engine, world, nullptr, &visitor) != FORGE_OK ||
        Forge_SetEntityTransform2D(engine, world, sensor, &zone) != FORGE_OK ||
        Forge_SetEntityTransform2D(engine, world, visitor, &pose) != FORGE_OK ||
        Forge_AttachPhysicsBody2D(engine, world, sensor, &fixed, &trigger, 1) != FORGE_OK ||
        Forge_AttachPhysicsBody2D(engine, world, visitor, &moving, &shape, 1) != FORGE_OK) return false;
    uint32_t count = 77;
    ForgeEntityHandle output[2]{123,456};
    if (Forge_GetPhysicsSensorOverlaps2D(engine, world, sensor, nullptr, 0, &count) != FORGE_OK || count != 0 ||
        Forge_GetPhysicsSensorOverlaps2D(engine, world, visitor, output, 2, &count) != FORGE_INVALID_ARGUMENT ||
        count != 0 || output[0] != 123 ||
        Forge_SetWorldPaused(engine, world, 1) != FORGE_OK) return false;
    for (int i = 0; i < 90; ++i) if (Forge_StepWorld(engine, world) != FORGE_OK) return false;
    if (Forge_GetPhysicsSensorOverlaps2D(engine, world, sensor, nullptr, 0, &count) != FORGE_BUFFER_TOO_SMALL || count != 1 ||
        Forge_GetPhysicsSensorOverlaps2D(engine, world, sensor, output, 0, &count) != FORGE_BUFFER_TOO_SMALL || output[0] != 123 ||
        Forge_GetPhysicsSensorOverlaps2D(engine, world, sensor, output, 2, &count) != FORGE_OK ||
        count != 1 || output[0] != visitor || output[1] != 456 ||
        Forge_GetPhysicsSensorOverlaps2D(engine, other, sensor, output, 2, &count) != FORGE_INVALID_HANDLE ||
        Forge_GetPhysicsSensorOverlaps2D(engine, world, sensor, output, 4097, &count) != FORGE_INVALID_ARGUMENT ||
        Forge_GetPhysicsSensorOverlaps2D(engine, world, sensor, nullptr, 1, &count) != FORGE_INVALID_ARGUMENT ||
        Forge_GetPhysicsSensorOverlaps2D(engine, world, sensor, output, 2, nullptr) != FORGE_INVALID_ARGUMENT ||
        count != 1 || output[0] != visitor ||
        Forge_SetWorldPaused(engine, world, 0) != FORGE_OK ||
        Forge_DestroyEntity(engine, world, visitor) != FORGE_OK ||
        Forge_GetPhysicsSensorOverlaps2D(engine, world, sensor, nullptr, 0, &count) != FORGE_OK || count != 0 ||
        Forge_DestroyEntity(engine, world, sensor) != FORGE_OK ||
        Forge_GetPhysicsSensorOverlaps2D(engine, world, sensor, output, 2, &count) != FORGE_INVALID_HANDLE ||
        Forge_DestroyWorld(engine, world) != FORGE_OK || Forge_DestroyWorld(engine, other) != FORGE_OK) return false;
    return true;
#endif
}

/// @brief Raycast ABI: world units, filters, ownership, paused reads, movement, no partial output.
bool verify_raycasts(ForgeEngineHandle engine)
{
    ForgeWorldConfig config{sizeof(ForgeWorldConfig), FORGE_WORLD_KIND_2D, 1.0 / 60.0, 4, 1.0, 0};
    ForgeWorldHandle world{};
    if (Forge_CreateWorld(engine, &config, &world) != FORGE_OK) return false;
    ForgePhysics2DRay ray{sizeof(ForgePhysics2DRay), 0, 255, 0, 0, 0,0,100,0};
    struct Extended { ForgePhysics2DRayHit hit; uint64_t tail; };
    Extended output{{sizeof(Extended), 99, 123, 44, 55, 6, 7, 8, 9}, 0xabcdef1234567890ULL};
#ifndef FORGE_EXPECT_BOX2D
    return Forge_RaycastPhysics2D(engine, world, &ray, &output.hit) == FORGE_UNSUPPORTED &&
        output.hit.hit == 99 && output.hit.entity == 123 && output.tail == 0xabcdef1234567890ULL &&
        Forge_DestroyWorld(engine, world) == FORGE_OK;
#else
    ForgeWorldHandle other{};
    if (Forge_RaycastPhysics2D(engine, world, &ray, &output.hit) != FORGE_INVALID_STATE ||
        output.hit.hit != 99 || output.hit.entity != 123 ||
        Forge_CreateWorld(engine, &config, &other) != FORGE_OK) return false;
    ForgePhysics2DConfig settings{sizeof(ForgePhysics2DConfig), 0, 0, 10};
    if (Forge_EnablePhysics2D(engine, world, &settings) != FORGE_OK ||
        Forge_EnablePhysics2D(engine, other, &settings) != FORGE_OK) return false;
    ForgeEntityHandle target{}, sensor{}, empty{}, foreign{};
    ForgePhysics2DBodyDesc fixed{sizeof(ForgePhysics2DBodyDesc), FORGE_PHYSICS_STATIC, 0, 0,0,0,0,0,0};
    ForgePhysics2DBodyDesc moving{sizeof(ForgePhysics2DBodyDesc), FORGE_PHYSICS_DYNAMIC, FORGE_PHYSICS_FIXED_ROTATION, -1,0,0,0,0,0};
    ForgePhysics2DBox shape{0,0,.5f,1,0,1,.3f,0,1,1,0};
    ForgePhysics2DBox zone{0,0,.5f,1,0,1,.3f,0,0,255,FORGE_PHYSICS_SENSOR};
    ForgeTransform2D target_pose{sizeof(ForgeTransform2D), 40,0,0,1,1};
    ForgeTransform2D sensor_pose{sizeof(ForgeTransform2D), 20,0,0,1,1};
    if (Forge_CreateEntity(engine, world, nullptr, &target) != FORGE_OK ||
        Forge_CreateEntity(engine, world, nullptr, &sensor) != FORGE_OK ||
        Forge_CreateEntity(engine, world, nullptr, &empty) != FORGE_OK ||
        Forge_CreateEntity(engine, other, nullptr, &foreign) != FORGE_OK ||
        Forge_SetEntityTransform2D(engine, world, target, &target_pose) != FORGE_OK ||
        Forge_SetEntityTransform2D(engine, world, sensor, &sensor_pose) != FORGE_OK ||
        Forge_AttachPhysicsBody2D(engine, world, target, &moving, &shape, 1) != FORGE_OK ||
        Forge_AttachPhysicsBody2D(engine, world, sensor, &fixed, &zone, 1) != FORGE_OK) return false;
    auto read = [&]() { output.hit.struct_size = sizeof(Extended); return Forge_RaycastPhysics2D(engine, world, &ray, &output.hit); };
    if (read() != FORGE_OK || output.hit.hit != 1 || output.hit.entity != target ||
        std::abs(output.hit.position_x - 35) > .05 || std::abs(output.hit.fraction - .35f) > .001f ||
        output.hit.normal_x > -.99f || output.hit.reserved != 0 ||
        output.tail != 0xabcdef1234567890ULL || output.hit.struct_size != sizeof(ForgePhysics2DRayHit)) return false;
    ray.flags = FORGE_PHYSICS_RAY_INCLUDE_SENSORS;
    if (read() != FORGE_OK || output.hit.entity != sensor || std::abs(output.hit.position_x - 15) > .05) return false;
    ray.ignore_entity = sensor;
    if (read() != FORGE_OK || output.hit.entity != target) return false;
    ray.ignore_entity = empty;
    if (read() != FORGE_OK || output.hit.entity != sensor) return false;
    ray.ignore_entity = foreign;
    if (read() != FORGE_INVALID_HANDLE || output.hit.entity != sensor) return false;
    ray.ignore_entity = 0; ray.flags = 0; ray.mask = 0;
    if (read() != FORGE_OK || output.hit.hit != 0 || output.hit.entity != 0 ||
        output.hit.position_x != 0 || output.hit.normal_x != 0 || output.hit.fraction != 0) return false;
    ray.mask = 255;
    if (Forge_SetWorldPaused(engine, world, 1) != FORGE_OK || read() != FORGE_OK || output.hit.entity != target) return false;
    for (int i = 0; i < 60; ++i) if (Forge_StepWorld(engine, world) != FORGE_OK) return false;
    if (read() != FORGE_OK || output.hit.entity != target || std::abs(output.hit.position_x - 25) > .05) return false;
    const auto marker = output.hit.position_x;
    ray.end_x = std::numeric_limits<double>::infinity();
    if (read() != FORGE_INVALID_ARGUMENT || output.hit.position_x != marker) return false;
    ray.end_x = 0;
    if (read() != FORGE_INVALID_ARGUMENT || output.hit.position_x != marker) return false;
    ray.end_x = 100; ray.layer = 8;
    if (read() != FORGE_INVALID_ARGUMENT || output.hit.position_x != marker) return false;
    ray.layer = 0; ray.flags = 2;
    if (read() != FORGE_INVALID_ARGUMENT || output.hit.position_x != marker) return false;
    ray.flags = 0; ray.struct_size = 1;
    if (read() != FORGE_BUFFER_TOO_SMALL || output.hit.position_x != marker) return false;
    ray.struct_size = sizeof(ray); output.hit.struct_size = 1;
    if (Forge_RaycastPhysics2D(engine, world, &ray, &output.hit) != FORGE_BUFFER_TOO_SMALL || output.hit.position_x != marker ||
        Forge_RaycastPhysics2D(engine, world, nullptr, &output.hit) != FORGE_INVALID_ARGUMENT ||
        Forge_RaycastPhysics2D(engine, world, &ray, nullptr) != FORGE_INVALID_ARGUMENT) return false;
    if (Forge_SetWorldPaused(engine, world, 0) != FORGE_OK || Forge_DestroyEntity(engine, world, target) != FORGE_OK ||
        read() != FORGE_OK || output.hit.hit != 0) return false;
    ray.ignore_entity = target;
    if (read() != FORGE_INVALID_HANDLE || output.hit.hit != 0 || output.tail != 0xabcdef1234567890ULL) return false;
    return Forge_DestroyWorld(engine, world) == FORGE_OK && Forge_DestroyWorld(engine, other) == FORGE_OK;
#endif
}

/// @brief Area query layout, world units, sorted handles, ownership and atomic output.
bool verify_area_queries(ForgeEngineHandle engine)
{
    ForgeWorldConfig config{sizeof(ForgeWorldConfig), FORGE_WORLD_KIND_2D, 1.0 / 60.0, 4, 1.0, 0};
    ForgeWorldHandle world{};
    if (Forge_CreateWorld(engine, &config, &world) != FORGE_OK) return false;
    ForgePhysics2DArea area{sizeof(ForgePhysics2DArea),0,255,0,0,40,0,20,5,0};
    ForgeEntityHandle buffer[]{123,456,789};
    uint32_t count = 99;
    auto read = [&](uint32_t capacity) { return Forge_OverlapPhysicsArea2D(engine,world,&area,buffer,capacity,&count); };
#ifndef FORGE_EXPECT_BOX2D
    return read(3) == FORGE_UNSUPPORTED && count == 99 && buffer[0] == 123 &&
        Forge_DestroyWorld(engine,world) == FORGE_OK;
#else
    ForgeWorldHandle other{};
    if (read(3) != FORGE_INVALID_STATE || count != 99 || buffer[0] != 123 ||
        Forge_CreateWorld(engine,&config,&other) != FORGE_OK) return false;
    ForgePhysics2DConfig settings{sizeof(ForgePhysics2DConfig),0,0,10};
    if (Forge_EnablePhysics2D(engine,world,&settings) != FORGE_OK) return false;
    ForgeEntityHandle target{}, sensor{}, empty{}, foreign{};
    ForgePhysics2DBodyDesc moving{sizeof(ForgePhysics2DBodyDesc),FORGE_PHYSICS_KINEMATIC,0,3,0,0,0,0,0};
    ForgePhysics2DBodyDesc fixed{sizeof(ForgePhysics2DBodyDesc),FORGE_PHYSICS_STATIC,0,0,0,0,0,0,0};
    ForgePhysics2DBox shape{0,0,.25f,.25f,0,1,.3f,0,1,1,0};
    ForgePhysics2DBox zone{0,0,.25f,.25f,0,1,.3f,0,0,255,FORGE_PHYSICS_SENSOR};
    ForgeTransform2D pose{sizeof(ForgeTransform2D),40,0,0,1,1};
    if (Forge_CreateEntity(engine,world,nullptr,&target) != FORGE_OK ||
        Forge_CreateEntity(engine,world,nullptr,&sensor) != FORGE_OK ||
        Forge_CreateEntity(engine,world,nullptr,&empty) != FORGE_OK ||
        Forge_CreateEntity(engine,other,nullptr,&foreign) != FORGE_OK ||
        Forge_SetEntityTransform2D(engine,world,target,&pose) != FORGE_OK ||
        Forge_SetEntityTransform2D(engine,world,sensor,&pose) != FORGE_OK ||
        Forge_AttachPhysicsBody2D(engine,world,target,&moving,&shape,1) != FORGE_OK ||
        Forge_AttachPhysicsBody2D(engine,world,sensor,&fixed,&zone,1) != FORGE_OK) return false;
    if (Forge_OverlapPhysicsArea2D(engine,world,&area,nullptr,0,&count) != FORGE_BUFFER_TOO_SMALL ||
        count != 1 || read(3) != FORGE_OK || count != 1 || buffer[0] != target || buffer[1] != 456) return false;
    area.flags = FORGE_PHYSICS_AREA_INCLUDE_SENSORS;
    if (read(1) != FORGE_BUFFER_TOO_SMALL || count != 2 || buffer[0] != target || buffer[1] != 456 ||
        read(3) != FORGE_OK || count != 2 || buffer[0] != target || buffer[1] != sensor || buffer[2] != 789) return false;
    area.ignore_entity = target;
    if (read(3) != FORGE_OK || count != 1 || buffer[0] != sensor) return false;
    area.ignore_entity = empty;
    if (read(3) != FORGE_OK || count != 2 || buffer[0] != target) return false;
    area.ignore_entity = foreign;
    if (read(3) != FORGE_INVALID_HANDLE || count != 2 || buffer[0] != target) return false;
    area.ignore_entity = 0; area.flags = 0; area.mask = 0;
    if (read(3) != FORGE_OK || count != 0 || buffer[0] != target) return false;
    area.mask = 255;
    if (Forge_SetWorldPaused(engine,world,1) != FORGE_OK || read(3) != FORGE_OK || count != 1) return false;
    for (int i=0;i<60;++i) if (Forge_StepWorld(engine,world) != FORGE_OK) return false;
    if (read(3) != FORGE_OK || count != 0 || buffer[0] != target) return false;
    area.center_x = 70;
    if (read(3) != FORGE_OK || count != 1 || buffer[0] != target) return false;
    area.angle = std::numeric_limits<double>::quiet_NaN();
    if (read(3) != FORGE_INVALID_ARGUMENT || count != 1 || buffer[0] != target) return false;
    area.angle = 0; area.half_extent_x = -1;
    if (read(3) != FORGE_INVALID_ARGUMENT || count != 1) return false;
    area.half_extent_x = 20; area.struct_size = 1;
    if (read(3) != FORGE_BUFFER_TOO_SMALL || count != 1) return false;
    area.struct_size = sizeof(area); area.layer = 8;
    if (read(3) != FORGE_INVALID_ARGUMENT || count != 1) return false;
    area.layer = 0; area.flags = 2;
    if (read(3) != FORGE_INVALID_ARGUMENT || count != 1) return false;
    area.flags = 0;
    if (read(4097) != FORGE_INVALID_ARGUMENT ||
        Forge_OverlapPhysicsArea2D(engine,world,&area,nullptr,1,&count) != FORGE_INVALID_ARGUMENT ||
        Forge_OverlapPhysicsArea2D(engine,world,nullptr,buffer,3,&count) != FORGE_INVALID_ARGUMENT ||
        Forge_OverlapPhysicsArea2D(engine,world,&area,buffer,3,nullptr) != FORGE_INVALID_ARGUMENT ||
        count != 1 || buffer[0] != target || buffer[2] != 789) return false;
    if (Forge_SetWorldPaused(engine,world,0) != FORGE_OK ||
        Forge_DestroyEntity(engine,world,target) != FORGE_OK || read(3) != FORGE_OK || count != 0) return false;
    area.ignore_entity = target;
    if (read(3) != FORGE_INVALID_HANDLE || count != 0) return false;
    return Forge_DestroyWorld(engine,world) == FORGE_OK && Forge_DestroyWorld(engine,other) == FORGE_OK;
#endif
}

/// @brief Verify joint ABI world-unit conversion, live solver, atomic outputs, ownership and OFF exports.
bool verify_distance_joints(ForgeEngineHandle engine)
{
    ForgeWorldConfig config{sizeof(ForgeWorldConfig),FORGE_WORLD_KIND_2D,1.0/60.0,4,1.0,0};
    ForgeWorldHandle world{};
    if (Forge_CreateWorld(engine,&config,&world) != FORGE_OK) return false;
    ForgePhysics2DDistanceJoint d{sizeof(ForgePhysics2DDistanceJoint),0,1,2,10,0,-10,0,10,4,.7f};
    ForgePhysicsJointHandle joint = 999;
    ForgePhysics2DDistanceJointState state{sizeof(ForgePhysics2DDistanceJointState),0,0,0,-1,-1};
    auto create = [&] { return Forge_CreatePhysicsDistanceJoint2D(engine,world,&d,&joint); };
    auto read = [&] { return Forge_GetPhysicsDistanceJoint2D(engine,world,joint,&state); };
#ifndef FORGE_EXPECT_BOX2D
    return create() == FORGE_UNSUPPORTED && joint == 999 && read() == FORGE_UNSUPPORTED &&
        state.current_length == -1 && Forge_DestroyPhysicsJoint2D(engine,world,joint) == FORGE_UNSUPPORTED &&
        Forge_DestroyWorld(engine,world) == FORGE_OK;
#else
    if (create() != FORGE_INVALID_STATE || joint != 999 || read() != FORGE_INVALID_STATE || state.current_length != -1) return false;
    ForgeWorldHandle other{};
    ForgePhysics2DConfig settings{sizeof(ForgePhysics2DConfig),0,0,10};
    if (Forge_CreateWorld(engine,&config,&other) != FORGE_OK ||
        Forge_EnablePhysics2D(engine,world,&settings) != FORGE_OK ||
        Forge_EnablePhysics2D(engine,other,&settings) != FORGE_OK) return false;
    ForgeEntityHandle anchor{}, mover{}, empty{}, foreign{};
    ForgePhysics2DBodyDesc fixed{sizeof(ForgePhysics2DBodyDesc),FORGE_PHYSICS_STATIC,0,0,0,0,0,0,0};
    ForgePhysics2DBodyDesc dynamic{sizeof(ForgePhysics2DBodyDesc),FORGE_PHYSICS_DYNAMIC,0,0,0,0,0,0,0};
    ForgePhysics2DBox shape{0,0,.1f,.1f,0,1,.3f,0,0,255,0};
    ForgeTransform2D initial{sizeof(ForgeTransform2D),40,0,0,1,1};
    ForgeTransform2D origin{sizeof(ForgeTransform2D),0,0,0,1,1};
    if (Forge_CreateEntity(engine,world,nullptr,&anchor) != FORGE_OK ||
        Forge_CreateEntity(engine,world,nullptr,&mover) != FORGE_OK ||
        Forge_CreateEntity(engine,world,nullptr,&empty) != FORGE_OK ||
        Forge_CreateEntity(engine,other,nullptr,&foreign) != FORGE_OK ||
        Forge_SetEntityTransform2D(engine,world,mover,&initial) != FORGE_OK ||
        Forge_SetEntityTransform2D(engine,world,anchor,&origin) != FORGE_OK ||
        Forge_AttachPhysicsBody2D(engine,world,anchor,&fixed,&shape,1) != FORGE_OK ||
        Forge_AttachPhysicsBody2D(engine,world,mover,&dynamic,&shape,1) != FORGE_OK) return false;
    d.first_entity = anchor; d.second_entity = foreign;
    if (create() != FORGE_INVALID_HANDLE || joint != 999) return false;
    d.second_entity = empty;
    if (create() != FORGE_NOT_FOUND || joint != 999) return false;
    d.second_entity = mover; d.struct_size = 1;
    if (create() != FORGE_BUFFER_TOO_SMALL || joint != 999) return false;
    d.struct_size = sizeof(d); d.flags = 4;
    if (create() != FORGE_INVALID_ARGUMENT || joint != 999) return false;
    d.flags = FORGE_PHYSICS_JOINT_SPRING | FORGE_PHYSICS_JOINT_COLLIDE_CONNECTED;
    d.rest_length = std::numeric_limits<double>::quiet_NaN();
    if (create() != FORGE_INVALID_ARGUMENT || joint != 999) return false;
    d.rest_length = 10; d.hertz = 0;
    if (create() != FORGE_INVALID_ARGUMENT || joint != 999) return false;
    d.hertz = 2; d.damping_ratio = .8f;
    if (create() != FORGE_OK || !joint || read() != FORGE_OK || state.flags != d.flags ||
        state.first_entity != anchor || state.second_entity != mover ||
        std::abs(state.current_length-20) > .001 || std::abs(state.rest_length-10) > .001) return false;
    ForgePhysics2DDistanceJointState untouched{1,77,11,22,33,44};
    if (Forge_GetPhysicsDistanceJoint2D(engine,world,joint,&untouched) != FORGE_BUFFER_TOO_SMALL ||
        untouched.current_length != 44) return false;
    untouched.struct_size = sizeof(untouched);
    if (Forge_GetPhysicsDistanceJoint2D(engine,other,joint,&untouched) != FORGE_INVALID_HANDLE ||
        untouched.current_length != 44 || Forge_DestroyPhysicsJoint2D(engine,other,joint) != FORGE_INVALID_HANDLE) return false;
    if (Forge_SetWorldPaused(engine,world,1) != FORGE_OK) return false;
    for (int i=0;i<240;++i) if (Forge_StepWorld(engine,world) != FORGE_OK) return false;
    if (read() != FORGE_OK || std::abs(state.current_length-10) > .5) return false;
    const auto retired = joint;
    if (Forge_DestroyPhysicsJoint2D(engine,world,joint) != FORGE_OK ||
        Forge_DestroyPhysicsJoint2D(engine,world,joint) != FORGE_INVALID_HANDLE ||
        read() != FORGE_INVALID_HANDLE || std::abs(state.current_length-10) > .5) return false;
    d.flags = 0;
    if (create() != FORGE_OK || joint == retired ||
        Forge_RemovePhysicsBody2D(engine,world,mover) != FORGE_OK || read() != FORGE_INVALID_HANDLE ||
        create() != FORGE_NOT_FOUND) return false;
    if (Forge_AttachPhysicsBody2D(engine,world,mover,&dynamic,&shape,1) != FORGE_OK ||
        create() != FORGE_OK || Forge_SetWorldPaused(engine,world,0) != FORGE_OK ||
        Forge_DestroyEntity(engine,world,anchor) != FORGE_OK ||
        read() != FORGE_INVALID_HANDLE) return false;
    return Forge_DestroyWorld(engine,world) == FORGE_OK && Forge_DestroyWorld(engine,other) == FORGE_OK;
#endif
}

/// @brief Verifies version discovery, diagnostics and forward-compatible output semantics.
/// @return Zero when the process-independent ABI queries follow their contracts.
int main()
{
    ForgeApiVersion version{};
    version.struct_size = static_cast<uint32_t>(sizeof(version));

    if (Forge_GetApiVersion(&version) != FORGE_OK)
    {
        std::cerr << "Forge_GetApiVersion rejected a correctly sized output structure.\n";
        return 1;
    }

    if (version.struct_size != sizeof(ForgeApiVersion) ||
        version.abi_major != 1 || version.abi_minor != 16 ||
        version.engine_major != 0 || version.engine_minor != 1 || version.engine_patch != 0)
    {
        std::cerr << "Forge_GetApiVersion returned unexpected version fields.\n";
        return 2;
    }

    ForgeApiVersion undersized{};
    undersized.struct_size = static_cast<uint32_t>(sizeof(uint32_t));
    undersized.abi_major = 77;
    if (Forge_GetApiVersion(&undersized) != FORGE_BUFFER_TOO_SMALL || undersized.abi_major != 77)
    {
        std::cerr << "Forge_GetApiVersion must reject undersized output without modifying it.\n";
        return 3;
    }

    struct ExtendedApiVersion
    {
        ForgeApiVersion version;
        uint32_t extension_sentinel;
    };

    ExtendedApiVersion extended{};
    extended.version.struct_size = static_cast<uint32_t>(sizeof(extended));
    extended.extension_sentinel = 0xA5A5A5A5U;
    if (Forge_GetApiVersion(&extended.version) != FORGE_OK ||
        extended.extension_sentinel != 0xA5A5A5A5U)
    {
        std::cerr << "Forge_GetApiVersion overwrote caller-owned trailing extension data.\n";
        return 4;
    }

    if (Forge_GetApiVersion(nullptr) != FORGE_INVALID_ARGUMENT)
    {
        std::cerr << "Forge_GetApiVersion must reject a null output pointer.\n";
        return 5;
    }

    uint64_t required_bytes = 0;
    if (Forge_GetLastError(nullptr, 0, &required_bytes) != FORGE_BUFFER_TOO_SMALL ||
        required_bytes <= 1)
    {
        std::cerr << "Forge_GetLastError size query did not report the required UTF-8 bytes.\n";
        return 6;
    }

    std::vector<char> message(static_cast<std::size_t>(required_bytes), '\0');
    if (Forge_GetLastError(message.data(), required_bytes, &required_bytes) != FORGE_OK ||
        std::strstr(message.data(), "Forge_GetApiVersion") == nullptr)
    {
        std::cerr << "Forge_GetLastError did not return the calling thread's last error.\n";
        return 7;
    }

    std::array<char, 1> undersized_message{'X'};
    if (Forge_GetLastError(undersized_message.data(), undersized_message.size(), &required_bytes) !=
            FORGE_BUFFER_TOO_SMALL ||
        undersized_message[0] != '\0')
    {
        std::cerr << "Forge_GetLastError did not safely terminate an undersized output buffer.\n";
        return 8;
    }

    ForgeUuid diagnostic_id{};
    if (Forge_GetDiagnosticId(&diagnostic_id) != FORGE_OK ||
        (diagnostic_id.bytes[6] >> 4U) != 7U ||
        (diagnostic_id.bytes[8] >> 6U) != 2U)
    {
        std::cerr << "Forge_GetDiagnosticId did not return an RFC 9562 UUIDv7.\n";
        return 9;
    }

    ForgeUuid second_id{};
    if (Forge_GetDiagnosticId(&second_id) != FORGE_OK ||
        std::memcmp(diagnostic_id.bytes, second_id.bytes, sizeof(diagnostic_id.bytes)) != 0)
    {
        std::cerr << "Repeated diagnostic ID queries must return the same thread-local identifier.\n";
        return 10;
    }

    ForgeResult other_thread_result = FORGE_INTERNAL_ERROR;
    std::thread other_thread([&other_thread_result]() {
        ForgeUuid other_thread_id{};
        other_thread_result = Forge_GetDiagnosticId(&other_thread_id);
    });
    other_thread.join();
    if (other_thread_result != FORGE_NOT_FOUND)
    {
        std::cerr << "Diagnostic state must be isolated between calling threads.\n";
        return 11;
    }


    // Exercise the initial C ABI Engine lifecycle against a temporary authorized project root.
    const std::filesystem::path project_root =
        std::filesystem::temp_directory_path() / "project_forge_abi_lifecycle_test";
    std::error_code filesystem_error;
    std::filesystem::remove_all(project_root, filesystem_error);
    filesystem_error.clear();
    std::filesystem::create_directories(project_root, filesystem_error);
    if (filesystem_error)
    {
        std::cerr << "Unable to create the temporary ABI project root.\\n";
        return 12;
    }

    const auto root_utf8 = project_root.u8string();
    std::string root_utf8_bytes;
    root_utf8_bytes.reserve(root_utf8.size());
    for (const char8_t character : root_utf8)
    {
        root_utf8_bytes.push_back(static_cast<char>(character));
    }

    ForgeHostConfig host_config{};
    host_config.struct_size = static_cast<uint32_t>(sizeof(host_config));
    host_config.project_root_utf8 = root_utf8_bytes.data();
    host_config.project_root_length = static_cast<uint32_t>(root_utf8_bytes.size());

    ForgeHostConfig diagnostics_config = host_config;
    diagnostics_config.diagnostics_path_utf8 = "logs/engine.log";
    diagnostics_config.diagnostics_path_length = 15;
    ForgeEngineHandle unsupported_engine = 99;
    if (Forge_Initialize(&diagnostics_config, &unsupported_engine) != FORGE_UNSUPPORTED ||
        unsupported_engine != 0)
    {
        std::cerr << "Forge_Initialize must reject the not-yet-implemented custom diagnostics path.\\n";
        std::filesystem::remove_all(project_root, filesystem_error);
        return 13;
    }

    ForgeEngineHandle engine = 0;
    if (Forge_Initialize(&host_config, &engine) != FORGE_OK || engine == 0)
    {
        std::cerr << "Forge_Initialize failed for a valid temporary project root.\\n";
        std::filesystem::remove_all(project_root, filesystem_error);
        return 14;
    }

    uint32_t engine_state = 0;
    if (Forge_GetEngineState(engine, &engine_state) != FORGE_OK ||
        engine_state != FORGE_ENGINE_STATE_READY)
    {
        std::cerr << "Forge_GetEngineState did not report a ready Engine session.\\n";
        (void)Forge_Shutdown(engine);
        std::filesystem::remove_all(project_root, filesystem_error);
        return 15;
    }

    if (!verify_transform3d(engine)) {
        std::cerr << "Transform3D ABI lifecycle test failed.\n";
        (void)Forge_Shutdown(engine);
        std::filesystem::remove_all(project_root, filesystem_error);
        return 22;
    }

    if (!verify_input(engine))
    {
        std::cerr << "Input ABI lifecycle test failed.\n";
        (void)Forge_Shutdown(engine);
        std::filesystem::remove_all(project_root, filesystem_error);
        return 20;
    }

    if (!(verify_physics(engine) && verify_sensor_overlaps(engine) && verify_raycasts(engine) && verify_area_queries(engine) && verify_distance_joints(engine) && verify_angular_commands(engine))) {
        std::cerr << "Physics ABI test failed.\n";
        (void)Forge_Shutdown(engine);
        std::filesystem::remove_all(project_root, filesystem_error);
        return 21;
    }

    ForgeEngineHandle second_engine = 99;
    if (Forge_Initialize(&host_config, &second_engine) != FORGE_INVALID_STATE ||
        second_engine != 0)
    {
        std::cerr << "Forge_Initialize allowed a second active Engine session.\\n";
        (void)Forge_Shutdown(engine);
        std::filesystem::remove_all(project_root, filesystem_error);
        return 16;
    }

    if (Forge_Shutdown(engine) != FORGE_OK ||
        Forge_Shutdown(engine) != FORGE_OK)
    {
        std::cerr << "Forge_Shutdown was not idempotent for the same Engine session.\\n";
        std::filesystem::remove_all(project_root, filesystem_error);
        return 17;
    }

    engine_state = 99;
    if (Forge_GetEngineState(engine, &engine_state) != FORGE_INVALID_HANDLE || engine_state != 0)
    {
        std::cerr << "A shut down Engine handle remained usable.\\n";
        std::filesystem::remove_all(project_root, filesystem_error);
        return 18;
    }

    ForgeEngineHandle restarted_engine = 0;
    if (Forge_Initialize(&host_config, &restarted_engine) != FORGE_OK ||
        restarted_engine == 0 || restarted_engine == engine ||
        Forge_Shutdown(restarted_engine) != FORGE_OK)
    {
        std::cerr << "A new Engine session could not start after clean shutdown.\\n";
        std::filesystem::remove_all(project_root, filesystem_error);
        return 19;
    }

    std::filesystem::remove_all(project_root, filesystem_error);

    std::cout << "Project Forge Native ABI version, diagnostics and lifecycle tests: PASS\\n";
    return 0;
}
