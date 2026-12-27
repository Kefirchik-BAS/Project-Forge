#include <forge/abi/forge_abi.h>
#include <forge/abi/abi_mapping.hpp>

#include <cstddef>
#include <iostream>

/// @brief Verifies public ABI 1.4 struct sizes, alignments and field offsets on x64.
/// @return Zero when the C++ compiler observes the catalogued ABI layout.
int main()
{
    static_assert(sizeof(void*) == 8);
    static_assert(sizeof(ForgeSnapshot2D)==568 && alignof(ForgeSnapshot2D)==8 &&
        offsetof(ForgeSnapshot2D,path_length)==48 && offsetof(ForgeSnapshot2D,path_utf8)==56);
    static_assert(sizeof(ForgeResult) == 4);
    static_assert(sizeof(ForgePhysics3DConfig)==16 && alignof(ForgePhysics3DConfig)==4);
    static_assert(sizeof(ForgePhysics3DBodyDesc)==60 && alignof(ForgePhysics3DBodyDesc)==4);
    static_assert(offsetof(ForgePhysics3DBodyDesc, velocity_x)==32);
    static_assert(sizeof(ForgePhysics3DBodyState)==60 && alignof(ForgePhysics3DBodyState)==4);
    static_assert(sizeof(ForgePhysics3DMotionDesc)==24 && alignof(ForgePhysics3DMotionDesc)==4);
    static_assert(offsetof(ForgePhysics3DMotionDesc,linear_damping)==16);
    static_assert(sizeof(ForgePhysics3DFilterDesc)==16 && alignof(ForgePhysics3DFilterDesc)==4 &&
        offsetof(ForgePhysics3DFilterDesc,collision_layer)==4 && offsetof(ForgePhysics3DFilterDesc,collision_mask)==8 &&
        offsetof(ForgePhysics3DFilterDesc,reserved)==12);
    static_assert(sizeof(ForgePhysics3DJointHandle)==8);
    static_assert(sizeof(ForgePhysics3DDistanceJointDesc)==64 && alignof(ForgePhysics3DDistanceJointDesc)==8 &&
        offsetof(ForgePhysics3DDistanceJointDesc,first_entity)==8 && offsetof(ForgePhysics3DDistanceJointDesc,anchor_first_x)==24 &&
        offsetof(ForgePhysics3DDistanceJointDesc,rest_length)==48 && offsetof(ForgePhysics3DDistanceJointDesc,reserved2)==60);
    static_assert(sizeof(ForgePhysics3DDistanceJointState)==64 && alignof(ForgePhysics3DDistanceJointState)==8 &&
        offsetof(ForgePhysics3DDistanceJointState,world_anchor_second_x)==36 &&
        offsetof(ForgePhysics3DDistanceJointState,current_length)==52 && offsetof(ForgePhysics3DDistanceJointState,damping_ratio)==60);
    static_assert(sizeof(ForgePhysics3DSphereQuery)==32 && offsetof(ForgePhysics3DSphereQuery,center_x)==16);
    static_assert(sizeof(ForgePhysics3DSegmentQuery)==40 && offsetof(ForgePhysics3DSegmentQuery,start_x)==16);
    static_assert(sizeof(ForgePhysics3DSegmentHit)==48 && offsetof(ForgePhysics3DSegmentHit,fraction)==16);
    static_assert(sizeof(ForgePhysics3DGroundQuery)==24 && offsetof(ForgePhysics3DGroundQuery,distance)==16);
    static_assert(sizeof(ForgePhysics3DGroundHit)==48 && offsetof(ForgePhysics3DGroundHit,fraction)==16);
    static_assert(offsetof(ForgePhysics3DBodyState, rotation_w)==32);
    static_assert(offsetof(ForgePhysics3DBodyState, angular_velocity_x)==48);
    static_assert(sizeof(ForgeUuid) == 16 && alignof(ForgeUuid) == 1);
    static_assert(offsetof(ForgeUuid, bytes) == 0);
    static_assert(sizeof(ForgeApiVersion) == 24 && alignof(ForgeApiVersion) == 4);
    static_assert(offsetof(ForgeApiVersion, struct_size) == 0);
    static_assert(offsetof(ForgeApiVersion, abi_major) == 4);
    static_assert(offsetof(ForgeApiVersion, abi_minor) == 8);
    static_assert(offsetof(ForgeApiVersion, engine_major) == 12);
    static_assert(offsetof(ForgeApiVersion, engine_minor) == 16);
    static_assert(offsetof(ForgeApiVersion, engine_patch) == 20);
    static_assert(sizeof(ForgeHostConfig) == 40 && alignof(ForgeHostConfig) == 8);
    static_assert(offsetof(ForgeHostConfig, struct_size) == 0);
    static_assert(offsetof(ForgeHostConfig, flags) == 4);
    static_assert(offsetof(ForgeHostConfig, project_root_utf8) == 8);
    static_assert(offsetof(ForgeHostConfig, project_root_length) == 16);
    static_assert(offsetof(ForgeHostConfig, diagnostics_path_utf8) == 24);
    static_assert(offsetof(ForgeHostConfig, diagnostics_path_length) == 32);
    static_assert(sizeof(ForgeTextureHandle) == 8 && alignof(ForgeTextureHandle) == 8);
    static_assert(sizeof(ForgePhysics2DDistanceJoint) == 72 && alignof(ForgePhysics2DDistanceJoint) == 8);
    static_assert(offsetof(ForgePhysics2DDistanceJoint, anchor_first_x) == 24 && offsetof(ForgePhysics2DDistanceJoint, rest_length) == 56);
    static_assert(sizeof(ForgePhysics2DDistanceJointState) == 40 && offsetof(ForgePhysics2DDistanceJointState, current_length) == 32);
    static_assert(sizeof(ForgeDigitalBinding) == 8 && alignof(ForgeDigitalBinding) == 4);
    static_assert(offsetof(ForgeDigitalBinding, device) == 4 && offsetof(ForgeDigitalBinding, control) == 6);
    static_assert(sizeof(ForgeSpriteDraw) == 40 && offsetof(ForgeSpriteDraw, rgba) == 32);
    static_assert(sizeof(ForgeSpriteRegionDraw) == 56 && offsetof(ForgeSpriteRegionDraw, u0) == 40);
    static_assert(sizeof(ForgeCamera3D) == 56 && alignof(ForgeCamera3D) == 4 &&
        offsetof(ForgeCamera3D, eye_x) == 8 && offsetof(ForgeCamera3D, far_plane) == 52);
    static_assert(sizeof(ForgeMeshVertex3D) == 16 && offsetof(ForgeMeshVertex3D, rgba) == 12);
    static_assert(sizeof(ForgeTransform3D) == 80 && alignof(ForgeTransform3D) == 8);
    static_assert(offsetof(ForgeTransform3D, struct_size) == 0 && offsetof(ForgeTransform3D, reserved) == 4 &&
        offsetof(ForgeTransform3D, position_x) == 8 && offsetof(ForgeTransform3D, rotation_x_degrees) == 32 &&
        offsetof(ForgeTransform3D, scale_x) == 56 && offsetof(ForgeTransform3D, scale_z) == 72);
    static_assert(FORGE_COMPONENT_TYPE_TRANSFORM3D == 0x4652470000000003ULL);
    static_assert(sizeof(ForgeTexture2DDesc) == 20 && alignof(ForgeTexture2DDesc) == 4);
    static_assert(offsetof(ForgeTexture2DDesc, struct_size) == 0);
    static_assert(offsetof(ForgeTexture2DDesc, width) == 4);
    static_assert(offsetof(ForgeTexture2DDesc, height) == 8);
    static_assert(offsetof(ForgeTexture2DDesc, format) == 12);
    static_assert(offsetof(ForgeTexture2DDesc, flags) == 16);
    static_assert(FORGE_TEXTURE_FORMAT_RGBA8 == 1);
    static_assert(sizeof(ForgeRenderSurface) == 40 && alignof(ForgeRenderSurface) == 8);
    static_assert(offsetof(ForgeRenderSurface, struct_size) == 0);
    static_assert(offsetof(ForgeRenderSurface, flags) == 4);
    static_assert(offsetof(ForgeRenderSurface, native_display_handle) == 8);
    static_assert(offsetof(ForgeRenderSurface, native_window_handle) == 16);
    static_assert(offsetof(ForgeRenderSurface, width) == 24);
    static_assert(offsetof(ForgeRenderSurface, height) == 28);
    static_assert(offsetof(ForgeRenderSurface, clear_color_rgba) == 32);
    static_assert(FORGE_RENDER_SURFACE_VSYNC == 1);
    static_assert(sizeof(ForgeWorldConfig) == 40 && alignof(ForgeWorldConfig) == 8);
    static_assert(offsetof(ForgeWorldConfig, struct_size) == 0);
    static_assert(offsetof(ForgeWorldConfig, world_kind) == 4);
    static_assert(offsetof(ForgeWorldConfig, fixed_delta_seconds) == 8);
    static_assert(offsetof(ForgeWorldConfig, max_substeps) == 16);
    static_assert(offsetof(ForgeWorldConfig, time_scale) == 24);
    static_assert(offsetof(ForgeWorldConfig, flags) == 32);
    static_assert(sizeof(ForgeUpdateResult) == 24 && alignof(ForgeUpdateResult) == 8);
    static_assert(offsetof(ForgeUpdateResult, struct_size) == 0);
    static_assert(offsetof(ForgeUpdateResult, steps_executed) == 4);
    static_assert(offsetof(ForgeUpdateResult, backlog_clamped) == 8);
    static_assert(offsetof(ForgeUpdateResult, reserved) == 9);
    static_assert(offsetof(ForgeUpdateResult, interpolation_alpha) == 16);
    static_assert(sizeof(ForgeOperationInfo) == 36 && alignof(ForgeOperationInfo) == 4);
    static_assert(offsetof(ForgeOperationInfo, struct_size) == 0);
    static_assert(offsetof(ForgeOperationInfo, state) == 4);
    static_assert(offsetof(ForgeOperationInfo, result) == 8);
    static_assert(offsetof(ForgeOperationInfo, cancellable) == 12);
    static_assert(offsetof(ForgeOperationInfo, reserved) == 13);
    static_assert(offsetof(ForgeOperationInfo, progress) == 16);
    static_assert(offsetof(ForgeOperationInfo, diagnostic_id) == 20);
    static_assert(sizeof(ForgeBuffer) == 32 && alignof(ForgeBuffer) == 8);
    static_assert(offsetof(ForgeBuffer, struct_size) == 0);
    static_assert(offsetof(ForgeBuffer, data) == 8);
    static_assert(offsetof(ForgeBuffer, size) == 16);
    static_assert(offsetof(ForgeBuffer, buffer_token) == 24);

    static_assert(FORGE_OK == 0);
    static_assert(FORGE_INVALID_ARGUMENT == 1);
    static_assert(FORGE_INVALID_STATE == 2);
    static_assert(FORGE_INTERNAL_ERROR == 15);
    static_assert(FORGE_ENGINE_STATE_READY == 2);
    static_assert(FORGE_OPERATION_CANCELLED == 5);
    static_assert(FORGE_UNSUPPORTED == 16);
    static_assert(forge::core::to_abi_result(forge::core::ErrorCode::InvalidArgument) == FORGE_INVALID_ARGUMENT);
    static_assert(forge::core::to_abi_result(forge::core::ErrorCode::InvalidState) == FORGE_INVALID_STATE);
    static_assert(forge::core::to_abi_result(forge::core::ErrorCode::AlreadyExists) == FORGE_CONFLICT);
    static_assert(forge::core::to_abi_result(forge::core::ErrorCode::NotFound) == FORGE_NOT_FOUND);
    static_assert(forge::core::to_abi_result(forge::core::ErrorCode::OutOfMemory) == FORGE_OUT_OF_MEMORY);
    static_assert(forge::core::to_abi_result(forge::core::ErrorCode::IoError) == FORGE_IO_ERROR);
    static_assert(forge::core::to_abi_result(forge::core::ErrorCode::Cancelled) == FORGE_CANCELLED);
    static_assert(forge::core::to_abi_result(forge::core::ErrorCode::Timeout) == FORGE_TIMEOUT);
    static_assert(forge::core::to_abi_result(forge::core::ErrorCode::Unsupported) == FORGE_UNSUPPORTED);
    static_assert(forge::core::to_abi_result(forge::core::ErrorCode::QueueFull) == FORGE_RESOURCE_EXHAUSTED);
    static_assert(forge::core::to_abi_result(forge::core::ErrorCode::ResourceExhausted) == FORGE_RESOURCE_EXHAUSTED);
    static_assert(forge::core::to_abi_result(forge::core::ErrorCode::DependencyFailed) == FORGE_INVALID_STATE);
    static_assert(forge::core::to_abi_result(forge::core::ErrorCode::InternalError) == FORGE_INTERNAL_ERROR);

    std::cout << "Project Forge Native ABI C++ layout tests: PASS\n";
    return 0;
}
