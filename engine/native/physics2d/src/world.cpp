#include "forge/physics2d/world.hpp"

#include <box2d/box2d.h>
#include <algorithm>
#include <atomic>
#include <cmath>
#include <limits>
#include <mutex>
#include <stdexcept>
#include <unordered_map>
#include <utility>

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
    for (const auto& box : body.boxes) {
        if (!valid(box)) return false;
        if (box.one_way && (box.sensor || body.motion != Motion::Static || body.boxes.size() != 1 ||
            body.angle != 0 || box.angle != 0)) return false;
    }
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
// Stable node addresses are assigned as shape user data. Callbacks read only pre-step state.
struct ContactState {
    BodyId id{};
    bool platform{};
    float top{};
    float bottom{};
    float vertical{};
    int bypass{};
};

// Positive Y points down in the editor. Only the upper face supports a descending body.
bool accepts(b2ShapeId a, b2ShapeId b, b2Vec2 normal) {
    const auto* first = static_cast<const ContactState*>(b2Shape_GetUserData(a));
    const auto* second = static_cast<const ContactState*>(b2Shape_GetUserData(b));
    if (!first || !second || (!first->platform && !second->platform)) return true;
    const auto& floor = first->platform ? *first : *second;
    const auto& rider = first->platform ? *second : *first;
    const float up = first->platform ? -normal.y : normal.y;
    return up > 0.6f && rider.bypass == 0 && rider.vertical >= -0.05f &&
        rider.bottom <= floor.top + 0.06f;
}

// Reject ordinary solver contacts from below.
void filter_contact(b2ShapeId a, b2ShapeId b, b2Manifold* manifold, void*) {
    if (!accepts(a, b, manifold->normal)) manifold->pointCount = 0;
}

// Apply the same rule to continuous time-of-impact tests.
bool filter_sweep(b2ShapeId a, b2ShapeId b, b2Pos, b2Vec2 normal, void*) {
    return accepts(a, b, normal);
}
} // namespace

struct World::Impl {
    b2WorldId world{};
    std::unordered_map<BodyId, b2BodyId> bodies;
    std::unordered_map<BodyId, ContactState> contacts;
    std::size_t platform_count{};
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
    b2World_SetPreSolveCallback(impl_->world, filter_contact, filter_sweep, nullptr);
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
    // A cached contact would skip pre-solve when a resting rider requests a drop.
    if (description.boxes.front().one_way) definition.enableContactRecycling = false;
    const auto body = b2CreateBody(impl_->world, &definition);
    if (!b2Body_IsValid(body)) return 0;
    try {
        auto& contact = impl_->contacts[id];
        const auto& first = description.boxes.front();
        contact.id = id;
        contact.platform = first.one_way;
        contact.top = description.position.y + first.center.y - first.half_extent.y;
        for (const auto& box : description.boxes) {
            auto shape = b2DefaultShapeDef();
            shape.density = box.density;
            shape.material.friction = box.friction;
            shape.material.restitution = box.restitution;
            shape.filter.categoryBits = std::uint64_t{1} << box.layer;
            shape.filter.maskBits = box.mask;
            shape.isSensor = box.sensor;
            // Box2D requires opt-in on both sensor and visitor shapes for its overlap list.
            shape.enableSensorEvents = true;
            shape.userData = &contact;
            shape.enablePreSolveEvents = box.one_way;
            const auto polygon = b2MakeOffsetBox(box.half_extent.x, box.half_extent.y,
                {box.center.x, box.center.y}, b2MakeRot(box.angle));
            if (!b2Shape_IsValid(b2CreatePolygonShape(body, &shape, &polygon))) {
                b2DestroyBody(body);
                impl_->contacts.erase(id);
                return 0;
            }
        }
        impl_->bodies.emplace(id, body);
        if (contact.platform) ++impl_->platform_count;
    } catch (...) {
        b2DestroyBody(body);
        impl_->contacts.erase(id);
        throw;
    }
    return id;
}

bool World::destroy(BodyId id) {
    std::lock_guard lock(backend_mutex);
    const auto it = impl_->bodies.find(id);
    if (it == impl_->bodies.end()) return false;
    b2DestroyBody(it->second);
    if (impl_->contacts.at(id).platform) --impl_->platform_count;
    impl_->contacts.erase(id);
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

// Box2D's touching pairs may include speculative contacts; this is not an overlap query.
ContactSnapshot World::contacting(BodyId id) const {
    std::lock_guard lock(backend_mutex);
    const auto it = impl_->bodies.find(id);
    if (it == impl_->bodies.end()) return {ContactStatus::InvalidBody, {}};
    const int capacity = b2Body_GetContactCapacity(it->second);
    if (capacity < 0) return {ContactStatus::BackendError, {}};
    if (static_cast<std::size_t>(capacity) > max_contact_pairs)
        return {ContactStatus::ResourceExhausted, {}};
    if (capacity == 0) return {ContactStatus::Success, {}};
    std::vector<b2ContactData> raw(static_cast<std::size_t>(capacity));
    const int count = b2Body_GetContactData(it->second, raw.data(), capacity);
    if (count < 0 || count > capacity) return {ContactStatus::BackendError, {}};
    std::vector<BodyId> result;
    result.reserve(static_cast<std::size_t>(count));
    for (int i = 0; i < count; ++i) {
        const auto& pair = raw[static_cast<std::size_t>(i)];
        // A pre-solve callback may suppress the manifold (e.g. pass-through platform).
        if (pair.manifold.pointCount == 0) continue;
        if (!b2Shape_IsValid(pair.shapeIdA) || !b2Shape_IsValid(pair.shapeIdB))
            return {ContactStatus::BackendError, {}};
        if (b2Shape_IsSensor(pair.shapeIdA) || b2Shape_IsSensor(pair.shapeIdB)) continue;
        const auto* a = static_cast<const ContactState*>(b2Shape_GetUserData(pair.shapeIdA));
        const auto* b = static_cast<const ContactState*>(b2Shape_GetUserData(pair.shapeIdB));
        if (!a || !b || (a->id != id && b->id != id))
            return {ContactStatus::BackendError, {}};
        const auto other = a->id == id ? b->id : a->id;
        if (other == id || !impl_->bodies.contains(other))
            return {ContactStatus::BackendError, {}};
        result.push_back(other);
    }
    std::sort(result.begin(), result.end());
    result.erase(std::unique(result.begin(), result.end()), result.end());
    return {ContactStatus::Success, std::move(result)};
}

// Read exact solver-maintained sensor data; no scan of unrelated bodies or AABB approximation.
ContactSnapshot World::overlapping(BodyId sensor) const {
    std::lock_guard lock(backend_mutex);
    const auto it = impl_->bodies.find(sensor);
    if (it == impl_->bodies.end()) return {ContactStatus::InvalidBody, {}};
    const int shape_count = b2Body_GetShapeCount(it->second);
    if (shape_count <= 0 || static_cast<std::size_t>(shape_count) > max_shapes)
        return {ContactStatus::BackendError, {}};
    std::vector<b2ShapeId> shapes(static_cast<std::size_t>(shape_count));
    if (b2Body_GetShapes(it->second, shapes.data(), shape_count) != shape_count)
        return {ContactStatus::BackendError, {}};
    std::vector<BodyId> result;
    std::vector<b2ShapeId> raw;
    std::size_t remaining = max_contact_pairs;
    bool has_sensor = false;
    for (const auto shape : shapes) {
        if (!b2Shape_IsValid(shape)) return {ContactStatus::BackendError, {}};
        if (!b2Shape_IsSensor(shape)) continue;
        has_sensor = true;
        const int capacity = b2Shape_GetSensorCapacity(shape);
        if (capacity < 0) return {ContactStatus::BackendError, {}};
        if (static_cast<std::size_t>(capacity) > remaining)
            return {ContactStatus::ResourceExhausted, {}};
        remaining -= static_cast<std::size_t>(capacity);
        if (capacity == 0) continue;
        raw.resize(static_cast<std::size_t>(capacity));
        const int count = b2Shape_GetSensorData(shape, raw.data(), capacity);
        if (count < 0 || count > capacity) return {ContactStatus::BackendError, {}};
        for (int i = 0; i < count; ++i) {
            const auto visitor = raw[static_cast<std::size_t>(i)];
            // Box2D's previous-step snapshot may contain recently destroyed shapes.
            if (!b2Shape_IsValid(visitor) || b2Shape_IsSensor(visitor)) continue;
            const auto* state = static_cast<const ContactState*>(b2Shape_GetUserData(visitor));
            if (!state || state->id == sensor || !impl_->bodies.contains(state->id))
                return {ContactStatus::BackendError, {}};
            result.push_back(state->id);
        }
    }
    if (!has_sensor) return {ContactStatus::NotSensor, {}};
    std::sort(result.begin(), result.end());
    result.erase(std::unique(result.begin(), result.end()), result.end());
    return {ContactStatus::Success, std::move(result)};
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

// Wake only this rider and move it clear of the surface.
bool World::drop_through(BodyId id) {
    std::lock_guard lock(backend_mutex);
    const auto it = impl_->bodies.find(id);
    if (it == impl_->bodies.end() || b2Body_GetType(it->second) != b2_dynamicBody) return false;
    b2Body_SetAwake(it->second, true);
    impl_->contacts.at(id).bypass = 8;
    const auto velocity_now = b2Body_GetLinearVelocity(it->second);
    b2Body_SetLinearVelocity(it->second, {velocity_now.x, 2.0f});
    return true;
}

void World::step() {
    std::lock_guard lock(backend_mutex);
    if (impl_->platform_count != 0) {
        for (const auto& [id, body] : impl_->bodies) {
            if (b2Body_GetType(body) != b2_dynamicBody) continue;
            auto& data = impl_->contacts.at(id);
            data.bottom = b2Body_ComputeBounds(body).upperBound.y;
            data.vertical = b2Body_GetLinearVelocity(body).y;
        }
    }
    b2World_Step(impl_->world, 1.0f / 60.0f, 4);
    if (impl_->platform_count != 0) {
        for (auto& entry : impl_->contacts) if (entry.second.bypass > 0) --entry.second.bypass;
    }
}

} // namespace forge::physics2d
