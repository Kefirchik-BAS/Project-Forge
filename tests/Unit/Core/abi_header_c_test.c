#include <forge/abi/forge_abi.h>

#include <stddef.h>
#include <string.h>

/// @brief Confirms that the public Native ABI header is valid C11 with x64 layouts.
/// @return Zero when representative C ABI types and constants match their fixed values.
int main(void)
{
    _Static_assert(sizeof(void*) == 8, "Native ABI test target must be x64");
    _Static_assert(sizeof(ForgeResult) == 4, "ForgeResult must remain uint32_t");
    _Static_assert(sizeof(ForgeSnapshot2D) == 568 && _Alignof(ForgeSnapshot2D) == 8 &&
                   offsetof(ForgeSnapshot2D, path_length) == 48 && offsetof(ForgeSnapshot2D, path_utf8) == 56,
                   "Batched 2D snapshot layout changed");
    _Static_assert(sizeof(ForgeUuid) == 16 && _Alignof(ForgeUuid) == 1, "ForgeUuid layout changed");
    _Static_assert(sizeof(ForgeApiVersion) == 24 && _Alignof(ForgeApiVersion) == 4,
                   "ForgeApiVersion layout changed");
    _Static_assert(sizeof(ForgeHostConfig) == 40 && _Alignof(ForgeHostConfig) == 8,
                   "ForgeHostConfig layout changed");
    _Static_assert(offsetof(ForgeHostConfig, project_root_utf8) == 8, "Project path offset changed");
    _Static_assert(offsetof(ForgeHostConfig, diagnostics_path_utf8) == 24, "Diagnostics path offset changed");
    _Static_assert(sizeof(ForgeTextureHandle) == 8 && _Alignof(ForgeTextureHandle) == 8,
                   "ForgeTextureHandle layout changed");
    _Static_assert(sizeof(ForgePhysics2DConfig) == 16 && sizeof(ForgePhysics2DBodyDesc) == 36,
                   "Physics config/body layout changed");
    _Static_assert(sizeof(ForgePhysics2DBox) == 44 && offsetof(ForgePhysics2DBox, flags) == 40,
                   "Physics box layout changed");
    _Static_assert(sizeof(ForgePhysics2DBodyState) == 20, "Physics state layout changed");
    _Static_assert(sizeof(ForgePhysics2DRay) == 56 && offsetof(ForgePhysics2DRay, start_x) == 24,
                   "Physics ray query layout changed");
    _Static_assert(sizeof(ForgePhysics2DRayHit) == 48 && offsetof(ForgePhysics2DRayHit, fraction) == 40,
                   "Physics ray result layout changed");
    _Static_assert(sizeof(ForgePhysics2DArea) == 64 && offsetof(ForgePhysics2DArea, center_x) == 24 &&
                   offsetof(ForgePhysics2DArea, angle) == 56, "Physics area query layout changed");
    _Static_assert(sizeof(ForgePhysics2DDistanceJoint) == 72 && offsetof(ForgePhysics2DDistanceJoint, anchor_first_x) == 24 &&
                   offsetof(ForgePhysics2DDistanceJoint, rest_length) == 56 && offsetof(ForgePhysics2DDistanceJoint,hertz) == 64,
                   "Physics distance joint layout");
    _Static_assert(sizeof(ForgePhysics2DDistanceJointState) == 40 && offsetof(ForgePhysics2DDistanceJointState, current_length) == 32,
                   "Physics distance joint state layout");
    _Static_assert(sizeof(ForgeDigitalBinding) == 8 && offsetof(ForgeDigitalBinding, control) == 6, "Input binding layout changed");
    _Static_assert(sizeof(ForgeSpriteDraw) == 40, "Sprite layout changed");
    _Static_assert(sizeof(ForgeSpriteRegionDraw) == 56, "Sprite region layout changed");
    _Static_assert(sizeof(ForgeCamera3D) == 56 && offsetof(ForgeCamera3D, eye_x) == 8 &&
                   offsetof(ForgeCamera3D, far_plane) == 52, "3D camera layout");
    _Static_assert(sizeof(ForgeMeshVertex3D) == 16 && offsetof(ForgeMeshVertex3D, rgba) == 12,
                   "3D mesh vertex layout");
    _Static_assert(sizeof(ForgeTransform3D) == 80 && _Alignof(ForgeTransform3D) == 8 &&
                   offsetof(ForgeTransform3D, position_x) == 8 && offsetof(ForgeTransform3D, scale_z) == 72,
                   "Transform3D layout");
    _Static_assert(FORGE_COMPONENT_TYPE_TRANSFORM3D == 0x4652470000000003ULL, "Transform3D stable id");
    _Static_assert(sizeof(ForgeTexture2DDesc) == 20 && _Alignof(ForgeTexture2DDesc) == 4,
                   "ForgeTexture2DDesc layout changed");
    _Static_assert(offsetof(ForgeTexture2DDesc, width) == 4, "Texture width offset changed");
    _Static_assert(offsetof(ForgeTexture2DDesc, flags) == 16, "Texture flags offset changed");
    _Static_assert(FORGE_TEXTURE_FORMAT_RGBA8 == 1, "RGBA8 format value is permanent");
    _Static_assert(sizeof(ForgeRenderSurface) == 40 && _Alignof(ForgeRenderSurface) == 8,
                   "ForgeRenderSurface layout changed");
    _Static_assert(offsetof(ForgeRenderSurface, native_display_handle) == 8, "Render display offset changed");
    _Static_assert(offsetof(ForgeRenderSurface, native_window_handle) == 16, "Render window offset changed");
    _Static_assert(sizeof(ForgeWorldConfig) == 40 && _Alignof(ForgeWorldConfig) == 8,
                   "ForgeWorldConfig layout changed");
    _Static_assert(sizeof(ForgeUpdateResult) == 24 && _Alignof(ForgeUpdateResult) == 8,
                   "ForgeUpdateResult layout changed");
    _Static_assert(sizeof(ForgeOperationInfo) == 36 && _Alignof(ForgeOperationInfo) == 4,
                   "ForgeOperationInfo layout changed");
    _Static_assert(sizeof(ForgeBuffer) == 32 && _Alignof(ForgeBuffer) == 8,
                   "ForgeBuffer layout changed");
    _Static_assert(FORGE_OK == 0, "FORGE_OK value is permanent");
    _Static_assert(FORGE_INVALID_ARGUMENT == 1, "FORGE_INVALID_ARGUMENT value is permanent");
    _Static_assert(FORGE_INVALID_STATE == 2, "FORGE_INVALID_STATE value is permanent");
    _Static_assert(FORGE_INTERNAL_ERROR == 15, "FORGE_INTERNAL_ERROR value is permanent");
    _Static_assert(FORGE_UNSUPPORTED == 16, "FORGE_UNSUPPORTED value is appended");

    /* The new function is linkable from C and rejects bad batches even without a backend. */
    ForgeSpriteRegionDraw region = {0};
    region.u1 = region.v1 = 1.0f;
    if (Forge_DrawSpriteRegions(0, 0.0f, 0.0f, 1.0f, NULL, 1) != FORGE_INVALID_ARGUMENT ||
        Forge_DrawSpriteRegions(0, 0.0f, 0.0f, 1.0f, &region, 4097) != FORGE_INVALID_ARGUMENT ||
        Forge_DrawSpriteRegions(0, 0.0f, 0.0f, 0.0f, &region, 1) != FORGE_INVALID_ARGUMENT)
        return 2;
    const ForgeResult without_renderer = Forge_DrawSpriteRegions(0, 0.0f, 0.0f, 1.0f, NULL, 0);
    if (without_renderer != FORGE_UNSUPPORTED && without_renderer != FORGE_INVALID_HANDLE)
        return 3;

    ForgeCamera3D camera = {0};
    camera.struct_size = (uint32_t)sizeof(camera);
    camera.eye_z = 5.0f; camera.up_y = 1.0f;
    camera.vertical_fov_degrees = 60.0f; camera.near_plane = 0.1f; camera.far_plane = 100.0f;
    if (Forge_DrawMeshes3D(0, NULL, NULL, 0, NULL, 0) != FORGE_INVALID_ARGUMENT ||
        Forge_DrawMeshes3D(0, &camera, NULL, 65536, NULL, 3) != FORGE_INVALID_ARGUMENT ||
        Forge_DrawMeshes3D(0, &camera, NULL, 0, NULL, 3) != FORGE_INVALID_ARGUMENT)
        return 4;
    camera.flags = 1;
    if (Forge_DrawMeshes3D(0, &camera, NULL, 0, NULL, 0) != FORGE_INVALID_ARGUMENT)
        return 5;
    camera.flags = 0;
    const ForgeResult mesh_without_renderer = Forge_DrawMeshes3D(0, &camera, NULL, 0, NULL, 0);
    if (mesh_without_renderer != FORGE_UNSUPPORTED && mesh_without_renderer != FORGE_INVALID_HANDLE)
        return 6;

    ForgeTransform3D pose = {0};
    pose.struct_size = (uint32_t)sizeof(pose);
    pose.scale_x = pose.scale_y = pose.scale_z = 1.0;
    ForgeEntityHandle transform_entity = 99;
    if (Forge_CreateEntity3D(0, 0, NULL, &pose, &transform_entity) != FORGE_INVALID_HANDLE ||
        transform_entity != 0 || Forge_SetEntityTransform3D(0, 0, 0, &pose) != FORGE_INVALID_HANDLE ||
        Forge_GetEntityTransform3D(0, 0, 0, &pose) != FORGE_INVALID_HANDLE || pose.scale_z != 1.0)
        return 7;
    _Static_assert(sizeof(ForgePhysics3DConfig)==16, "Physics3D config ABI");
    _Static_assert(sizeof(ForgePhysics3DBodyDesc)==60, "Physics3D body description ABI");
    _Static_assert(sizeof(ForgePhysics3DBodyState)==60, "Physics3D body state ABI");
    _Static_assert(sizeof(ForgePhysics3DMotionDesc)==24, "Physics3D motion ABI");
    _Static_assert(sizeof(ForgePhysics3DFilterDesc)==16, "Physics3D filter ABI");
    _Static_assert(offsetof(ForgePhysics3DFilterDesc, collision_mask)==8, "Physics3D filter mask ABI");
    _Static_assert(sizeof(ForgePhysics3DSphereQuery)==32, "Physics3D sphere query ABI");
    _Static_assert(offsetof(ForgePhysics3DSphereQuery, center_x)==16, "Physics3D sphere center offset");
    _Static_assert(sizeof(ForgePhysics3DSegmentQuery)==40, "Physics3D query ABI");
    _Static_assert(sizeof(ForgePhysics3DSegmentHit)==48, "Physics3D hit ABI");
    _Static_assert(sizeof(ForgePhysics3DGroundQuery)==24, "Physics3D ground query ABI");
    _Static_assert(sizeof(ForgePhysics3DGroundHit)==48, "Physics3D ground hit ABI");
    ForgePhysics3DBodyDesc sensor = {0};
    sensor.struct_size = (uint32_t)sizeof(sensor);
    ForgePhysics3DFilterDesc filter = {(uint32_t)sizeof(filter), 0, 255, 0};
    const ForgeResult sensor_result = Forge_AttachPhysicsSensor3D(0, 0, 0, &sensor, &filter);
    if (sensor_result != FORGE_INVALID_ARGUMENT && sensor_result != FORGE_UNSUPPORTED) return 8;
    uint32_t sensor_count = 73;
    const ForgeResult sensor_query = Forge_GetPhysicsBody3DSensorContacts(0, 0, 0, FORGE_CONTACT3D_ACTIVE, NULL, 0, &sensor_count);
    if ((sensor_query != FORGE_INVALID_HANDLE && sensor_query != FORGE_UNSUPPORTED) || sensor_count != 73) return 9;
    _Static_assert(sizeof(ForgePhysics3DDistanceJointDesc)==64, "Physics3D joint description ABI");
    _Static_assert(sizeof(ForgePhysics3DDistanceJointState)==64, "Physics3D joint state ABI");
    _Static_assert(offsetof(ForgePhysics3DDistanceJointDesc,anchor_first_x)==24, "Physics3D local anchors ABI");
    _Static_assert(offsetof(ForgePhysics3DDistanceJointState,current_length)==52, "Physics3D joint length ABI");
    ForgePhysics3DDistanceJointDesc joint_desc={0};
    joint_desc.struct_size=(uint32_t)sizeof(joint_desc);joint_desc.first_entity=1;joint_desc.second_entity=2;
    ForgePhysics3DJointHandle joint=99;
    ForgePhysics3DDistanceJointState joint_state={0};joint_state.struct_size=(uint32_t)sizeof(joint_state);joint_state.current_length=44;
    ForgeResult joint_create=Forge_CreatePhysicsDistanceJoint3D(0,0,&joint_desc,&joint);
    ForgeResult joint_read=Forge_GetPhysicsDistanceJoint3D(0,0,joint,&joint_state);
    ForgeResult joint_destroy=Forge_DestroyPhysicsJoint3D(0,0,joint);
    if ((joint_create!=FORGE_INVALID_HANDLE&&joint_create!=FORGE_UNSUPPORTED)||joint!=99||
        (joint_read!=FORGE_INVALID_HANDLE&&joint_read!=FORGE_UNSUPPORTED)||joint_state.current_length!=44||
        (joint_destroy!=FORGE_INVALID_HANDLE&&joint_destroy!=FORGE_UNSUPPORTED)) return 10;
    ForgeApiVersion version = {0};
    version.struct_size = (uint32_t)sizeof(version);
    if (Forge_GetApiVersion(&version) != FORGE_OK)
    {
        return 1;
    }

    if (version.abi_major != 1 || version.abi_minor != 30 ||
        version.engine_major != 0 || version.engine_minor != 1 || version.engine_patch != 0)
    {
        return 2;
    }

    if (Forge_GetApiVersion(NULL) != FORGE_INVALID_ARGUMENT)
    {
        return 3;
    }

    uint64_t required_bytes = 0;
    if (Forge_GetLastError(NULL, 0, &required_bytes) != FORGE_BUFFER_TOO_SMALL ||
        required_bytes <= 1 || required_bytes > 256)
    {
        return 4;
    }

    char error_text[256] = {0};
    if (Forge_GetLastError(error_text, sizeof(error_text), &required_bytes) != FORGE_OK ||
        strstr(error_text, "Forge_GetApiVersion") == NULL)
    {
        return 5;
    }

    ForgeUuid diagnostic_id = {{0}};
    if (Forge_GetDiagnosticId(&diagnostic_id) != FORGE_OK ||
        (diagnostic_id.bytes[6] >> 4) != 7 ||
        (diagnostic_id.bytes[8] >> 6) != 2)
    {
        return 6;
    }

    return 0;
}
