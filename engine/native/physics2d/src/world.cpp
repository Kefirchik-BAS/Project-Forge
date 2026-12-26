#include "forge/physics2d/world.hpp"

#include <box2d/box2d.h>
#include <algorithm>
#include <atomic>
#include <array>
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

// Validate the numerical domain even for disabled spring settings.
bool valid(const DistanceJointDescription& joint) {
    return joint.first != 0 && joint.second != 0 && joint.first != joint.second &&
        bounded(joint.anchor_first, 1000.0f) && bounded(joint.anchor_second, 1000.0f) &&
        bounded(joint.rest_length, 1000.0f) && joint.rest_length >= 0.02f &&
        bounded(joint.hertz, 30.0f) && joint.hertz >= (joint.spring ? 0.1f : 0.0f) &&
        bounded(joint.damping_ratio, 1.0f) && joint.damping_ratio >= 0.0f;
}

// Reserve monotonically increasing IDs without ever wrapping to a reused ID.
BodyId allocate_id() {
    auto id = next_id.load(std::memory_order_relaxed);
    // Reserve the upper half for Physics3D so opaque joint handles cannot alias across backends.
    while (id < (BodyId{1}<<63)) {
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

// Collect a bounded nearest hit. Traverse all candidates in the segment (no early clipping)
// so equally distant bodies are resolved independently of Box2D's tree traversal order.
struct RayContext {
    const RayQuery& query;
    std::optional<RayHit> hit;
    std::uint64_t shape_key{};
    std::size_t candidates{};
    RayStatus status{RayStatus::Success};
};

float observe_ray(b2ShapeId shape, b2Pos point, b2Vec2 normal, float fraction, void* opaque) noexcept {
    auto& context = *static_cast<RayContext*>(opaque);
    if (++context.candidates > max_ray_candidates) {
        context.status = RayStatus::ResourceExhausted;
        return 0;
    }
    if (!b2Shape_IsValid(shape)) {
        context.status = RayStatus::BackendError;
        return 0;
    }
    if (!context.query.include_sensors && b2Shape_IsSensor(shape)) return -1;
    const auto* state = static_cast<const ContactState*>(b2Shape_GetUserData(shape));
    if (!state || state->id == 0) {
        context.status = RayStatus::BackendError;
        return 0;
    }
    if (state->id == context.query.ignore) return -1;
    // The segment origin is excluded; initial overlap is not an implicit containment query.
    if (fraction == 0) return -1;
    const Vec2 p{static_cast<float>(point.x), static_cast<float>(point.y)};
    if (!std::isfinite(fraction) || fraction < 0 || fraction > 1 ||
        !bounded(p, coordinate_limit + 1) || !bounded(Vec2{normal.x, normal.y}, 1.001f)) {
        context.status = RayStatus::BackendError;
        return 0;
    }
    const auto key = b2StoreShapeId(shape);
    if (!context.hit || fraction < context.hit->fraction ||
        (fraction == context.hit->fraction && (state->id < context.hit->body ||
            (state->id == context.hit->body && key < context.shape_key)))) {
        context.hit = RayHit{state->id, p, {normal.x, normal.y}, fraction};
        context.shape_key = key;
    }
    return 1;
}

// Fixed scratch storage keeps the backend callback allocation-free, even for compound shapes.
struct AreaContext {
    const AreaQuery& query;
    std::array<BodyId, max_area_candidates> bodies{};
    std::size_t count{};
    std::size_t candidates{};
    AreaStatus status{AreaStatus::Success};
};

bool observe_area(b2ShapeId shape, void* opaque) noexcept {
    auto& context = *static_cast<AreaContext*>(opaque);
    if (context.status != AreaStatus::Success) return false;
    if (++context.candidates > max_area_candidates) {
        context.status = AreaStatus::ResourceExhausted;
        return false;
    }
    if (!b2Shape_IsValid(shape)) {
        context.status = AreaStatus::BackendError;
        return false;
    }
    if (!context.query.include_sensors && b2Shape_IsSensor(shape)) return true;
    const auto* state = static_cast<const ContactState*>(b2Shape_GetUserData(shape));
    if (!state || state->id == 0) {
        context.status = AreaStatus::BackendError;
        return false;
    }
    if (state->id != context.query.ignore) context.bodies[context.count++] = state->id;
    return true;
}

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
    struct JointRecord { b2JointId handle{}; DistanceJointDescription description{}; };
    std::unordered_map<JointId, JointRecord> joints;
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
    // Box2D destroys attached native joints automatically. Retire our handles first.
    std::erase_if(impl_->joints, [id](const auto& entry) {
        const auto& d = entry.second.description;
        return d.first == id || d.second == id;
    });
    b2DestroyBody(it->second);
    if (impl_->contacts.at(id).platform) --impl_->platform_count;
    impl_->contacts.erase(id);
    impl_->bodies.erase(it);
    return true;
}

JointId World::create_distance_joint(const DistanceJointDescription& description) {
    std::lock_guard lock(backend_mutex);
    if (!valid(description) || impl_->joints.size() >= max_distance_joints) return 0;
    const auto first = impl_->bodies.find(description.first);
    const auto second = impl_->bodies.find(description.second);
    if (first == impl_->bodies.end() || second == impl_->bodies.end() ||
        (b2Body_GetType(first->second) != b2_dynamicBody && b2Body_GetType(second->second) != b2_dynamicBody)) return 0;
    const auto id = allocate_id();
    if (id == 0) return 0;
    auto definition = b2DefaultDistanceJointDef();
    definition.base.bodyIdA = first->second;
    definition.base.bodyIdB = second->second;
    definition.base.localFrameA.p = {description.anchor_first.x, description.anchor_first.y};
    definition.base.localFrameB.p = {description.anchor_second.x, description.anchor_second.y};
    definition.base.collideConnected = description.collide_connected;
    definition.length = description.rest_length;
    definition.enableSpring = description.spring;
    definition.hertz = description.hertz;
    definition.dampingRatio = description.damping_ratio;
    const auto joint = b2CreateDistanceJoint(impl_->world, &definition);
    if (!b2Joint_IsValid(joint)) return 0;
    try {
        impl_->joints.emplace(id, Impl::JointRecord{joint, description});
    } catch (...) {
        b2DestroyJoint(joint);
        throw;
    }
    return id;
}

std::size_t World::distance_joint_count() const {
    std::lock_guard lock(backend_mutex);
    return impl_->joints.size();
}

bool World::destroy_joint(JointId id) {
    std::lock_guard lock(backend_mutex);
    const auto it = impl_->joints.find(id);
    if (it == impl_->joints.end()) return false;
    const bool live = b2Joint_IsValid(it->second.handle);
    if (live) b2DestroyJoint(it->second.handle);
    impl_->joints.erase(it);
    return live;
}

std::optional<DistanceJointState> World::distance_joint_state(JointId id) const {
    std::lock_guard lock(backend_mutex);
    const auto it = impl_->joints.find(id);
    if (it == impl_->joints.end() || !b2Joint_IsValid(it->second.handle)) return std::nullopt;
    const auto& record = it->second;
    const float current = b2DistanceJoint_GetCurrentLength(record.handle);
    if (!std::isfinite(current) || current < 0) return std::nullopt;
    return DistanceJointState{record.description.first, record.description.second,
        record.description.rest_length, current, record.description.spring, record.description.collide_connected};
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

// Read-only geometry from the live backend; no mutation or ECS approximation.
RaySnapshot World::raycast(const RayQuery& query) const {
    std::lock_guard lock(backend_mutex);
    const Vec2 translation{query.end.x - query.start.x, query.end.y - query.start.y};
    if (!bounded(query.start, coordinate_limit) || !bounded(query.end, coordinate_limit) ||
        std::hypot(translation.x, translation.y) < 0.0001f || query.layer >= 8 ||
        (query.ignore != 0 && !impl_->bodies.contains(query.ignore)))
        return {RayStatus::InvalidArgument, {}};
    if (query.mask == 0) return {RayStatus::Success, {}};
    RayContext context{query, {}, 0, 0, RayStatus::Success};
    b2QueryFilter filter = b2DefaultQueryFilter();
    filter.categoryBits = std::uint64_t{1} << query.layer;
    filter.maskBits = query.mask;
    b2World_CastRay(impl_->world, {query.start.x, query.start.y}, {translation.x, translation.y},
        filter, observe_ray, &context);
    if (context.status != RayStatus::Success) return {context.status, {}};
    if (context.hit && !impl_->bodies.contains(context.hit->body)) return {RayStatus::BackendError, {}};
    return {RayStatus::Success, context.hit};
}

// Box2D's narrow-phase shape overlap tests the oriented rectangle, not its bounding box.
AreaSnapshot World::overlap_area(const AreaQuery& query) const {
    std::lock_guard lock(backend_mutex);
    if (!bounded(query.center, coordinate_limit) || !bounded(query.half_extent, 1000.0f) ||
        query.half_extent.x < .01f || query.half_extent.y < .01f ||
        !bounded(query.angle, 100.0f) || query.layer >= 8 ||
        (query.ignore != 0 && !impl_->bodies.contains(query.ignore)))
        return {AreaStatus::InvalidArgument, {}};
    if (query.mask == 0) return {AreaStatus::Success, {}};
    // Keep vertices relative to the center for precision even far from the origin.
    const auto x = query.half_extent.x;
    const auto y = query.half_extent.y;
    const auto c = std::cos(query.angle);
    const auto s = std::sin(query.angle);
    const auto rotate = [&](float px, float py) { return b2Vec2{c * px - s * py, s * px + c * py}; };
    const b2Vec2 corners[]{rotate(-x, -y), rotate(x, -y), rotate(x, y), rotate(-x, y)};
    const auto proxy = b2MakeProxy(corners, 4, 0);
    b2QueryFilter filter = b2DefaultQueryFilter();
    filter.categoryBits = std::uint64_t{1} << query.layer;
    filter.maskBits = query.mask;
    AreaContext context{query};
    b2World_OverlapShape(impl_->world, {query.center.x, query.center.y}, &proxy,
        filter, observe_area, &context);
    if (context.status != AreaStatus::Success) return {context.status, {}};
    const auto end = context.bodies.begin() + context.count;
    std::sort(context.bodies.begin(), end);
    const auto last = std::unique(context.bodies.begin(), end);
    for (auto item = context.bodies.begin(); item != last; ++item)
        if (!impl_->bodies.contains(*item)) return {AreaStatus::BackendError, {}};
    return {AreaStatus::Success, std::vector<BodyId>(context.bodies.begin(), last)};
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

// Angular commands require an unlocked, inertial dynamic body.
bool World::angular_velocity(BodyId id, float value) {
    std::lock_guard lock(backend_mutex);
    const auto it = impl_->bodies.find(id);
    if (it == impl_->bodies.end() || !bounded(value, max_rate)) return false;
    const auto body = it->second;
    if (b2Body_GetType(body) != b2_dynamicBody || b2Body_GetMotionLocks(body).angularZ
        || b2Body_GetRotationalInertia(body) <= 0.0f) return false;
    b2Body_SetAngularVelocity(body, value);
    return true;
}

bool World::angular_impulse(BodyId id, float value) {
    std::lock_guard lock(backend_mutex);
    const auto it = impl_->bodies.find(id);
    if (it == impl_->bodies.end() || !bounded(value, max_rate)) return false;
    const auto body = it->second;
    if (b2Body_GetType(body) != b2_dynamicBody || b2Body_GetMotionLocks(body).angularZ) return false;
    const auto inertia = b2Body_GetRotationalInertia(body);
    if (inertia <= 0.0f) return false;
    // Reject excessive resulting speed before changing the solver (including tiny bodies).
    const auto result = static_cast<double>(b2Body_GetAngularVelocity(body))
        + static_cast<double>(value) / inertia;
    if (!std::isfinite(result) || std::abs(result) > max_rate) return false;
    b2Body_ApplyAngularImpulse(body, value, true);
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
