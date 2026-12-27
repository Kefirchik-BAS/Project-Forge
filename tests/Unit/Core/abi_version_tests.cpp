#include <forge/abi/forge_abi.h>

#include <array>
#include <algorithm>
#include <cmath>
#include <limits>
#include <cstdint>
#include <cstring>
#include <filesystem>
#include <string>
#include <iostream>
#include <thread>
#include <vector>

/// @brief Exercises native Jolt/ECS sync or stable optional exports in dependency-free builds.
bool verify_physics3d(ForgeEngineHandle engine)
{
    ForgePhysics3DConfig gravity{sizeof(gravity),0,-9.81f,0};
    ForgePhysics3DBodyDesc box{sizeof(box),FORGE_PHYSICS_STATIC,FORGE_PHYSICS3D_BOX,0,4,.5f,4,.5f,0,0,0,1000,.5f,0,1};
    ForgePhysics3DMotionDesc motion{sizeof(motion),0,3,0,.05f,0};
    ForgePhysics3DSegmentQuery segment{sizeof(segment),3,0,0,8,0,0,-2,0};
    ForgePhysics3DSphereQuery overlap{sizeof(overlap),3,0,0,2,0,3};
    std::array<ForgeEntityHandle,4> overlap_hits{99,98,97,96};uint32_t overlap_count=77;
    ForgePhysics3DGroundQuery ground_query{sizeof(ground_query),1,0,.1f,.5f};
    ForgePhysics3DGroundHit ground_hit{};ground_hit.struct_size=sizeof(ground_hit);ground_hit.entity=123;
    ForgePhysics3DSegmentHit segment_hit{};segment_hit.struct_size=sizeof(segment_hit);
    ForgePhysics3DBodyState state{};
    state.struct_size=sizeof(state);
#if !defined(FORGE_EXPECT_JOLT)
    auto cylinder=box; cylinder.shape=FORGE_PHYSICS3D_CYLINDER;
    auto capsule=box;capsule.shape=FORGE_PHYSICS3D_CAPSULE;
    ForgePhysics3DFilterDesc filter{sizeof(filter),7,255,0};
    return Forge_QueryPhysics3DGround(engine,0,&ground_query,&ground_hit)==FORGE_UNSUPPORTED && ground_hit.entity==123 &&
        Forge_AttachPhysicsBody3DConstrained(engine,0,0,&capsule,&motion,5)==FORGE_UNSUPPORTED &&
        Forge_AttachPhysicsBody3DFiltered(engine,0,0,&capsule,&motion,5,&filter)==FORGE_UNSUPPORTED &&
        Forge_AttachPhysicsBody3DFiltered(engine,0,0,nullptr,nullptr,0,nullptr)==FORGE_UNSUPPORTED &&
        Forge_AttachPhysicsSensor3D(engine,0,0,&capsule,&filter)==FORGE_UNSUPPORTED &&
        Forge_AttachPhysicsSensor3D(engine,0,0,nullptr,nullptr)==FORGE_UNSUPPORTED &&
        Forge_AttachPhysicsBody3D(engine,0,0,&capsule)==FORGE_UNSUPPORTED &&
        Forge_AttachPhysicsBody3DWithMotion(engine,0,0,&capsule,&motion)==FORGE_UNSUPPORTED &&
        Forge_AttachPhysicsBody3D(engine,0,0,&cylinder)==FORGE_UNSUPPORTED &&
        Forge_AttachPhysicsBody3DWithMotion(engine,0,0,&cylinder,&motion)==FORGE_UNSUPPORTED &&
        Forge_EnablePhysics3D(engine,0,&gravity)==FORGE_UNSUPPORTED &&
        Forge_AttachPhysicsBody3D(engine,0,0,&box)==FORGE_UNSUPPORTED &&
        Forge_GetPhysicsBody3DState(engine,0,0,&state)==FORGE_UNSUPPORTED &&
        Forge_DetachPhysicsBody3D(engine,0,0)==FORGE_UNSUPPORTED &&
        Forge_SetPhysicsBody3DVelocity(engine,0,0,1,2,3)==FORGE_UNSUPPORTED &&
        Forge_ApplyPhysicsBody3DImpulse(engine,0,0,1,2,3)==FORGE_UNSUPPORTED &&
        Forge_AttachPhysicsBody3DWithMotion(engine,0,0,&box,&motion)==FORGE_UNSUPPORTED &&
        Forge_SetPhysicsBody3DAngularVelocity(engine,0,0,1,2,3)==FORGE_UNSUPPORTED &&
        Forge_ApplyPhysicsBody3DAngularImpulse(engine,0,0,1,2,3)==FORGE_UNSUPPORTED &&
        Forge_QueryPhysics3DSegment(engine,0,&segment,&segment_hit)==FORGE_UNSUPPORTED &&
        Forge_OverlapPhysicsSphere3D(engine,0,&overlap,overlap_hits.data(),4,&overlap_count)==FORGE_UNSUPPORTED &&
        Forge_GetPhysicsBody3DLastStepContacts(engine,0,0,overlap_hits.data(),4,&overlap_count)==FORGE_UNSUPPORTED &&
        Forge_GetPhysicsBody3DContacts(engine,0,0,FORGE_CONTACT3D_ACTIVE,overlap_hits.data(),4,&overlap_count)==FORGE_UNSUPPORTED &&
        Forge_GetPhysicsBody3DSensorContacts(engine,0,0,FORGE_CONTACT3D_ACTIVE,overlap_hits.data(),4,&overlap_count)==FORGE_UNSUPPORTED &&
        Forge_GetPhysicsBody3DSensorContacts(engine,0,0,99,nullptr,1,nullptr)==FORGE_UNSUPPORTED &&
        overlap_count==77 && overlap_hits[0]==99;
#else
    ForgeWorldConfig config{sizeof(config),FORGE_WORLD_KIND_3D,1.0/60.0,4,1,0};
    ForgeWorldHandle world{}, other{}, flat{}, slow{};
    if (Forge_CreateWorld(engine,&config,&world)!=FORGE_OK || Forge_CreateWorld(engine,&config,&other)!=FORGE_OK)
        return false;
    config.world_kind=FORGE_WORLD_KIND_2D;
    if (Forge_CreateWorld(engine,&config,&flat)!=FORGE_OK) return false;
    config.world_kind=FORGE_WORLD_KIND_3D;config.fixed_delta_seconds=1.0/30.0;
    if (Forge_CreateWorld(engine,&config,&slow)!=FORGE_OK) return false;
    auto invalid=gravity;invalid.gravity_y=std::numeric_limits<float>::quiet_NaN();
    if (Forge_EnablePhysics3D(engine,world,&invalid)!=FORGE_INVALID_ARGUMENT ||
        Forge_EnablePhysics3D(engine,flat,&gravity)!=FORGE_INVALID_STATE ||
        Forge_EnablePhysics3D(engine,slow,&gravity)!=FORGE_INVALID_STATE ||
        Forge_EnablePhysics3D(engine,world,&gravity)!=FORGE_OK ||
        Forge_EnablePhysics3D(engine,world,&gravity)!=FORGE_INVALID_STATE ||
        Forge_EnablePhysics3D(engine,other,&gravity)!=FORGE_OK) return false;
    ForgeEntityHandle floor{}, sphere{}, rotate{}, foreign{};
    ForgeTransform3D floor_pose{sizeof(floor_pose),0,0,-.5,0,0,0,0,8,1,8};
    ForgeTransform3D sphere_pose{sizeof(sphere_pose),0,0,4,0,10,20,30,1,1,1};
    ForgeTransform3D rotated{sizeof(rotated),0,10,2,0,10,90,35,2,3,4};
    if (Forge_CreateEntity3D(engine,world,nullptr,&floor_pose,&floor)!=FORGE_OK ||
        Forge_CreateEntity3D(engine,world,nullptr,&sphere_pose,&sphere)!=FORGE_OK ||
        Forge_CreateEntity3D(engine,world,nullptr,&rotated,&rotate)!=FORGE_OK ||
        Forge_CreateEntity3D(engine,other,nullptr,&sphere_pose,&foreign)!=FORGE_OK ||
        Forge_AttachPhysicsBody3D(engine,world,floor,&box)!=FORGE_OK ||
        Forge_AttachPhysicsBody3D(engine,world,floor,&box)!=FORGE_CONFLICT) return false;
    box.shape=FORGE_PHYSICS3D_SPHERE;
    if (Forge_AttachPhysicsBody3D(engine,world,rotate,&box)!=FORGE_OK) return false;
    box.motion=FORGE_PHYSICS_DYNAMIC;
    auto invalid_box=box;invalid_box.radius=-1;
    if (Forge_AttachPhysicsBody3D(engine,world,sphere,&invalid_box)!=FORGE_INVALID_ARGUMENT ||
        Forge_AttachPhysicsBody3D(engine,world,sphere,&box)!=FORGE_OK ||
        Forge_AttachPhysicsBody3D(engine,other,foreign,&box)!=FORGE_OK ||
        Forge_GetPhysicsBody3DState(engine,other,sphere,&state)!=FORGE_INVALID_HANDLE ||
        Forge_SetEntityTransform3D(engine,world,sphere,&sphere_pose)!=FORGE_INVALID_STATE ||
        Forge_SetPhysicsBody3DVelocity(engine,world,floor,1,0,0)!=FORGE_INVALID_ARGUMENT ||
        Forge_SetPhysicsBody3DVelocity(engine,world,sphere,std::numeric_limits<float>::infinity(),0,0)!=FORGE_INVALID_ARGUMENT)
        return false;
    if (Forge_QueryPhysics3DSegment(engine,world,&segment,&segment_hit)!=FORGE_OK ||
        segment_hit.hit!=1 || segment_hit.entity!=sphere || std::abs(segment_hit.point_y-4.5f)>.005f ||
        std::abs(segment_hit.normal_y-1)>.005f) return false;
    segment.ignore_entity=sphere;
    if (Forge_QueryPhysics3DSegment(engine,world,&segment,&segment_hit)!=FORGE_OK ||
        segment_hit.entity!=floor || std::abs(segment_hit.point_y)>.005f) return false;
    segment.ignore_entity=foreign;
    if (Forge_QueryPhysics3DSegment(engine,world,&segment,&segment_hit)!=FORGE_INVALID_HANDLE ||
        segment_hit.entity!=floor) return false;
    segment.ignore_entity=0;segment.mask=4;
    if (Forge_QueryPhysics3DSegment(engine,world,&segment,&segment_hit)!=FORGE_INVALID_ARGUMENT ||
        segment_hit.entity!=floor) return false;
    segment.mask=3;segment.start_x=segment.end_x=20;
    if (Forge_QueryPhysics3DSegment(engine,world,&segment,&segment_hit)!=FORGE_OK ||
        segment_hit.hit!=0 || segment_hit.entity!=0 || segment_hit.fraction!=1 || segment_hit.point_x!=20)
        return false;
    segment_hit.struct_size=1;
    if (Forge_QueryPhysics3DSegment(engine,world,&segment,&segment_hit)!=FORGE_BUFFER_TOO_SMALL ||
        segment_hit.fraction!=1) return false;
    // Sphere count discovery, deterministic handles, no partial result on undersized/invalid output.
    if (Forge_OverlapPhysicsSphere3D(engine,world,&overlap,nullptr,0,&overlap_count)!=FORGE_BUFFER_TOO_SMALL ||
        overlap_count!=2 || Forge_OverlapPhysicsSphere3D(engine,world,&overlap,overlap_hits.data(),1,&overlap_count)!=FORGE_BUFFER_TOO_SMALL ||
        overlap_count!=2 || overlap_hits!=std::array<ForgeEntityHandle,4>{99,98,97,96}) return false;
    if (Forge_OverlapPhysicsSphere3D(engine,world,&overlap,overlap_hits.data(),4,&overlap_count)!=FORGE_OK ||
        overlap_count!=2 || overlap_hits[0]!=std::min(floor,sphere) || overlap_hits[1]!=std::max(floor,sphere) ||
        overlap_hits[2]!=97 || overlap_hits[3]!=96) return false;
    const auto overlap_previous=overlap_hits;overlap_count=77;
    overlap.ignore_entity=foreign;
    if (Forge_OverlapPhysicsSphere3D(engine,world,&overlap,overlap_hits.data(),4,&overlap_count)!=FORGE_INVALID_HANDLE ||
        overlap_count!=77 || overlap_hits!=overlap_previous) return false;
    overlap.ignore_entity=0;overlap.radius=std::numeric_limits<float>::quiet_NaN();
    if (Forge_OverlapPhysicsSphere3D(engine,world,&overlap,overlap_hits.data(),4,&overlap_count)!=FORGE_INVALID_ARGUMENT ||
        overlap_count!=77 || overlap_hits!=overlap_previous) return false;
    overlap.radius=3;overlap.struct_size=4;
    if (Forge_OverlapPhysicsSphere3D(engine,world,&overlap,overlap_hits.data(),4,&overlap_count)!=FORGE_BUFFER_TOO_SMALL ||
        overlap_count!=77 || overlap_hits!=overlap_previous) return false;
    overlap.struct_size=sizeof(overlap);overlap.mask=2;
    if (Forge_OverlapPhysicsSphere3D(engine,world,&overlap,overlap_hits.data(),4,&overlap_count)!=FORGE_OK ||
        overlap_count!=1 || overlap_hits[0]!=sphere) return false;
    overlap.ignore_entity=sphere;
    if (Forge_OverlapPhysicsSphere3D(engine,world,&overlap,nullptr,0,&overlap_count)!=FORGE_OK || overlap_count!=0)
        return false;
    overlap.ignore_entity=0;overlap.mask=3;overlap.center_x=30;
    if (Forge_OverlapPhysicsSphere3D(engine,world,&overlap,nullptr,0,&overlap_count)!=FORGE_OK || overlap_count!=0)
        return false;
    // Initial snapshot and invalid outputs do not touch caller-owned buffers.
    std::array<ForgeEntityHandle,4> contact_hits{99,98,97,96};uint32_t contact_count=77;
    if (Forge_GetPhysicsBody3DLastStepContacts(engine,world,sphere,nullptr,0,&contact_count)!=FORGE_OK || contact_count!=0 ||
        Forge_GetPhysicsBody3DLastStepContacts(engine,world,foreign,contact_hits.data(),4,&contact_count)!=FORGE_INVALID_HANDLE ||
        Forge_GetPhysicsBody3DLastStepContacts(engine,world,sphere,nullptr,1,&contact_count)!=FORGE_INVALID_ARGUMENT ||
        contact_count!=0 || contact_hits[0]!=99) return false;
    for(uint32_t mode=FORGE_CONTACT3D_ACTIVE;mode<=FORGE_CONTACT3D_ENDED;++mode)
        if(Forge_GetPhysicsBody3DContacts(engine,world,sphere,mode,nullptr,0,&contact_count)!=FORGE_OK||contact_count!=0)
            return false;
    contact_count=77;
    if(Forge_GetPhysicsBody3DContacts(engine,world,sphere,3,contact_hits.data(),4,&contact_count)!=FORGE_INVALID_ARGUMENT||
       Forge_GetPhysicsBody3DContacts(engine,world,foreign,FORGE_CONTACT3D_ACTIVE,contact_hits.data(),4,&contact_count)!=FORGE_INVALID_HANDLE||
       Forge_GetPhysicsBody3DContacts(engine,world,sphere,FORGE_CONTACT3D_ACTIVE,nullptr,1,&contact_count)!=FORGE_INVALID_ARGUMENT||
       contact_count!=77||contact_hits[0]!=99)return false;
    ForgeTransform3D pose{};pose.struct_size=sizeof(pose);
    if (Forge_SetWorldPaused(engine,world,1)!=FORGE_OK ||
        Forge_StepWorld(engine,world)!=FORGE_OK ||
        Forge_GetEntityTransform3D(engine,world,sphere,&pose)!=FORGE_OK || !(pose.position_y<4 && pose.position_y>3.9))
        return false;
    // At a gimbal singularity, X=0 and Z=35-10 represents the identical pose.
    if (Forge_GetEntityTransform3D(engine,world,rotate,&pose)!=FORGE_OK ||
        std::abs(pose.rotation_y_degrees-90)>0.003 || std::abs(pose.rotation_x_degrees)>0.003 ||
        std::abs(pose.rotation_z_degrees-25)>0.003 || pose.scale_x!=2 || pose.scale_y!=3 || pose.scale_z!=4)
        return false;
    ForgeUpdateResult frame{};frame.struct_size=sizeof(frame);
    if (Forge_SetWorldPaused(engine,world,0)!=FORGE_OK) return false;
    bool contact_seen=false,persistent_begin=false;
    for (int i=0;i<180;++i) {
        if (Forge_UpdateWorld(engine,world,1.0/60.0,&frame)!=FORGE_OK || frame.steps_executed!=1)
            return false;
        if(!persistent_begin) {
            contact_hits={99,98,97,96};
            if(Forge_GetPhysicsBody3DContacts(engine,world,sphere,FORGE_CONTACT3D_BEGAN,contact_hits.data(),4,&contact_count)!=FORGE_OK)return false;
            if(contact_count) {
                if(contact_count!=1||contact_hits[0]!=floor||contact_hits[1]!=98||
                   Forge_GetPhysicsBody3DContacts(engine,world,sphere,FORGE_CONTACT3D_BEGAN,nullptr,0,&contact_count)!=FORGE_BUFFER_TOO_SMALL||
                   contact_count!=1)return false;
                persistent_begin=true;
            }
        }
        if (!contact_seen) {
            contact_hits={99,98,97,96};
            if (Forge_GetPhysicsBody3DLastStepContacts(engine,world,sphere,contact_hits.data(),4,&contact_count)!=FORGE_OK) return false;
            if (contact_count) {
                if (contact_count!=1 || contact_hits[0]!=floor || contact_hits[1]!=98 ||
                    Forge_GetPhysicsBody3DLastStepContacts(engine,world,sphere,nullptr,0,&contact_count)!=FORGE_BUFFER_TOO_SMALL ||
                    contact_count!=1 || Forge_GetPhysicsBody3DLastStepContacts(engine,world,floor,contact_hits.data(),4,&contact_count)!=FORGE_OK ||
                    contact_count!=1 || contact_hits[0]!=sphere || contact_hits[1]!=98) return false;
                contact_seen=true;
            }
        }
    }
    contact_hits={99,98,97,96};
    if(!contact_seen||!persistent_begin||
       Forge_GetPhysicsBody3DContacts(engine,world,sphere,FORGE_CONTACT3D_ACTIVE,contact_hits.data(),4,&contact_count)!=FORGE_OK||
       contact_count!=1||contact_hits[0]!=floor||contact_hits[1]!=98||
       Forge_GetPhysicsBody3DContacts(engine,world,floor,FORGE_CONTACT3D_ACTIVE,contact_hits.data(),4,&contact_count)!=FORGE_OK||
       contact_count!=1||contact_hits[0]!=sphere||
       Forge_GetPhysicsBody3DContacts(engine,world,sphere,FORGE_CONTACT3D_BEGAN,nullptr,0,&contact_count)!=FORGE_OK||contact_count!=0||
       Forge_GetPhysicsBody3DContacts(engine,world,sphere,FORGE_CONTACT3D_ENDED,nullptr,0,&contact_count)!=FORGE_OK||contact_count!=0)
        return false;
    if (Forge_GetPhysicsBody3DState(engine,world,sphere,&state)!=FORGE_OK ||
        state.motion!=FORGE_PHYSICS_DYNAMIC || std::abs(state.position_y-.5f)>.04f ||
        Forge_GetEntityTransform3D(engine,world,sphere,&pose)!=FORGE_OK ||
        std::abs(pose.position_y-state.position_y)>1e-5 || pose.scale_y!=1 ||
        Forge_GetPhysicsBody3DState(engine,other,foreign,&state)!=FORGE_OK || state.position_y!=4)
        return false;
    if (Forge_SetPhysicsBody3DVelocity(engine,world,sphere,1,2,0)!=FORGE_OK ||
        Forge_ApplyPhysicsBody3DImpulse(engine,world,sphere,0,1000,0)!=FORGE_OK ||
        Forge_GetPhysicsBody3DState(engine,world,sphere,&state)!=FORGE_OK || state.velocity_y<=2 ||
        Forge_UpdateWorld(engine,world,1.0/60.0,&frame)!=FORGE_OK ||
        Forge_GetEntityTransform3D(engine,world,sphere,&pose)!=FORGE_OK || pose.position_y<=.52)
        return false;
    // With-motion attachment is atomic: invalid fields never create a body.
    ForgeEntityHandle spinner{};
    ForgeTransform3D spinner_pose{sizeof(spinner_pose),0,6,6,0,0,0,0,1,1,1};
    auto spin_body=box;spin_body.shape=FORGE_PHYSICS3D_BOX;spin_body.gravity_factor=0;
    spin_body.half_x=.5f;spin_body.half_y=.5f;spin_body.half_z=.5f;
    if (Forge_CreateEntity3D(engine,world,nullptr,&spinner_pose,&spinner)!=FORGE_OK) return false;
    auto bad_motion=motion;bad_motion.angular_damping=-1;
    auto small_motion=motion;small_motion.struct_size=4;
    if (Forge_AttachPhysicsBody3DWithMotion(engine,world,spinner,&spin_body,nullptr)!=FORGE_INVALID_ARGUMENT ||
        Forge_AttachPhysicsBody3DWithMotion(engine,world,spinner,&spin_body,&small_motion)!=FORGE_BUFFER_TOO_SMALL ||
        Forge_AttachPhysicsBody3DWithMotion(engine,world,spinner,&spin_body,&bad_motion)!=FORGE_INVALID_ARGUMENT ||
        Forge_GetPhysicsBody3DState(engine,world,spinner,&state)!=FORGE_NOT_FOUND ||
        Forge_AttachPhysicsBody3DWithMotion(engine,world,spinner,&spin_body,&motion)!=FORGE_OK ||
        Forge_GetPhysicsBody3DState(engine,world,spinner,&state)!=FORGE_OK || std::abs(state.angular_velocity_y-3)>.001f ||
        Forge_SetPhysicsBody3DAngularVelocity(engine,world,floor,0,3,0)!=FORGE_INVALID_ARGUMENT ||
        Forge_ApplyPhysicsBody3DAngularImpulse(engine,other,spinner,0,3,0)!=FORGE_INVALID_HANDLE ||
        Forge_SetPhysicsBody3DAngularVelocity(engine,world,spinner,0,26,0)!=FORGE_INVALID_ARGUMENT ||
        Forge_SetPhysicsBody3DAngularVelocity(engine,world,spinner,0,2,0)!=FORGE_OK ||
        Forge_ApplyPhysicsBody3DAngularImpulse(engine,world,spinner,0,50,0)!=FORGE_OK ||
        Forge_GetPhysicsBody3DState(engine,world,spinner,&state)!=FORGE_OK || state.angular_velocity_y<=2 ||
        Forge_SetWorldPaused(engine,world,1)!=FORGE_OK || Forge_StepWorld(engine,world)!=FORGE_OK ||
        Forge_GetEntityTransform3D(engine,world,spinner,&pose)!=FORGE_OK || pose.rotation_y_degrees<.5 ||
        Forge_SetWorldPaused(engine,world,0)!=FORGE_OK) return false;
    // ABI 1.22 keeps the original descriptor layout and uses only cylinder radius and half_y.
    ForgeEntityHandle cylinder_entity{};
    ForgeTransform3D cylinder_pose{sizeof(cylinder_pose),0,15,3,0,0,0,0,5,6,7};
    auto cylinder=box; cylinder.shape=FORGE_PHYSICS3D_CYLINDER;
    cylinder.motion=FORGE_PHYSICS_STATIC;cylinder.half_x=0;cylinder.half_y=2;cylinder.half_z=0;cylinder.radius=1;
    auto bad_cylinder=cylinder;bad_cylinder.half_y=0;
    ForgePhysics3DSegmentQuery cylinder_segment{sizeof(cylinder_segment),1,0,15,6,0,15,0,0};
    ForgePhysics3DSegmentHit cylinder_hit{};cylinder_hit.struct_size=sizeof(cylinder_hit);
    if (Forge_CreateEntity3D(engine,world,nullptr,&cylinder_pose,&cylinder_entity)!=FORGE_OK ||
        Forge_AttachPhysicsBody3D(engine,world,cylinder_entity,&bad_cylinder)!=FORGE_INVALID_ARGUMENT ||
        Forge_AttachPhysicsBody3D(engine,world,cylinder_entity,&cylinder)!=FORGE_OK ||
        Forge_QueryPhysics3DSegment(engine,world,&cylinder_segment,&cylinder_hit)!=FORGE_OK ||
        cylinder_hit.entity!=cylinder_entity || std::abs(cylinder_hit.point_y-5)>.005f) return false;
    cylinder_segment.start_x=cylinder_segment.end_x=15.9f;
    cylinder_segment.start_z=cylinder_segment.end_z=.9f;
    if (Forge_QueryPhysics3DSegment(engine,world,&cylinder_segment,&cylinder_hit)!=FORGE_OK || cylinder_hit.hit ||
        Forge_DetachPhysicsBody3D(engine,world,cylinder_entity)!=FORGE_OK) return false;
    cylinder.motion=FORGE_PHYSICS_DYNAMIC;
    if (Forge_AttachPhysicsBody3DWithMotion(engine,world,cylinder_entity,&cylinder,&motion)!=FORGE_OK ||
        Forge_GetPhysicsBody3DState(engine,world,cylinder_entity,&state)!=FORGE_OK ||
        std::abs(state.angular_velocity_y-3)>.001f ||
        Forge_DetachPhysicsBody3D(engine,world,cylinder_entity)!=FORGE_OK) return false;
    // ABI 1.23 adds a capsule without changing either attach structure.
    auto capsule=cylinder;capsule.shape=FORGE_PHYSICS3D_CAPSULE;capsule.motion=FORGE_PHYSICS_STATIC;
    auto bad_capsule=capsule;bad_capsule.radius=0;
    cylinder_segment.start_x=cylinder_segment.end_x=15.8f;
    cylinder_segment.start_z=cylinder_segment.end_z=0;
    cylinder_segment.start_y=7;
    if (Forge_AttachPhysicsBody3D(engine,world,cylinder_entity,&bad_capsule)!=FORGE_INVALID_ARGUMENT ||
        Forge_AttachPhysicsBody3D(engine,world,cylinder_entity,&capsule)!=FORGE_OK ||
        Forge_QueryPhysics3DSegment(engine,world,&cylinder_segment,&cylinder_hit)!=FORGE_OK ||
        cylinder_hit.entity!=cylinder_entity || std::abs(cylinder_hit.point_y-5.6f)>.005f ||
        Forge_DetachPhysicsBody3D(engine,world,cylinder_entity)!=FORGE_OK) return false;
    capsule.motion=FORGE_PHYSICS_DYNAMIC;
    if (Forge_AttachPhysicsBody3DWithMotion(engine,world,cylinder_entity,&capsule,&motion)!=FORGE_OK ||
        Forge_GetPhysicsBody3DState(engine,world,cylinder_entity,&state)!=FORGE_OK ||
        std::abs(state.angular_velocity_y-3)>.001f ||
        Forge_DetachPhysicsBody3D(engine,world,cylinder_entity)!=FORGE_OK) return false;
    // ABI 1.24 uses the existing descriptors plus an explicit world rotation-lock mask.
    auto locked_motion=motion;locked_motion.angular_velocity_x=1;
    auto static_capsule=capsule;static_capsule.motion=FORGE_PHYSICS_STATIC;
    const auto xz=FORGE_PHYSICS3D_LOCK_ROTATION_X|FORGE_PHYSICS3D_LOCK_ROTATION_Z;
    if (Forge_AttachPhysicsBody3DConstrained(engine,world,cylinder_entity,&capsule,nullptr,xz)!=FORGE_INVALID_ARGUMENT ||
        Forge_AttachPhysicsBody3DConstrained(engine,world,cylinder_entity,&capsule,&small_motion,xz)!=FORGE_BUFFER_TOO_SMALL ||
        Forge_AttachPhysicsBody3DConstrained(engine,world,cylinder_entity,&capsule,&motion,8)!=FORGE_INVALID_ARGUMENT ||
        Forge_AttachPhysicsBody3DConstrained(engine,world,cylinder_entity,&static_capsule,&motion,xz)!=FORGE_INVALID_ARGUMENT ||
        Forge_AttachPhysicsBody3DConstrained(engine,world,cylinder_entity,&capsule,&locked_motion,xz)!=FORGE_INVALID_ARGUMENT ||
        Forge_AttachPhysicsBody3DConstrained(engine,world,cylinder_entity,&capsule,&motion,xz)!=FORGE_OK ||
        Forge_SetPhysicsBody3DAngularVelocity(engine,world,cylinder_entity,4,2,5)!=FORGE_OK ||
        Forge_GetPhysicsBody3DState(engine,world,cylinder_entity,&state)!=FORGE_OK ||
        std::abs(state.angular_velocity_x)>.001f || std::abs(state.angular_velocity_z)>.001f || std::abs(state.angular_velocity_y-2)>.001f ||
        Forge_DetachPhysicsBody3D(engine,world,cylinder_entity)!=FORGE_OK) return false;
    // Actual volume sweep and explicit ABI errors, with live ECS identity and no partial writes.
    ForgeEntityHandle probe{};
    ForgeTransform3D probe_pose{sizeof(probe_pose),0,3,1.05,0,0,0,0,1,1,1};
    auto probe_desc=capsule;probe_desc.radius=.5f;probe_desc.half_y=.5f;
    if(Forge_CreateEntity3D(engine,world,nullptr,&probe_pose,&probe)!=FORGE_OK||
        Forge_AttachPhysicsBody3DConstrained(engine,world,probe,&probe_desc,&motion,xz)!=FORGE_OK) return false;
    ground_query.source_entity=probe;
    if(Forge_QueryPhysics3DGround(engine,world,&ground_query,&ground_hit)!=FORGE_OK||ground_hit.hit!=1||
        ground_hit.entity!=floor||std::abs(ground_hit.fraction-.5f)>.04f||std::abs(ground_hit.normal_y-1)>.005f||
        std::abs(ground_hit.point_y)>.005f) return false;
    ground_query.source_entity=foreign;
    if(Forge_QueryPhysics3DGround(engine,world,&ground_query,&ground_hit)!=FORGE_INVALID_HANDLE||ground_hit.entity!=floor) return false;
    ground_query.source_entity=probe;ground_query.distance=0;
    if(Forge_QueryPhysics3DGround(engine,world,&ground_query,&ground_hit)!=FORGE_INVALID_ARGUMENT||ground_hit.entity!=floor) return false;
    ground_query.distance=.02f;
    if(Forge_QueryPhysics3DGround(engine,world,&ground_query,&ground_hit)!=FORGE_OK||ground_hit.hit||ground_hit.entity||
        ground_hit.fraction!=1||ground_hit.normal_y!=0||ground_hit.point_y!=0) return false;
    ground_hit.struct_size=1;
    if(Forge_QueryPhysics3DGround(engine,world,&ground_query,&ground_hit)!=FORGE_BUFFER_TOO_SMALL||ground_hit.fraction!=1||
        Forge_DestroyEntity(engine,world,probe)!=FORGE_OK) return false;
    const auto previous=state;state.struct_size=1;
    if (Forge_GetPhysicsBody3DState(engine,world,sphere,&state)!=FORGE_BUFFER_TOO_SMALL || state.position_y!=previous.position_y)
        return false;
    state.struct_size=sizeof(state);
    // ABI 1.27: filter rejects invalid descriptors without partial publication.
    ForgeWorldHandle filtered_world{};
    ForgeWorldConfig filter_config{sizeof(filter_config),FORGE_WORLD_KIND_3D,1.0/60.0,4,1,0};
    ForgeEntityHandle filtered_floor{}, accepted{}, rejected{}, rejected_reverse{};
    auto filter_floor_desc=box;filter_floor_desc.motion=FORGE_PHYSICS_STATIC;filter_floor_desc.shape=FORGE_PHYSICS3D_BOX;
    filter_floor_desc.half_x=4;filter_floor_desc.half_y=.5f;filter_floor_desc.half_z=4;
    auto filter_body_desc=box;filter_body_desc.shape=FORGE_PHYSICS3D_BOX;
    filter_body_desc.half_x=.5f;filter_body_desc.half_y=.5f;filter_body_desc.half_z=.5f;
    ForgePhysics3DMotionDesc rest{sizeof(rest),0,0,0,.05f,.05f};
    ForgePhysics3DFilterDesc floor_filter{sizeof(floor_filter),7,1U<<2,0};
    ForgePhysics3DFilterDesc body_filter{sizeof(body_filter),2,1U<<7,0};
    auto invalid_filter=body_filter;invalid_filter.collision_layer=8;
    auto large_mask=body_filter;large_mask.collision_mask=256;
    auto reserved_filter=body_filter;reserved_filter.reserved=1;
    auto small_filter=body_filter;small_filter.struct_size=4;
    auto zero_mask=body_filter;zero_mask.collision_mask=0;
    auto reverse_filter=body_filter;reverse_filter.collision_layer=1;
    ForgeTransform3D filtered_pose{sizeof(filtered_pose),0,-3,1.05,0,0,0,0,1,1,1};
    if(Forge_CreateWorld(engine,&filter_config,&filtered_world)!=FORGE_OK||
        Forge_EnablePhysics3D(engine,filtered_world,&gravity)!=FORGE_OK||
        Forge_CreateEntity3D(engine,filtered_world,nullptr,&floor_pose,&filtered_floor)!=FORGE_OK||
        Forge_CreateEntity3D(engine,filtered_world,nullptr,&filtered_pose,&accepted)!=FORGE_OK||
        Forge_AttachPhysicsBody3DFiltered(engine,filtered_world,filtered_floor,&filter_floor_desc,&rest,0,&floor_filter)!=FORGE_OK||
        Forge_AttachPhysicsBody3DFiltered(engine,filtered_world,accepted,&filter_body_desc,&rest,0,nullptr)!=FORGE_INVALID_ARGUMENT||
        Forge_AttachPhysicsBody3DFiltered(engine,filtered_world,accepted,&filter_body_desc,nullptr,0,&body_filter)!=FORGE_INVALID_ARGUMENT||
        Forge_AttachPhysicsBody3DFiltered(engine,filtered_world,accepted,&filter_body_desc,&rest,0,&small_filter)!=FORGE_BUFFER_TOO_SMALL||
        Forge_AttachPhysicsBody3DFiltered(engine,filtered_world,accepted,&filter_body_desc,&rest,0,&invalid_filter)!=FORGE_INVALID_ARGUMENT||
        Forge_AttachPhysicsBody3DFiltered(engine,filtered_world,accepted,&filter_body_desc,&rest,0,&large_mask)!=FORGE_INVALID_ARGUMENT||
        Forge_AttachPhysicsBody3DFiltered(engine,filtered_world,accepted,&filter_body_desc,&rest,0,&reserved_filter)!=FORGE_INVALID_ARGUMENT||
        Forge_GetPhysicsBody3DState(engine,filtered_world,accepted,&state)!=FORGE_NOT_FOUND||
        Forge_AttachPhysicsBody3DFiltered(engine,filtered_world,accepted,&filter_body_desc,&rest,7,&body_filter)!=FORGE_OK||
        Forge_AttachPhysicsBody3DFiltered(engine,filtered_world,accepted,&filter_body_desc,&rest,0,&body_filter)!=FORGE_CONFLICT) return false;
    filtered_pose.position_x=0;
    if(Forge_CreateEntity3D(engine,filtered_world,nullptr,&filtered_pose,&rejected)!=FORGE_OK||
        Forge_AttachPhysicsBody3DFiltered(engine,filtered_world,rejected,&filter_body_desc,&rest,0,&zero_mask)!=FORGE_OK) return false;
    filtered_pose.position_x=3;
    if(Forge_CreateEntity3D(engine,filtered_world,nullptr,&filtered_pose,&rejected_reverse)!=FORGE_OK||
        Forge_AttachPhysicsBody3DFiltered(engine,filtered_world,rejected_reverse,&filter_body_desc,&rest,0,&reverse_filter)!=FORGE_OK) return false;
    ForgePhysics3DGroundQuery filter_ground{sizeof(filter_ground),1,accepted,.7f,.5f};
    ground_hit.struct_size=sizeof(ground_hit);
    if(Forge_QueryPhysics3DGround(engine,filtered_world,&filter_ground,&ground_hit)!=FORGE_OK||ground_hit.entity!=filtered_floor) return false;
    filter_ground.source_entity=rejected;
    if(Forge_QueryPhysics3DGround(engine,filtered_world,&filter_ground,&ground_hit)!=FORGE_OK||ground_hit.hit) return false;
    ForgePhysics3DSegmentQuery filter_ray{sizeof(filter_ray),2,0,0,4,0,0,-1,0};
    segment_hit.struct_size=sizeof(segment_hit);
    if(Forge_QueryPhysics3DSegment(engine,filtered_world,&filter_ray,&segment_hit)!=FORGE_OK||segment_hit.entity!=rejected) return false;
    for(int tick=0;tick<90;++tick) if(Forge_UpdateWorld(engine,filtered_world,1.0/60.0,&frame)!=FORGE_OK) return false;
    if(Forge_GetPhysicsBody3DState(engine,filtered_world,accepted,&state)!=FORGE_OK||std::abs(state.position_y-.5f)>.07f||
        Forge_GetPhysicsBody3DState(engine,filtered_world,rejected,&state)!=FORGE_OK||state.position_y>=-1||
        Forge_GetPhysicsBody3DState(engine,filtered_world,rejected_reverse,&state)!=FORGE_OK||state.position_y>=-1||
        Forge_GetPhysicsBody3DContacts(engine,filtered_world,filtered_floor,FORGE_CONTACT3D_ACTIVE,contact_hits.data(),4,&contact_count)!=FORGE_OK||
        contact_count!=1||contact_hits[0]!=accepted||Forge_DestroyWorld(engine,filtered_world)!=FORGE_OK) return false;

    // ABI 1.28: static sensor acquisition is atomic and never changes solid query semantics.
    ForgeWorldHandle sensor_world{};ForgeEntityHandle sensor{}, sensor_floor{}, entering{}, masked{};
    ForgeTransform3D sensor_pose{sizeof(sensor_pose),0,0,2,0,0,0,0,1,1,1};
    ForgeTransform3D entry_pose{sizeof(entry_pose),0,-2,3.05,0,0,0,0,1,1,1};
    auto volume_desc=filter_floor_desc;volume_desc.half_y=.3f;
    auto visitor_desc=filter_body_desc;visitor_desc.motion=FORGE_PHYSICS_DYNAMIC;
    auto visitor_filter=body_filter;visitor_filter.collision_mask=255;
    auto masked_filter=visitor_filter;masked_filter.collision_mask=1;
    if(Forge_CreateWorld(engine,&filter_config,&sensor_world)!=FORGE_OK||
       Forge_EnablePhysics3D(engine,sensor_world,&gravity)!=FORGE_OK||
       Forge_CreateEntity3D(engine,sensor_world,nullptr,&sensor_pose,&sensor)!=FORGE_OK||
       Forge_AttachPhysicsSensor3D(engine,sensor_world,sensor,nullptr,&floor_filter)!=FORGE_INVALID_ARGUMENT||
       Forge_AttachPhysicsSensor3D(engine,sensor_world,sensor,&volume_desc,nullptr)!=FORGE_INVALID_ARGUMENT||
       Forge_AttachPhysicsSensor3D(engine,sensor_world,sensor,&volume_desc,&small_filter)!=FORGE_BUFFER_TOO_SMALL||
       Forge_AttachPhysicsSensor3D(engine,sensor_world,sensor,&volume_desc,&invalid_filter)!=FORGE_INVALID_ARGUMENT||
       Forge_AttachPhysicsSensor3D(engine,sensor_world,sensor,&volume_desc,&large_mask)!=FORGE_INVALID_ARGUMENT||
       Forge_AttachPhysicsSensor3D(engine,sensor_world,sensor,&volume_desc,&reserved_filter)!=FORGE_INVALID_ARGUMENT||
       Forge_AttachPhysicsSensor3D(engine,sensor_world,sensor,&visitor_desc,&floor_filter)!=FORGE_INVALID_ARGUMENT||
       Forge_GetPhysicsBody3DState(engine,sensor_world,sensor,&state)!=FORGE_NOT_FOUND||
       Forge_AttachPhysicsSensor3D(engine,sensor_world,sensor,&volume_desc,&floor_filter)!=FORGE_OK||
       Forge_AttachPhysicsSensor3D(engine,sensor_world,sensor,&volume_desc,&floor_filter)!=FORGE_CONFLICT||
       Forge_CreateEntity3D(engine,sensor_world,nullptr,&floor_pose,&sensor_floor)!=FORGE_OK||
       Forge_AttachPhysicsBody3D(engine,sensor_world,sensor_floor,&filter_floor_desc)!=FORGE_OK||
       Forge_CreateEntity3D(engine,sensor_world,nullptr,&entry_pose,&entering)!=FORGE_OK||
       Forge_AttachPhysicsBody3DFiltered(engine,sensor_world,entering,&visitor_desc,&rest,0,&visitor_filter)!=FORGE_OK)return false;
    entry_pose.position_x=2;
    if(Forge_CreateEntity3D(engine,sensor_world,nullptr,&entry_pose,&masked)!=FORGE_OK||
       Forge_AttachPhysicsBody3DFiltered(engine,sensor_world,masked,&visitor_desc,&rest,0,&masked_filter)!=FORGE_OK)return false;
    contact_hits={99,98,97,96};contact_count=77;
    if(Forge_GetPhysicsBody3DSensorContacts(engine,sensor_world,sensor,3,contact_hits.data(),4,&contact_count)!=FORGE_INVALID_ARGUMENT||
       Forge_GetPhysicsBody3DSensorContacts(engine,sensor_world,sensor,0,nullptr,1,&contact_count)!=FORGE_INVALID_ARGUMENT||
       Forge_GetPhysicsBody3DSensorContacts(engine,sensor_world,sensor,0,contact_hits.data(),257,&contact_count)!=FORGE_INVALID_ARGUMENT||
       Forge_GetPhysicsBody3DSensorContacts(engine,sensor_world,foreign,0,contact_hits.data(),4,&contact_count)!=FORGE_INVALID_HANDLE||
       contact_count!=77||contact_hits[0]!=99)return false;
    for(uint32_t mode=0;mode<3;++mode)if(Forge_GetPhysicsBody3DSensorContacts(engine,sensor_world,sensor,mode,nullptr,0,&contact_count)!=FORGE_OK||contact_count!=0)return false;
    ForgePhysics3DSegmentQuery sensor_ray{sizeof(sensor_ray),1,0,0,3,0,0,-1,0};
    if(Forge_QueryPhysics3DSegment(engine,sensor_world,&sensor_ray,&segment_hit)!=FORGE_OK||segment_hit.entity!=sensor_floor)return false;
    ForgePhysics3DGroundQuery sensor_ground{sizeof(sensor_ground),1,entering,.7f,.5f};
    if(Forge_QueryPhysics3DGround(engine,sensor_world,&sensor_ground,&ground_hit)!=FORGE_OK||ground_hit.hit)return false;
    unsigned sensor_enters=0,sensor_exits=0;bool sensor_active=false;
    for(int tick=0;tick<150;++tick) {
        if(Forge_UpdateWorld(engine,sensor_world,1.0/60.0,&frame)!=FORGE_OK)return false;
        contact_hits={99,98,97,96};
        if(Forge_GetPhysicsBody3DSensorContacts(engine,sensor_world,sensor,FORGE_CONTACT3D_BEGAN,contact_hits.data(),4,&contact_count)!=FORGE_OK)return false;
        if(contact_count) {
            ++sensor_enters;
            if(contact_count!=1||contact_hits[0]!=entering||contact_hits[1]!=98||
               Forge_GetPhysicsBody3DSensorContacts(engine,sensor_world,sensor,FORGE_CONTACT3D_BEGAN,nullptr,0,&contact_count)!=FORGE_BUFFER_TOO_SMALL||contact_count!=1||
               Forge_GetPhysicsBody3DSensorContacts(engine,sensor_world,entering,FORGE_CONTACT3D_BEGAN,contact_hits.data(),4,&contact_count)!=FORGE_OK||
               contact_count!=1||contact_hits[0]!=sensor||contact_hits[1]!=98)return false;
        }
        if(Forge_GetPhysicsBody3DSensorContacts(engine,sensor_world,sensor,FORGE_CONTACT3D_ACTIVE,contact_hits.data(),4,&contact_count)!=FORGE_OK)return false;
        if(contact_count){if(contact_count!=1||contact_hits[0]!=entering)return false;sensor_active=true;}
        if(Forge_GetPhysicsBody3DSensorContacts(engine,sensor_world,sensor,FORGE_CONTACT3D_ENDED,contact_hits.data(),4,&contact_count)!=FORGE_OK)return false;
        if(contact_count){if(contact_count!=1||contact_hits[0]!=entering)return false;++sensor_exits;}
        if(Forge_GetPhysicsBody3DContacts(engine,sensor_world,sensor,FORGE_CONTACT3D_ACTIVE,nullptr,0,&contact_count)!=FORGE_OK||contact_count!=0||
           Forge_GetPhysicsBody3DLastStepContacts(engine,sensor_world,sensor,nullptr,0,&contact_count)!=FORGE_OK||contact_count!=0)return false;
    }
    if(sensor_enters!=1||sensor_exits!=1||!sensor_active||
       Forge_GetPhysicsBody3DState(engine,sensor_world,entering,&state)!=FORGE_OK||std::abs(state.position_y-.5f)>.07f||
       Forge_GetPhysicsBody3DState(engine,sensor_world,masked,&state)!=FORGE_OK||std::abs(state.position_y-.5f)>.07f||
       Forge_DetachPhysicsBody3D(engine,sensor_world,sensor)!=FORGE_OK||
       Forge_GetPhysicsBody3DSensorContacts(engine,sensor_world,sensor,0,contact_hits.data(),4,&contact_count)!=FORGE_NOT_FOUND||
       Forge_AttachPhysicsBody3D(engine,sensor_world,sensor,&volume_desc)!=FORGE_OK||
       Forge_GetPhysicsBody3DSensorContacts(engine,sensor_world,sensor,0,nullptr,0,&contact_count)!=FORGE_OK||contact_count!=0||
       Forge_DestroyWorld(engine,sensor_world)!=FORGE_OK)return false;

    // A coordinate overflow faults synchronization without publishing a partial pose.
    ForgeTransform3D edge_pose{sizeof(edge_pose),0,99.9,0,0,0,0,0,1,1,1};
    ForgeEntityHandle edge{};
    auto fast=box;fast.velocity_x=50;fast.gravity_factor=0;
    if (Forge_CreateEntity3D(engine,other,nullptr,&edge_pose,&edge)!=FORGE_OK ||
        Forge_AttachPhysicsBody3D(engine,other,edge,&fast)!=FORGE_OK ||
        Forge_UpdateWorld(engine,other,1.0/60.0,&frame)!=FORGE_INVALID_STATE ||
        Forge_GetEntityTransform3D(engine,other,edge,&pose)!=FORGE_OK || pose.position_x!=99.9 ||
        Forge_GetEntityTransform3D(engine,other,foreign,&pose)!=FORGE_OK || pose.position_y!=4 ||
        Forge_GetPhysicsBody3DState(engine,other,edge,&state)!=FORGE_INVALID_STATE ||
        Forge_UpdateWorld(engine,other,1.0/60.0,&frame)!=FORGE_INVALID_STATE ||
        Forge_DetachPhysicsBody3D(engine,other,edge)!=FORGE_OK)
        return false;
    if (Forge_DetachPhysicsBody3D(engine,world,sphere)!=FORGE_OK ||
        Forge_GetPhysicsBody3DState(engine,world,sphere,&state)!=FORGE_NOT_FOUND ||
        Forge_SetEntityTransform3D(engine,world,sphere,&sphere_pose)!=FORGE_OK ||
        Forge_AttachPhysicsBody3D(engine,world,sphere,&box)!=FORGE_OK ||
        Forge_DestroyEntity(engine,world,sphere)!=FORGE_OK ||
        Forge_GetPhysicsBody3DState(engine,world,sphere,&state)!=FORGE_INVALID_HANDLE ||
        Forge_UpdateWorld(engine,world,1.0/60.0,&frame)!=FORGE_OK ||
        Forge_DestroyWorld(engine,world)!=FORGE_OK ||
        Forge_GetPhysicsBody3DState(engine,world,floor,&state)!=FORGE_INVALID_HANDLE ||
        Forge_DestroyWorld(engine,other)!=FORGE_OK || Forge_DestroyWorld(engine,flat)!=FORGE_OK ||
        Forge_DestroyWorld(engine,slow)!=FORGE_OK) return false;
    return true;
#endif
}

/// ABI 1.29: real Jolt constraint lifetimes, opaque handles and prefix-safe output.
bool verify_physics3d_joints(ForgeEngineHandle engine)
{
    ForgePhysics3DDistanceJointDesc desc{sizeof(desc),0,1,2,0,0,0,0,0,0,2,0,0,0};
    ForgePhysics3DJointHandle handle=99;ForgePhysics3DDistanceJointState state{};
    state.struct_size=sizeof(state);state.current_length=77;
#if !defined(FORGE_EXPECT_JOLT)
    return Forge_CreatePhysicsDistanceJoint3D(engine,0,&desc,&handle)==FORGE_UNSUPPORTED&&handle==99&&
        Forge_CreatePhysicsDistanceJoint3D(engine,0,nullptr,nullptr)==FORGE_UNSUPPORTED&&
        Forge_GetPhysicsDistanceJoint3D(engine,0,handle,&state)==FORGE_UNSUPPORTED&&state.current_length==77&&
        Forge_GetPhysicsDistanceJoint3D(engine,0,handle,nullptr)==FORGE_UNSUPPORTED&&
        Forge_DestroyPhysicsJoint3D(engine,0,handle)==FORGE_UNSUPPORTED;
#else
    ForgeWorldConfig config{sizeof(config),FORGE_WORLD_KIND_3D,1.0/60.0,4,1,0};
    ForgePhysics3DConfig gravity{sizeof(gravity),0,-9.81f,0};
    ForgeWorldHandle world{},other{},flat{};
    if(Forge_CreateWorld(engine,&config,&world)!=FORGE_OK||Forge_CreateWorld(engine,&config,&other)!=FORGE_OK)return false;
    config.world_kind=FORGE_WORLD_KIND_2D;
    if(Forge_CreateWorld(engine,&config,&flat)!=FORGE_OK||
        Forge_CreatePhysicsDistanceJoint3D(engine,world,&desc,&handle)!=FORGE_INVALID_STATE||handle!=99||
        Forge_CreatePhysicsDistanceJoint3D(engine,flat,&desc,&handle)!=FORGE_INVALID_STATE||handle!=99||
        Forge_EnablePhysics3D(engine,world,&gravity)!=FORGE_OK||Forge_EnablePhysics3D(engine,other,&gravity)!=FORGE_OK)return false;
    ForgeTransform3D first_pose{sizeof(first_pose),0,0,5,0,0,0,90,1,1,1};
    ForgeTransform3D bob_pose{sizeof(bob_pose),0,0,4,0,0,0,0,1,1,1};
    ForgePhysics3DBodyDesc fixed{sizeof(fixed),FORGE_PHYSICS_STATIC,FORGE_PHYSICS3D_BOX,0,.2f,.2f,.2f,.5f,0,0,0,1,.5f,0,1};
    auto body=fixed;body.motion=FORGE_PHYSICS_DYNAMIC;body.half_x=body.half_y=body.half_z=.3f;
    ForgeEntityHandle anchor{},bob{},missing{},sensor{},foreign{};
    ForgePhysics3DFilterDesc filter{sizeof(filter),0,255,0};
    if(Forge_CreateEntity3D(engine,world,nullptr,&first_pose,&anchor)!=FORGE_OK||
        Forge_CreateEntity3D(engine,world,nullptr,&bob_pose,&bob)!=FORGE_OK||
        Forge_CreateEntity3D(engine,world,nullptr,&bob_pose,&missing)!=FORGE_OK||
        Forge_CreateEntity3D(engine,world,nullptr,&first_pose,&sensor)!=FORGE_OK||
        Forge_CreateEntity3D(engine,other,nullptr,&bob_pose,&foreign)!=FORGE_OK||
        Forge_AttachPhysicsBody3D(engine,world,anchor,&fixed)!=FORGE_OK||
        Forge_AttachPhysicsBody3D(engine,world,bob,&body)!=FORGE_OK||
        Forge_AttachPhysicsSensor3D(engine,world,sensor,&fixed,&filter)!=FORGE_OK||
        Forge_AttachPhysicsBody3D(engine,other,foreign,&body)!=FORGE_OK)return false;
    desc.first_entity=anchor;desc.second_entity=bob;desc.anchor_first_x=1;
    auto invalid=desc;invalid.second_entity=missing;
    if(Forge_CreatePhysicsDistanceJoint3D(engine,world,&invalid,&handle)!=FORGE_NOT_FOUND||handle!=99)return false;
    invalid=desc;invalid.second_entity=foreign;
    if(Forge_CreatePhysicsDistanceJoint3D(engine,world,&invalid,&handle)!=FORGE_INVALID_HANDLE||handle!=99)return false;
    invalid=desc;invalid.first_entity=sensor;
    if(Forge_CreatePhysicsDistanceJoint3D(engine,world,&invalid,&handle)!=FORGE_INVALID_ARGUMENT||handle!=99)return false;
    invalid=desc;invalid.second_entity=anchor;
    if(Forge_CreatePhysicsDistanceJoint3D(engine,world,&invalid,&handle)!=FORGE_INVALID_ARGUMENT||handle!=99)return false;
    invalid=desc;invalid.struct_size=4;
    if(Forge_CreatePhysicsDistanceJoint3D(engine,world,&invalid,&handle)!=FORGE_BUFFER_TOO_SMALL||handle!=99)return false;
    invalid=desc;invalid.reserved2=1;
    if(Forge_CreatePhysicsDistanceJoint3D(engine,world,&invalid,&handle)!=FORGE_INVALID_ARGUMENT||handle!=99)return false;
    invalid=desc;invalid.hertz=std::numeric_limits<float>::quiet_NaN();
    if(Forge_CreatePhysicsDistanceJoint3D(engine,world,&invalid,&handle)!=FORGE_INVALID_ARGUMENT||handle!=99||
        Forge_CreatePhysicsDistanceJoint3D(engine,world,nullptr,&handle)!=FORGE_INVALID_ARGUMENT||
        Forge_CreatePhysicsDistanceJoint3D(engine,world,&desc,nullptr)!=FORGE_INVALID_ARGUMENT)return false;
    if(Forge_CreatePhysicsDistanceJoint3D(engine,world,&desc,&handle)!=FORGE_OK||!handle||handle==99||
        (handle>>63)!=1||Forge_GetPhysicsDistanceJoint3D(engine,world,handle,&state)!=FORGE_OK||
        state.first_entity!=anchor||state.second_entity!=bob||std::abs(state.world_anchor_first_x)>.001f||
        std::abs(state.world_anchor_first_y-6)>.001f||std::abs(state.current_length-2)>.001f||state.reserved!=0)return false;
    auto untouched=state;untouched.current_length=77;untouched.struct_size=4;
    if(Forge_GetPhysicsDistanceJoint3D(engine,world,handle,&untouched)!=FORGE_BUFFER_TOO_SMALL||untouched.current_length!=77)return false;
    untouched.struct_size=sizeof(untouched);
    if(Forge_GetPhysicsDistanceJoint3D(engine,other,handle,&untouched)!=FORGE_INVALID_HANDLE||untouched.current_length!=77||
        Forge_GetPhysicsDistanceJoint3D(engine,world,1,&untouched)!=FORGE_INVALID_HANDLE||untouched.current_length!=77||
        Forge_DestroyPhysicsJoint3D(engine,other,handle)!=FORGE_INVALID_HANDLE)return false;
    ForgeUpdateResult frame{};frame.struct_size=sizeof(frame);
    if(Forge_SetPhysicsBody3DVelocity(engine,world,bob,2,0,0)!=FORGE_OK)return false;
    for(int tick=0;tick<45;++tick)if(Forge_UpdateWorld(engine,world,1.0/60.0,&frame)!=FORGE_OK)return false;
    ForgeTransform3D solved{};solved.struct_size=sizeof(solved);
    if(Forge_GetPhysicsDistanceJoint3D(engine,world,handle,&state)!=FORGE_OK||std::abs(state.current_length-2)>.03f||
        std::abs(state.world_anchor_second_x)<.2f||Forge_GetEntityTransform3D(engine,world,bob,&solved)!=FORGE_OK||
        std::abs(solved.position_x-state.world_anchor_second_x)>.001||std::abs(solved.position_y-state.world_anchor_second_y)>.001)return false;
    if(Forge_DestroyPhysicsJoint3D(engine,world,handle)!=FORGE_OK||Forge_DestroyPhysicsJoint3D(engine,world,handle)!=FORGE_INVALID_HANDLE||
        Forge_GetPhysicsDistanceJoint3D(engine,world,handle,&untouched)!=FORGE_INVALID_HANDLE||untouched.current_length!=77)return false;
    ForgePhysics3DJointHandle elastic{};desc.hertz=4;desc.damping_ratio=.7f;
    if(Forge_CreatePhysicsDistanceJoint3D(engine,world,&desc,&elastic)!=FORGE_OK||elastic==handle||
        Forge_GetPhysicsDistanceJoint3D(engine,world,elastic,&state)!=FORGE_OK||state.hertz!=4||state.damping_ratio!=.7f||
        Forge_DetachPhysicsBody3D(engine,world,bob)!=FORGE_OK||
        Forge_GetPhysicsDistanceJoint3D(engine,world,elastic,&untouched)!=FORGE_INVALID_HANDLE||untouched.current_length!=77||
        Forge_AttachPhysicsBody3D(engine,world,bob,&body)!=FORGE_OK||
        Forge_CreatePhysicsDistanceJoint3D(engine,world,&desc,&handle)!=FORGE_OK||handle==elastic||
        Forge_DestroyEntity(engine,world,anchor)!=FORGE_OK||
        Forge_GetPhysicsDistanceJoint3D(engine,world,handle,&untouched)!=FORGE_INVALID_HANDLE||untouched.current_length!=77||
        Forge_UpdateWorld(engine,world,1.0/60.0,&frame)!=FORGE_OK)return false;
    if(Forge_DestroyWorld(engine,world)!=FORGE_OK||Forge_GetPhysicsDistanceJoint3D(engine,world,handle,&untouched)!=FORGE_INVALID_HANDLE||
       Forge_DestroyWorld(engine,other)!=FORGE_OK||Forge_DestroyWorld(engine,flat)!=FORGE_OK)return false;
    return true;
#endif
}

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

/// ABI 1.30: ordered batch reads are exact, including absent sprites, and failures write nothing.
static bool verify_snapshot2d(ForgeEngineHandle engine)
{
    ForgeWorldConfig config{sizeof(config),FORGE_WORLD_KIND_2D,1.0/60.0,4,1,0};
    ForgeWorldHandle world{},other{};
    if(Forge_CreateWorld(engine,&config,&world)!=FORGE_OK||
        Forge_CreateWorld(engine,&config,&other)!=FORGE_OK)return false;
    ForgeEntityHandle first{},second{},foreign{},three{};
    if(Forge_CreateEntity(engine,world,nullptr,&first)!=FORGE_OK||
        Forge_CreateEntity(engine,world,nullptr,&second)!=FORGE_OK||
        Forge_CreateEntity(engine,other,nullptr,&foreign)!=FORGE_OK||
        Forge_CreateEntity3D(engine,world,nullptr,nullptr,&three)!=FORGE_OK)return false;
    ForgeTransform2D pose{sizeof(pose),12.5,-8.25,45,2,.75};
    constexpr char path[]="Assets/Sprites/test.png";
    if(Forge_SetEntityTransform2D(engine,world,first,&pose)!=FORGE_OK||
        Forge_SetEntitySprite2D(engine,world,first,path,sizeof(path)-1)!=FORGE_OK)return false;
    const ForgeEntityHandle ids[]{second,first,second};
    std::array<ForgeSnapshot2D,4> rows{};
    rows[3].path_length=999;
    if(Forge_GetSnapshot2D(engine,world,ids,3,rows.data(),4)!=FORGE_OK||
        rows[0].path_length!=0||rows[0].transform.scale_x!=1||
        rows[1].transform.position_x!=12.5||rows[1].transform.position_y!=-8.25||
        rows[1].transform.rotation_degrees!=45||rows[1].transform.scale_x!=2||
        rows[1].transform.scale_y!=.75||rows[1].transform.struct_size!=sizeof(pose)||
        rows[1].path_length!=sizeof(path)-1||rows[1].reserved!=0||
        std::memcmp(rows[1].path_utf8,path,sizeof(path)-1)!=0||
        rows[2].path_length!=0||rows[3].path_length!=999)return false;
    const auto old=rows;
    const ForgeEntityHandle mixed[]{first,foreign}, incompatible[]{first,three};
    if(Forge_GetSnapshot2D(engine,world,ids,3,rows.data(),2)!=FORGE_BUFFER_TOO_SMALL||
        Forge_GetSnapshot2D(engine,world,mixed,2,rows.data(),4)!=FORGE_INVALID_HANDLE||
        Forge_GetSnapshot2D(engine,world,incompatible,2,rows.data(),4)!=FORGE_NOT_FOUND||
        Forge_GetSnapshot2D(engine,world,ids,0,rows.data(),4)!=FORGE_INVALID_ARGUMENT||
        Forge_GetSnapshot2D(engine,world,ids,FORGE_SNAPSHOT2D_MAX_BATCH+1,rows.data(),4)!=FORGE_INVALID_ARGUMENT||
        Forge_GetSnapshot2D(engine,world,nullptr,1,rows.data(),4)!=FORGE_INVALID_ARGUMENT||
        std::memcmp(rows.data(),old.data(),sizeof(rows))!=0)return false;
    constexpr char replacement[]="Assets/Sprites/next.png";
    pose.position_x=99;pose.rotation_degrees=180;
    if(Forge_SetEntitySprite2D(engine,world,first,replacement,sizeof(replacement)-1)!=FORGE_OK||
        Forge_SetEntityTransform2D(engine,world,first,&pose)!=FORGE_OK||
        Forge_GetSnapshot2D(engine,world,ids,3,rows.data(),4)!=FORGE_OK||
        rows[1].transform.position_x!=99||rows[1].transform.rotation_degrees!=180||
        rows[1].path_length!=sizeof(replacement)-1||
        std::memcmp(rows[1].path_utf8,replacement,sizeof(replacement)-1)!=0)return false;
    if(Forge_DestroyEntity(engine,world,first)!=FORGE_OK)return false;
    const auto after=rows;
    return Forge_GetSnapshot2D(engine,world,ids,3,rows.data(),4)==FORGE_INVALID_HANDLE&&
        std::memcmp(rows.data(),after.data(),sizeof(rows))==0&&
        Forge_DestroyWorld(engine,world)==FORGE_OK&&Forge_DestroyWorld(engine,other)==FORGE_OK;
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
        version.abi_major != 1 || version.abi_minor != 30 ||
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

    if (!verify_snapshot2d(engine)) {
        std::cerr << "Batched 2D snapshot ABI integration failed.\n";
        return 83;
    }
    if (!verify_physics3d(engine)) {
        std::cerr << "Physics3D ABI integration failed.\n";
        return 81;
    }
    if (!verify_physics3d_joints(engine)) {
        std::cerr << "Physics3D distance joint ABI integration failed.\n";
        return 82;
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
