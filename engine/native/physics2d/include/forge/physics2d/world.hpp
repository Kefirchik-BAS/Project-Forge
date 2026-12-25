#pragma once

#include <cstddef>
#include <cstdint>
#include <memory>
#include <optional>
#include <vector>

namespace forge::physics2d {

struct Vec2 { float x{}; float y{}; };
using BodyId = std::uint64_t;
using JointId = std::uint64_t;
enum class Motion { Static, Kinematic, Dynamic };

// Metres, seconds, kilograms and radians; geometry is local to the body.
struct Box {
    Vec2 center{};
    Vec2 half_extent{0.5f, 0.5f};
    float angle{};
    float density{1.0f};
    float friction{0.3f};
    float restitution{};
    std::uint8_t layer{};
    std::uint8_t mask{255};
    bool sensor{};
    bool one_way{};
};

struct BodyDescription {
    Motion motion{Motion::Static};
    Vec2 position{};
    Vec2 velocity{};
    float angle{};
    float angular_velocity{};
    float gravity_scale{1.0f};
    float linear_damping{};
    float angular_damping{};
    bool fixed_rotation{};
    std::vector<Box> boxes;
};

// Bounded snapshot of the solver's solid contact pairs, deduplicated by BodyId.
inline constexpr std::size_t max_contact_pairs = 4096;
enum class ContactStatus { Success, InvalidBody, ResourceExhausted, BackendError, NotSensor };
struct ContactSnapshot {
    ContactStatus status{};
    std::vector<BodyId> bodies;
};

// A finite line-segment query, in solver metres, with reciprocal layer/mask filtering.
struct RayQuery {
    Vec2 start{};
    Vec2 end{};
    std::uint8_t layer{};
    std::uint8_t mask{255};
    bool include_sensors{};
    BodyId ignore{};
};
struct RayHit {
    BodyId body{};
    Vec2 point{};
    Vec2 normal{};
    float fraction{};
};
enum class RayStatus { Success, InvalidArgument, ResourceExhausted, BackendError };
struct RaySnapshot {
    RayStatus status{};
    std::optional<RayHit> hit;
};
inline constexpr std::size_t max_ray_candidates = 4096;

// Geometric oriented rectangle in solver metres/radians, with reciprocal shape filtering.
struct AreaQuery {
    Vec2 center{};
    Vec2 half_extent{0.5f, 0.5f};
    float angle{};
    std::uint8_t layer{};
    std::uint8_t mask{255};
    bool include_sensors{};
    BodyId ignore{};
};
enum class AreaStatus { Success, InvalidArgument, ResourceExhausted, BackendError };
struct AreaSnapshot {
    AreaStatus status{};
    std::vector<BodyId> bodies;
};
inline constexpr std::size_t max_area_candidates = 4096;

// Local anchors in metres relative to each body origin (not center of mass).
// Rigid distance or damped spring; no motors, limits or break events in this slice.
struct DistanceJointDescription {
    BodyId first{};
    BodyId second{};
    Vec2 anchor_first{};
    Vec2 anchor_second{};
    float rest_length{1.0f};
    bool spring{};
    float hertz{4.0f};
    float damping_ratio{0.7f};
    bool collide_connected{};
};
struct DistanceJointState {
    BodyId first{};
    BodyId second{};
    float rest_length{};
    float current_length{};
    bool spring{};
    bool collide_connected{};
};
inline constexpr std::size_t max_distance_joints = 4096;

struct BodyState {
    Vec2 position{};
    Vec2 velocity{};
    float angle{};
    float angular_velocity{};
    float mass{};
};

// Owner-thread only. Independent lifetime; no Box2D types escape this boundary.
// IDs are process-unique and never recycled; zero denotes invalid input.
class World final {
public:
    explicit World(Vec2 gravity = {0.0f, -9.81f});
    ~World();
    World(const World&) = delete;
    World& operator=(const World&) = delete;

    [[nodiscard]] BodyId create(const BodyDescription& description);
    bool destroy(BodyId id);
    [[nodiscard]] std::optional<BodyState> state(BodyId id) const;
    // Read solver contacts at the last completed step (including speculative contacts).
    // Sensors are excluded; returned body IDs are unique and sorted.
    [[nodiscard]] ContactSnapshot contacting(BodyId id) const;
    // Read the latest completed sensor overlaps with non-sensor shapes only, deduplicated and sorted.
    [[nodiscard]] ContactSnapshot overlapping(BodyId sensor) const;
    // Closest positive-fraction geometric surface hit in the current world, independent of solid contacts.
    [[nodiscard]] RaySnapshot raycast(const RayQuery& query) const;
    // Query live geometry without advancing the solver. Unique body IDs sorted ascending.
    [[nodiscard]] AreaSnapshot overlap_area(const AreaQuery& query) const;
    // Creates a distance constraint between live bodies in this world; at least one must be dynamic.
    [[nodiscard]] JointId create_distance_joint(const DistanceJointDescription& description);
    // Number of live distance constraints, bounded by max_distance_joints.
    [[nodiscard]] std::size_t distance_joint_count() const;
    // Removes a joint explicitly. Destroying either body also invalidates the joint immediately.
    bool destroy_joint(JointId id);
    // Returns a live, independent solver snapshot; stale/foreign IDs are unavailable.
    [[nodiscard]] std::optional<DistanceJointState> distance_joint_state(JointId id) const;
    // Ignore one-way supports briefly, without affecting other bodies.
    bool drop_through(BodyId id);
    bool impulse(BodyId id, Vec2 impulse);
    // Set velocity for a dynamic or kinematic body at a safe point.
    bool velocity(BodyId id, Vec2 velocity);
    // Set angular speed (rad/s) on a free-rotating dynamic body, without changing its pose.
    bool angular_velocity(BodyId id, float radians_per_second);
    // Apply angular impulse (kg*m^2/s) without changing the linear velocity.
    bool angular_impulse(BodyId id, float impulse);
    // Advance precisely one 60 Hz simulation tick, with four solver substeps.
    void step();

private:
    struct Impl;
    std::unique_ptr<Impl> impl_;
};

} // namespace forge::physics2d
