#include "forge/physics2d/world.hpp"

#include <box2d/box2d.h>
#include <atomic>
#include <cmath>
#include <limits>
#include <mutex>
#include <stdexcept>
#include <unordered_map>

namespace forge::physics2d {
namespace {
constexpr float coordinate_limit = 100000.0f;
constexpr float max_rate = 10000.0f;
constexpr std::size_t max_bodies = 65536;
constexpr std::size_t max_shapes = 4096;
std::atomic<BodyId> next_id{1};
// The experimental backend serializes its global world pool and all operations.
std::mutex backend_mutex;

// Reject non-finite and out-of-domain values before calling the backend.
bool bounded(float value, float limit) {
    return std::isfinite(value) && std::abs(value) <= limit;
}
bool bounded(Vec2 value, float limit) {
    return bounded(value.x, limit) && bounded(value.y, limit);
}
bool valid(const Box& box) {
    return bounded(box.center, coordinate_limit)
        && bounded(box.half_extent, 1000.0f)
        && box.half_extent.x >= 0.01f && box.half_extent.y >= 0.01f
        && bounded(box.angle, 100.0f) && bounded(box.density, 1000.0f)
        && box.density >= 0.01f && bounded(box.friction, 10.0f)
        && box.friction >= 0 && bounded(box.restitution, 1.0f)
        && box.restitution >= 0 && box.layer < 8;
}
bool valid(const BodyDescription& body) {
    if (body.motion != Motion::Static && body.motion != Motion::Kinematic
        && body.motion != Motion::Dynamic) return false;
    if (!bounded(body.position, coordinate_limit) || !bounded(body.velocity, max_rate)
        || !bounded(body.angle, 100.0f) || !bounded(body.angular_velocity, max_rate)
        || !bounded(body.gravity_scale, 100.0f) || !bounded(body.linear_damping, 100.0f)
        || body.linear_damping < 0 || !bounded(body.angular_damping, 100.0f)
        || body.angular_damping < 0 || body.boxes.empty() || body.boxes.size() > max_shapes) return false;
    for (const auto& box : body.boxes) if (!valid(box)) return false;
    return true;
}

// Reserve monotonically increasing IDs without ever wrapping to a reused ID.
BodyId allocate_id() {
    auto id = next_id.load(std::memory_order_relaxed);
    while (id != std::numeric_limits<BodyId>::max()) {
        if (next_id.compare_exchange_weak(id, id + 1, std::memory_order_relaxed)) return id;
    }
    return 0;
}
b2BodyType native_motion(Motion motion) {
    switch (motion) {
        case Motion::Static: return b2_staticBody;
        case Motion::Kinematic: return b2_kinematicBody;
        case Motion::Dynamic: return b2_dynamicBody;
    }
    return b2_staticBody;
}
} // namespace

struct World::Impl {
    b2WorldId world{};
    std::unordered_map<BodyId, b2BodyId> bodies;
    // The native world owns all bodies and shapes.
    ~Impl() { std::lock_guard lock(backend_mutex); if (b2World_IsValid(world)) b2DestroyWorld(world); }
};

World::World(Vec2 gravity) : impl_(std::make_unique<Impl>()) {
    if (!bounded(gravity, max_rate)) throw std::invalid_argument("Invalid 2D gravity");
    std::lock_guard lock(backend_mutex);
    auto definition = b2DefaultWorldDef();
    definition.gravity = {gravity.x, gravity.y};
    definition.workerCount = 1;
    impl_->world = b2CreateWorld(&definition);
    if (!b2World_IsValid(impl_->world)) throw std::runtime_error("Cannot create 2D world");
}

World::~World() = default;

BodyId World::create(const BodyDescription& description) {
    std::lock_guard lock(backend_mutex);
    if (!valid(description) || impl_->bodies.size() >= max_bodies) return 0;
    const auto id = allocate_id();
    if (id == 0) return 0;
    auto definition = b2DefaultBodyDef();
    definition.type = native_motion(description.motion);
    definition.position = {description.position.x, description.position.y};
    definition.rotation = b2MakeRot(description.angle);
    definition.linearVelocity = {description.velocity.x, description.velocity.y};
    definition.angularVelocity = description.angular_velocity;
    definition.gravityScale = description.gravity_scale;
    definition.linearDamping = description.linear_damping;
    definition.angularDamping = description.angular_damping;
    definition.motionLocks.angularZ = description.fixed_rotation;
    const auto body = b2CreateBody(impl_->world, &definition);
    if (!b2Body_IsValid(body)) return 0;
    try {
        for (const auto& box : description.boxes) {
            auto shape = b2DefaultShapeDef();
            shape.density = box.density;
            shape.material.friction = box.friction;
            shape.material.restitution = box.restitution;
            shape.filter.categoryBits = std::uint64_t{1} << box.layer;
            shape.filter.maskBits = box.mask;
            shape.isSensor = box.sensor;
            const auto polygon = b2MakeOffsetBox(box.half_extent.x, box.half_extent.y,
                {box.center.x, box.center.y}, b2MakeRot(box.angle));
            if (!b2Shape_IsValid(b2CreatePolygonShape(body, &shape, &polygon))) {
                b2DestroyBody(body);
                return 0;
            }
        }
        impl_->bodies.emplace(id, body);
    } catch (...) {
        b2DestroyBody(body);
        throw;
    }
    return id;
}

bool World::destroy(BodyId id) {
    std::lock_guard lock(backend_mutex);
    const auto it = impl_->bodies.find(id);
    if (it == impl_->bodies.end()) return false;
    b2DestroyBody(it->second);
    impl_->bodies.erase(it);
    return true;
}

std::optional<BodyState> World::state(BodyId id) const {
    std::lock_guard lock(backend_mutex);
    const auto it = impl_->bodies.find(id);
    if (it == impl_->bodies.end()) return std::nullopt;
    const auto body = it->second;
    const auto position = b2Body_GetPosition(body);
    const auto velocity = b2Body_GetLinearVelocity(body);
    return BodyState{{position.x, position.y}, {velocity.x, velocity.y},
        b2Rot_GetAngle(b2Body_GetRotation(body)), b2Body_GetAngularVelocity(body),
        b2Body_GetMass(body)};
}

bool World::impulse(BodyId id, Vec2 value) {
    std::lock_guard lock(backend_mutex);
    const auto it = impl_->bodies.find(id);
    if (it == impl_->bodies.end() || !bounded(value, max_rate)
        || b2Body_GetType(it->second) != b2_dynamicBody) return false;
    b2Body_ApplyLinearImpulseToCenter(it->second, {value.x, value.y}, true);
    return true;
}

bool World::velocity(BodyId id, Vec2 value) {
    std::lock_guard lock(backend_mutex);
    const auto it = impl_->bodies.find(id);
    if (it == impl_->bodies.end() || !bounded(value, max_rate)
        || b2Body_GetType(it->second) == b2_staticBody) return false;
    b2Body_SetLinearVelocity(it->second, {value.x, value.y});
    return true;
}

void World::step() {
    std::lock_guard lock(backend_mutex);
    b2World_Step(impl_->world, 1.0f / 60.0f, 4);
}

} // namespace forge::physics2d
