#pragma once

#include <cstddef>
#include <cstdint>
#include <memory>
#include <optional>

namespace forge::physics3d {

using BodyId = std::uint64_t;
inline constexpr std::size_t max_bodies = 256;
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
enum class ShapeType { Box, Sphere };

struct BodyDescription {
    MotionType motion{MotionType::Static};
    ShapeType shape{ShapeType::Box};
    Vec3 half_extent{0.5f,0.5f,0.5f};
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
};

struct BodyState {
    MotionType motion{};
    Vec3 position{};
    Quaternion rotation{};
    Vec3 velocity{};
    Vec3 angular_velocity{};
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
    // Dynamic bodies only. Teleport, character motion and constraints follow later.
    bool set_velocity(BodyId id, Vec3 velocity);
    bool apply_impulse(BodyId id, Vec3 impulse);
    bool set_angular_velocity(BodyId id, Vec3 radians_per_second);
    bool apply_angular_impulse(BodyId id, Vec3 impulse);
    // Exactly one 1/60 s solve. A backend failure is sticky: no further states or mutations are published.
    bool step();

private:
    struct Impl;
    std::unique_ptr<Impl> impl_;
};

} // namespace forge::physics3d
