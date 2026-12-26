#pragma once

#include <cstddef>
#include <cstdint>
#include <memory>
#include <optional>
#include <vector>

namespace forge::physics3d {

using BodyId = std::uint64_t;
using JointId = std::uint64_t;
inline constexpr std::size_t max_bodies = 256;
inline constexpr std::size_t max_distance_joints = 512;
inline constexpr float fixed_delta = 1.0f / 60.0f;

// Metres, seconds, kilograms. Rotations use a normalized XYZW quaternion in a Y-up frame.
struct Vec3 {
    float x{}, y{}, z{};
    bool operator==(const Vec3&) const = default;
};
struct Quaternion {
    float x{}, y{}, z{}, w{1.0f};
    bool operator==(const Quaternion&) const = default;
};
enum class MotionType { Static, Dynamic };
enum class ShapeType { Box, Sphere, Cylinder, Capsule };
// Persistent solver-pair state and non-consuming transitions of the latest completed tick.
enum class ContactSet { Active, Began, Ended };

struct BodyDescription {
    MotionType motion{MotionType::Static};
    ShapeType shape{ShapeType::Box};
    Vec3 half_extent{0.5f,0.5f,0.5f}; // cylinder: Y half-height; capsule: Y half-length between cap centres
    float radius{0.5f};
    Vec3 position{};
    Quaternion rotation{};
    Vec3 velocity{};
    float density{1000.0f};
    float friction{0.5f};
    float restitution{};
    float gravity_factor{1.0f};
    Vec3 angular_velocity{}; // radians/s
    float linear_damping{0.05f};
    float angular_damping{0.05f};
    std::uint32_t rotation_locks{}; // bit 0/1/2 locks world angular X/Y/Z; translation stays free
    std::uint32_t collision_layer{}; // one category index, 0..7
    std::uint32_t collision_mask{255}; // mutually accepted category bits, 0..255
    bool sensor{}; // static trigger volume, non-solid; no response or ground support
};

struct BodyState {
    MotionType motion{};
    Vec3 position{};
    Quaternion rotation{};
    Vec3 velocity{};
    Vec3 angular_velocity{};
};

// Finite segment in world metres. Filter bits: 1 static, 2 dynamic; optional owned body to ignore.
struct SegmentQuery {
    Vec3 start{}, end{};
    std::uint32_t mask{3};
    BodyId ignore{};
};
struct SegmentHit {
    BodyId body{};
    float fraction{1};
    Vec3 point{};
    Vec3 normal{}; // zero when starting inside a solid or when no hit
};

// Downward sweep of a live attached convex collider, automatically excluding that body.
// A support normal must have world Y >= min_normal_y. Distances are in metres.
struct GroundQuery {
    BodyId source{};
    float distance{0.1f}, min_normal_y{0.5f};
    std::uint32_t mask{3};
};
struct GroundHit {
    BodyId body{};
    float fraction{1};
    Vec3 point{}, normal{}; // actual counterpart point and upward-facing unit normal
};

// Sphere overlap in scene metres. Same static/dynamic mask and optional owned ignored body.
struct SphereOverlapQuery {
    Vec3 center{};
    float radius{0.5f};
    std::uint32_t mask{3};
    BodyId ignore{};
};

// Fixed distance between two body-local centre-of-mass anchors in metres. A positive
// frequency enables a damped spring; zero frequency and damping are a rigid constraint.
// The bodies retain their existing collision filter, with no joint-specific collision override.
struct DistanceJointDescription {
    BodyId first{}, second{};
    Vec3 anchor_first{}, anchor_second{};
    float rest_length{1.0f};
    float hertz{}, damping_ratio{};
};
struct DistanceJointState {
    BodyId first{}, second{};
    Vec3 world_anchor_first{}, world_anchor_second{};
    float rest_length{}, current_length{}, hertz{}, damping_ratio{};
};

// Independent owner-thread world. No Jolt types cross this boundary.
// IDs are process-unique, nonzero and never reused. Invalid, foreign and stale IDs are rejected.
class World final {
public:
    explicit World(Vec3 gravity = {0.0f,-9.81f,0.0f});
    ~World();
    World(const World&) = delete;
    World& operator=(const World&) = delete;

    [[nodiscard]] BodyId create(const BodyDescription& description);
    bool destroy(BodyId id);
    [[nodiscard]] std::optional<BodyState> state(BodyId id) const;
    [[nodiscard]] std::size_t body_count() const noexcept;
    [[nodiscard]] std::uint64_t tick() const noexcept;
    // Dynamic bodies only. Rotation locks are set at creation; teleports and character motion follow later.
    bool set_velocity(BodyId id, Vec3 velocity);
    bool apply_impulse(BodyId id, Vec3 impulse);
    bool set_angular_velocity(BodyId id, Vec3 radians_per_second);
    bool apply_angular_impulse(BodyId id, Vec3 impulse);
    // Read-only nearest solid segment contact, excluding sensors; tie breaks by body ID. No hit is success.
    // On invalid input or backend failure the caller-owned output is unchanged.
    bool query_segment(const SegmentQuery& query, SegmentHit& out) const;
    // Read-only nearest solid walkable support via the body's actual shape; sensors never support.
    bool query_ground(const GroundQuery& query, GroundHit& out) const;
    // Sorted unique IDs of live solids intersecting the sphere; empty is successful.
    // Read-only geometric overlap, including sleeping bodies; not a solver contact event.
    // On invalid input or backend failure the caller-owned output is unchanged.
    bool query_sphere_overlap(const SphereOverlapQuery& query, std::vector<BodyId>& out) const;
    // Sorted unique live counterparts that Jolt recorded in its last completed solve.
    // Before the first step, or for inactive pairs, the successful snapshot can be empty.
    // This is a solver snapshot, not geometric overlap or persistent enter/exit state.
    // Invalid/stale/foreign body or backend failure leaves the output unchanged.
    bool last_step_contacts(BodyId id, std::vector<BodyId>& out) const;
    // Sorted unique live solid solver partners. The last confirmed pair is retained while both participants
    // are inactive; wake and a successful solve determine separation. Structural destruction purges
    // all sets immediately without publishing a stale counterpart. Empty before first step.
    bool contacts(BodyId id, ContactSet set, std::vector<BodyId>& out) const;
    // Separate non-solid sensor/dynamic pairs; same tick and sleep semantics as contacts.
    // Any live source can query its sensor partners; static solids have none.
    bool sensor_contacts(BodyId id, ContactSet set, std::vector<BodyId>& out) const;
    // Owned, distinct solid bodies; at least one dynamic. Invalid, stale or foreign IDs fail.
    // The joint is removed before either body is destroyed. Creation/removal wakes dynamic bodies.
    [[nodiscard]] JointId create_distance_joint(const DistanceJointDescription& description);
    bool destroy_joint(JointId id);
    [[nodiscard]] std::optional<DistanceJointState> distance_joint_state(JointId id) const;
    [[nodiscard]] std::size_t distance_joint_count() const noexcept;
    // Exactly one 1/60 s solve. A backend failure is sticky: no further states or mutations are published.
    bool step();

private:
    // Shared symmetric pair cache, separated by the immutable body sensor flag.
    bool pair_snapshot(BodyId id, ContactSet set, bool sensor_pairs, std::vector<BodyId>& out) const;
    struct Impl;
    std::unique_ptr<Impl> impl_;
};

} // namespace forge::physics3d
