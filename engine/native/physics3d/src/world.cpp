#include "forge/physics3d/world.hpp"

#include <Jolt/Jolt.h>
#include <Jolt/RegisterTypes.h>
#include <Jolt/Core/Factory.h>
#include <Jolt/Core/TempAllocator.h>
#include <Jolt/Core/JobSystemSingleThreaded.h>
#include <Jolt/Physics/PhysicsSystem.h>
#include <Jolt/Physics/Body/BodyCreationSettings.h>
#include <Jolt/Physics/Body/BodyFilter.h>
#include <Jolt/Physics/Body/BodyLock.h>
#include <Jolt/Physics/Constraints/DistanceConstraint.h>
#include <Jolt/Physics/Collision/CastResult.h>
#include <Jolt/Physics/Collision/ContactListener.h>
#include <Jolt/Physics/Collision/CollideShape.h>
#include <Jolt/Physics/Collision/RayCast.h>
#include <Jolt/Physics/Collision/ShapeCast.h>
#include <Jolt/Physics/Collision/CollisionCollectorImpl.h>
#include <Jolt/Physics/Collision/Shape/BoxShape.h>
#include <Jolt/Physics/Collision/Shape/SphereShape.h>
#include <Jolt/Physics/Collision/Shape/CylinderShape.h>
#include <Jolt/Physics/Collision/Shape/CapsuleShape.h>

#include <algorithm>
#include <array>
#include <bitset>
#include <atomic>
#include <cmath>
#include <cstdarg>
#include <cstdio>
#include <limits>
#include <stdexcept>
#include <unordered_map>

namespace forge::physics3d {
namespace {
constexpr JPH::BroadPhaseLayer static_broad{0}, dynamic_broad{1};
static_assert(std::numeric_limits<JPH::ObjectLayer>::max()>=0x0fffU,"Jolt ObjectLayer must fit category masks");
// Bit 0 preserves the static/dynamic broadphase partition; bits 1..3 category,
// bits 4..11 acceptance mask. Broadphase never creates a false-negative category rejection.
constexpr JPH::ObjectLayer make_layer(bool dynamic,std::uint32_t category,std::uint32_t mask) noexcept {
    return static_cast<JPH::ObjectLayer>((mask<<4)|(category<<1)|(dynamic?1U:0U));
}
constexpr bool valid_layer(JPH::ObjectLayer layer) noexcept {return layer<=0x0fffU;}
constexpr bool is_dynamic(JPH::ObjectLayer layer) noexcept {return (layer&1U)!=0;}
constexpr std::uint32_t category_bit(JPH::ObjectLayer layer) noexcept {return 1U<<((layer>>1)&7U);}
constexpr std::uint32_t accepted_bits(JPH::ObjectLayer layer) noexcept {return (layer>>4)&255U;}
constexpr bool category_match(JPH::ObjectLayer first,JPH::ObjectLayer second) noexcept {
    return valid_layer(first)&&valid_layer(second)&&(accepted_bits(first)&category_bit(second))!=0&&
        (accepted_bits(second)&category_bit(first))!=0;
}
constexpr bool query_motion(JPH::ObjectLayer layer,std::uint32_t mask) noexcept {
    return valid_layer(layer)&&(mask&(is_dynamic(layer)?2U:1U))!=0;
}

// Retain backend diagnostics without throwing across a Jolt callback.
void trace(const char* format, ...) noexcept {
    std::va_list args;
    va_start(args,format);
    std::vfprintf(stderr,format,args);
    va_end(args);
    std::fputc('\n',stderr);
}

// Jolt's global type registry is process-wide. The first World initializes it exactly once.
class Runtime final {
public:
    Runtime() {
        JPH::RegisterDefaultAllocator();
        JPH::Trace=trace;
        JPH::Factory::sInstance = new JPH::Factory();
        JPH::RegisterTypes();
    }
    ~Runtime() {
        JPH::UnregisterTypes();
        delete JPH::Factory::sInstance;
        JPH::Factory::sInstance = nullptr;
    }
    Runtime(const Runtime&) = delete;
    Runtime& operator=(const Runtime&) = delete;
};
void ensure_runtime() {
    static const Runtime runtime;
    (void)runtime;
}

// A static/dynamic pair filter, distinct worlds never share a broadphase or bodies.
class Layers final : public JPH::BroadPhaseLayerInterface {
public:
    JPH::uint GetNumBroadPhaseLayers() const override { return 2; }
    JPH::BroadPhaseLayer GetBroadPhaseLayer(JPH::ObjectLayer layer) const override {
        return is_dynamic(layer)?dynamic_broad:static_broad;
    }
#if defined(JPH_EXTERNAL_PROFILE) || defined(JPH_PROFILE_ENABLED)
    const char* GetBroadPhaseLayerName(JPH::BroadPhaseLayer layer) const override {
        return layer == static_broad ? "Static" : "Dynamic";
    }
#endif
};
class PairFilter final : public JPH::ObjectLayerPairFilter {
public:
    bool ShouldCollide(JPH::ObjectLayer first, JPH::ObjectLayer second) const override {
        return (is_dynamic(first)||is_dynamic(second))&&category_match(first,second);
    }
};
class BroadFilter final : public JPH::ObjectVsBroadPhaseLayerFilter {
public:
    bool ShouldCollide(JPH::ObjectLayer layer, JPH::BroadPhaseLayer broad) const override {
        return valid_layer(layer)&&(broad==static_broad||broad==dynamic_broad)&&
            (is_dynamic(layer)||broad==dynamic_broad);
    }
};

// One bit per possible live backend index, with symmetric rows. Fixed-size, no allocations or
// references to backend objects in callbacks. Indices are cleared when an ID is destroyed/reused.
struct ContactRows {
    std::array<std::bitset<max_bodies>,max_bodies> rows{};
    void clear() noexcept { for(auto& row:rows) row.reset(); }
    void erase(std::size_t index) noexcept {
        rows[index].reset();
        for(auto& row:rows) row.reset(index);
    }
    void mark(std::size_t a,std::size_t b) noexcept {
        rows[a].set(b); rows[b].set(a);
    }
};

// PhysicsSystem currently uses JobSystemSingleThreaded; callbacks therefore never race for rows.
// A future worker pool must replace this with an atomic/worker-local collection before enabling it.
class ContactObserver final : public JPH::ContactListener {
public:
    ContactRows observed;
    bool valid{true};
    void reset() noexcept { observed.clear(); valid=true; }
    void record(const JPH::Body& a,const JPH::Body& b) noexcept {
        const auto first=a.GetID().GetIndex(), second=b.GetID().GetIndex();
        if(first>=max_bodies||second>=max_bodies||first==second){valid=false;return;}
        observed.mark(first,second);
    }
    void OnContactAdded(const JPH::Body& a,const JPH::Body& b,const JPH::ContactManifold&,JPH::ContactSettings&) override { record(a,b); }
    void OnContactPersisted(const JPH::Body& a,const JPH::Body& b,const JPH::ContactManifold&,JPH::ContactSettings&) override { record(a,b); }
    // Removed is deliberately not dereferenced: Jolt may already have destroyed a body and also
    // removes cached manifolds when bodies sleep. Derive pair deltas only after successful Update.
};

// Use the upper half of the opaque ID space, disjoint from native Physics2D.
std::atomic<BodyId> next_id{BodyId{1}<<63};
// Do not wrap: zero is an explicit exhaustion/failure sentinel.
BodyId allocate_id() noexcept {
    auto id = next_id.load(std::memory_order_relaxed);
    while (id != std::numeric_limits<BodyId>::max()) {
        if (next_id.compare_exchange_weak(id,id+1,std::memory_order_relaxed)) return id;
    }
    return 0;
}

bool finite(Vec3 v) noexcept { return std::isfinite(v.x) && std::isfinite(v.y) && std::isfinite(v.z); }
bool bounded(Vec3 v, float limit) noexcept {
    return finite(v) && std::abs(v.x)<=limit && std::abs(v.y)<=limit && std::abs(v.z)<=limit;
}
bool positive_range(float v, float low, float high) noexcept { return v>=low && v<=high; }
bool normalized(Quaternion q) noexcept {
    const float squared=q.x*q.x+q.y*q.y+q.z*q.z+q.w*q.w;
    return std::isfinite(squared) && std::abs(squared-1.0f)<=0.001f;
}
bool valid(const BodyDescription& d) noexcept {
    if (d.motion!=MotionType::Static && d.motion!=MotionType::Dynamic) return false;
    if(d.collision_layer>7U||d.collision_mask>255U)return false;
    if(d.sensor&&d.motion!=MotionType::Static)return false;
    if (d.shape!=ShapeType::Box && d.shape!=ShapeType::Sphere && d.shape!=ShapeType::Cylinder && d.shape!=ShapeType::Capsule) return false;
    if (!bounded(d.position,100.0f) || !bounded(d.velocity,100.0f) || !normalized(d.rotation) ||
        !positive_range(d.density,0.1f,10000.0f) || !positive_range(d.friction,0.0f,1.0f) ||
        !positive_range(d.restitution,0.0f,1.0f) || !positive_range(d.gravity_factor,0.0f,4.0f)) return false;
    if (!bounded(d.angular_velocity,25.0f) || !positive_range(d.linear_damping,0,10) ||
        !positive_range(d.angular_damping,0,10)) return false;
    if ((d.rotation_locks&~7U)!=0 ||
        ((d.rotation_locks&1U)!=0 && d.angular_velocity.x!=0) ||
        ((d.rotation_locks&2U)!=0 && d.angular_velocity.y!=0) ||
        ((d.rotation_locks&4U)!=0 && d.angular_velocity.z!=0)) return false;
    if (d.motion==MotionType::Static && (d.rotation_locks!=0 || d.velocity!=Vec3{} || d.angular_velocity!=Vec3{} ||
        d.linear_damping!=0.05f || d.angular_damping!=0.05f)) return false;
    if (d.shape==ShapeType::Sphere) return positive_range(d.radius,0.025f,10.0f);
    if (d.shape==ShapeType::Cylinder || d.shape==ShapeType::Capsule) return positive_range(d.radius,0.025f,10.0f) &&
        positive_range(d.half_extent.y,0.025f,10.0f);
    return positive_range(d.half_extent.x,0.025f,10.0f) &&
        positive_range(d.half_extent.y,0.025f,10.0f) && positive_range(d.half_extent.z,0.025f,10.0f);
}
// Bound solver inputs; never silently turn an invalid spring into a rigid constraint.
bool valid(const DistanceJointDescription& d) noexcept {
    return d.first&&d.second&&d.first!=d.second&&bounded(d.anchor_first,100.0f)&&bounded(d.anchor_second,100.0f)&&
        positive_range(d.rest_length,0.025f,200.0f)&&
        ((d.hertz==0&&d.damping_ratio==0)||(positive_range(d.hertz,0.1f,30.0f)&&positive_range(d.damping_ratio,0,1)));
}
JPH::Vec3 vector(Vec3 v) noexcept { return {v.x,v.y,v.z}; }
JPH::RVec3 position(Vec3 v) noexcept { return {v.x,v.y,v.z}; }
JPH::Quat rotation(Quaternion q) noexcept { return JPH::Quat(q.x,q.y,q.z,q.w).Normalized(); }
Vec3 from_vector(JPH::Vec3Arg v) noexcept { return {v.GetX(),v.GetY(),v.GetZ()}; }
Vec3 from_position(JPH::RVec3Arg v) noexcept {
    return {static_cast<float>(v.GetX()),static_cast<float>(v.GetY()),static_cast<float>(v.GetZ())};
}
Quaternion from_rotation(JPH::QuatArg q) noexcept { return {q.GetX(),q.GetY(),q.GetZ(),q.GetW()}; }
} // namespace

struct World::Impl {
    // Layer/filter lifetimes exceed PhysicsSystem. The synchronous job system and reusable scratch
    // storage are sized for this body/contact budget; Jolt can fall back to heap rather than abort
    // on scratch exhaustion. Worker-pool scheduling is a later measured stage.
    Layers layers;
    PairFilter pair_filter;
    BroadFilter broad_filter;
    JPH::TempAllocatorImplWithMallocFallback temporary{8U*1024U*1024U};
    JPH::JobSystemSingleThreaded jobs{JPH::cMaxPhysicsJobs};
    ContactObserver contact_observer; // must outlive PhysicsSystem
    ContactRows active_contacts,began_contacts,ended_contacts;
    JPH::PhysicsSystem system;
    struct Entry { JPH::BodyID backend; MotionType motion; bool sensor; };
    std::unordered_map<BodyId,Entry> bodies;
    struct JointEntry { JPH::Ref<JPH::TwoBodyConstraint> backend; DistanceJointDescription description; };
    std::unordered_map<JointId,JointEntry> joints;
    std::uint64_t ticks{};
    bool healthy{true};

    explicit Impl(Vec3 gravity) {
        system.Init(static_cast<JPH::uint>(max_bodies),0,16384,16384,layers,broad_filter,pair_filter);
        system.SetGravity(vector(gravity));
        system.SetContactListener(&contact_observer);
        bodies.reserve(max_bodies);
        joints.reserve(max_distance_joints);
    }
    ~Impl() {
        system.SetContactListener(nullptr);
        // Constraints retain solver body pointers. Release them before destroying any bodies.
        for (const auto& pair:joints) system.RemoveConstraint(pair.second.backend);
        joints.clear();
        auto& api=system.GetBodyInterface();
        for (const auto& pair:bodies) {
            api.RemoveBody(pair.second.backend);
            api.DestroyBody(pair.second.backend);
        }
    }

    // Wake the surviving dynamic body before removing a constraint, including when a body dies.
    void remove_joint(std::unordered_map<JointId,JointEntry>::iterator it) {
        if(healthy)system.GetBodyInterface().ActivateConstraint(it->second.backend);
        system.RemoveConstraint(it->second.backend);
        joints.erase(it);
    }

    // Forget a structural removal immediately. No transition may refer to a dead/reused backend slot.
    void forget_contacts(JPH::BodyID backend) noexcept {
        const auto index=backend.GetIndex();
        if(index>=max_bodies)return;
        active_contacts.erase(index); began_contacts.erase(index); ended_contacts.erase(index);
        contact_observer.observed.erase(index);
    }

    // Only successful physics ticks publish state. Keep the last confirmed pair when both bodies
    // are inactive (static bodies never become active); unlike the raw Jolt contact cache, sleep
    // does not generate an exit. While awake, callbacks re-establish or end it on the next solve.
    // These are solver pairs, not continuous geometric overlap or user callbacks inside Jolt.
    bool publish_contacts() noexcept {
        if(!contact_observer.valid)return false;
        std::bitset<max_bodies> live,inactive;
        const auto& api=system.GetBodyInterface();
        for(const auto& [id,entry]:bodies) {
            (void)id;
            const auto index=entry.backend.GetIndex();
            if(index>=max_bodies||live.test(index))return false;
            live.set(index);
            if(!api.IsActive(entry.backend))inactive.set(index);
        }
        for(std::size_t i=0;i<max_bodies;++i) {
            auto next=live.test(i)?contact_observer.observed.rows[i]&live:std::bitset<max_bodies>{};
            if(inactive.test(i))next|=active_contacts.rows[i]&inactive;
            began_contacts.rows[i]=next&~active_contacts.rows[i];
            ended_contacts.rows[i]=active_contacts.rows[i]&~next;
            active_contacts.rows[i]=next;
        }
        return true;
    }

    // Snapshot one live solver body without exposing backend handles.
    BodyState read(const Entry& entry) const {
        const auto& api=system.GetBodyInterface();
        JPH::RVec3 p;
        JPH::Quat q;
        api.GetPositionAndRotation(entry.backend,p,q);
        return {entry.motion,from_position(p),from_rotation(q),
            from_vector(api.GetLinearVelocity(entry.backend)),from_vector(api.GetAngularVelocity(entry.backend))};
    }
    static bool valid_state(const BodyState& state) noexcept {
        return finite(state.position) && normalized(state.rotation) && finite(state.velocity) &&
            finite(state.angular_velocity);
    }
};

World::World(Vec3 gravity) {
    if (!bounded(gravity,100.0f)) throw std::invalid_argument("Invalid 3D gravity");
    ensure_runtime();
    impl_=std::make_unique<Impl>(gravity);
}
World::~World()=default;

BodyId World::create(const BodyDescription& description) {
    if (!impl_->healthy || impl_->bodies.size()>=max_bodies || !valid(description)) return 0;
    JPH::RefConst<JPH::Shape> shape;
    if (description.shape==ShapeType::Box) {
        const auto half=description.half_extent;
        const float convex=std::min({0.05f,half.x*0.25f,half.y*0.25f,half.z*0.25f});
        JPH::BoxShapeSettings settings(vector(half),convex);
        settings.mDensity=description.density;
        auto created=settings.Create();
        if (created.HasError()) return 0;
        shape=created.Get();
    } else if (description.shape==ShapeType::Cylinder) {
        // Fit the convex margin inside the authored Y half-height and XZ radius.
        const float convex=std::min({0.05f,description.radius*0.25f,description.half_extent.y*0.25f});
        JPH::CylinderShapeSettings settings(description.half_extent.y,description.radius,convex);
        settings.mDensity=description.density;
        auto created=settings.Create();
        if (created.HasError()) return 0;
        shape=created.Get();
    } else if (description.shape==ShapeType::Capsule) {
        // Jolt expects the half-length between spherical cap centres, not the total half-height.
        JPH::CapsuleShapeSettings settings(description.half_extent.y,description.radius);
        settings.mDensity=description.density;
        auto created=settings.Create();
        if (created.HasError()) return 0;
        shape=created.Get();
    } else {
        JPH::SphereShapeSettings settings(description.radius);
        settings.mDensity=description.density;
        auto created=settings.Create();
        if (created.HasError()) return 0;
        shape=created.Get();
    }
    const bool dynamic=description.motion==MotionType::Dynamic;
    JPH::BodyCreationSettings settings(shape,position(description.position),rotation(description.rotation),
        dynamic?JPH::EMotionType::Dynamic:JPH::EMotionType::Static,make_layer(dynamic,description.collision_layer,description.collision_mask));
    settings.mIsSensor=description.sensor;
    settings.mFriction=description.friction;
    settings.mRestitution=description.restitution;
    settings.mGravityFactor=description.gravity_factor;
    settings.mLinearVelocity=vector(description.velocity);
    settings.mAngularVelocity=vector(description.angular_velocity);
    settings.mLinearDamping=description.linear_damping;
    settings.mAngularDamping=description.angular_damping;
    // Jolt constrains the solver itself in world coordinates, not only the displayed pose.
    if (description.rotation_locks&1U) settings.mAllowedDOFs&=~JPH::EAllowedDOFs::RotationX;
    if (description.rotation_locks&2U) settings.mAllowedDOFs&=~JPH::EAllowedDOFs::RotationY;
    if (description.rotation_locks&4U) settings.mAllowedDOFs&=~JPH::EAllowedDOFs::RotationZ;
    settings.mMotionQuality=dynamic?JPH::EMotionQuality::LinearCast:JPH::EMotionQuality::Discrete;
    auto& api=impl_->system.GetBodyInterface();
    const auto id=allocate_id();
    if (id==0) return 0;
    const auto backend=api.CreateAndAddBody(settings,dynamic?JPH::EActivation::Activate:JPH::EActivation::DontActivate);
    if (backend.IsInvalid()) return 0;
    impl_->forget_contacts(backend);
    try {
        impl_->bodies.emplace(id,Impl::Entry{backend,description.motion,description.sensor});
    } catch (...) {
        api.RemoveBody(backend);
        api.DestroyBody(backend);
        return 0;
    }
    return id;
}
bool World::destroy(BodyId id) {
    const auto entry=impl_->bodies.find(id);
    if (entry==impl_->bodies.end()) return false;
    auto& api=impl_->system.GetBodyInterface();
    for (auto it=impl_->joints.begin();it!=impl_->joints.end();) {
        const auto& d=it->second.description;
        if(d.first==id||d.second==id) {auto dead=it++;impl_->remove_joint(dead);}
        else ++it;
    }
    impl_->forget_contacts(entry->second.backend);
    api.RemoveBody(entry->second.backend);
    api.DestroyBody(entry->second.backend);
    impl_->bodies.erase(entry);
    return true;
}
std::optional<BodyState> World::state(BodyId id) const {
    const auto entry=impl_->bodies.find(id);
    if (!impl_->healthy || entry==impl_->bodies.end()) return std::nullopt;
    const auto result=impl_->read(entry->second);
    if (!Impl::valid_state(result)) return std::nullopt;
    return result;
}
std::size_t World::body_count() const noexcept { return impl_->bodies.size(); }
std::uint64_t World::tick() const noexcept { return impl_->ticks; }
bool World::set_velocity(BodyId id, Vec3 velocity) {
    const auto entry=impl_->bodies.find(id);
    if (!impl_->healthy || entry==impl_->bodies.end() || entry->second.motion!=MotionType::Dynamic ||
        !bounded(velocity,100.0f)) return false;
    impl_->system.GetBodyInterface().SetLinearVelocity(entry->second.backend,vector(velocity));
    return true;
}
bool World::apply_impulse(BodyId id, Vec3 impulse) {
    const auto entry=impl_->bodies.find(id);
    if (!impl_->healthy || entry==impl_->bodies.end() || entry->second.motion!=MotionType::Dynamic ||
        !bounded(impulse,10000.0f)) return false;
    impl_->system.GetBodyInterface().AddImpulse(entry->second.backend,vector(impulse));
    return true;
}
// World-space angular commands preserve the solver-owned position and ECS synchronization.
bool World::set_angular_velocity(BodyId id, Vec3 radians_per_second) {
    const auto entry=impl_->bodies.find(id);
    if (!impl_->healthy || entry==impl_->bodies.end() || entry->second.motion!=MotionType::Dynamic ||
        !bounded(radians_per_second,25.0f)) return false;
    impl_->system.GetBodyInterface().SetAngularVelocity(entry->second.backend,vector(radians_per_second));
    return true;
}
bool World::apply_angular_impulse(BodyId id, Vec3 impulse) {
    const auto entry=impl_->bodies.find(id);
    if (!impl_->healthy || entry==impl_->bodies.end() || entry->second.motion!=MotionType::Dynamic ||
        !bounded(impulse,10000.0f)) return false;
    impl_->system.GetBodyInterface().AddAngularImpulse(entry->second.backend,vector(impulse));
    return true;
}
// Inspect exact live Jolt geometry, not render bounds or pre-step ECS transforms.
bool World::query_segment(const SegmentQuery& query, SegmentHit& out) const {
    if (!impl_->healthy || !bounded(query.start,1000.0f) || !bounded(query.end,1000.0f) ||
        query.mask==0 || (query.mask&~3U)!=0) return false;
    const auto direction=vector(query.end)-vector(query.start);
    if (direction.LengthSq()<1e-8f) return false;
    JPH::BodyID ignore;
    if (query.ignore) {
        const auto entry=impl_->bodies.find(query.ignore);
        if (entry==impl_->bodies.end()) return false;
        ignore=entry->second.backend;
    }
    class LayerFilter final : public JPH::ObjectLayerFilter {
    public:
        explicit LayerFilter(std::uint32_t bits):mask(bits) {}
        bool ShouldCollide(JPH::ObjectLayer layer) const override {
            return query_motion(layer,mask);
        }
    private:
        std::uint32_t mask;
    } layers(query.mask);
    const JPH::IgnoreSingleBodyFilter ignored(ignore);
    const JPH::RRayCast ray(position(query.start),direction);
    JPH::RayCastSettings settings;
    settings.mTreatConvexAsSolid=true;
    JPH::AllHitCollisionCollector<JPH::CastRayCollector> collector;
    collector.mHits.reserve(max_bodies);
    impl_->system.GetNarrowPhaseQuery().CastRay(ray,settings,collector,{},layers,ignored);
    SegmentHit result{0,1.0f,query.end,{}};
    const JPH::RayCastResult* best=nullptr;
    for (const auto& hit:collector.mHits) {
        if (!std::isfinite(hit.mFraction) || hit.mFraction<0 || hit.mFraction>1) continue;
        const auto entry=std::find_if(impl_->bodies.begin(),impl_->bodies.end(),
            [&hit](const auto& item) { return item.second.backend==hit.mBodyID; });
        if (entry==impl_->bodies.end()) return false;
        if (entry->second.sensor) continue; // existing solid ray queries do not hit triggers
        if (!best || hit.mFraction<result.fraction ||
            (hit.mFraction==result.fraction && entry->first<result.body)) {
            best=&hit;
            result.body=entry->first;
            result.fraction=hit.mFraction;
        }
    }
    if (best) {
        const auto point=ray.GetPointOnRay(result.fraction);
        result.point=from_position(point);
        // A start-inside hit has no unique surface normal; explicitly publish zero.
        if (result.fraction>0) {
            JPH::BodyLockRead lock(impl_->system.GetBodyLockInterface(),best->mBodyID);
            if (!lock.Succeeded()) return false;
            result.normal=from_vector(lock.GetBody().GetWorldSpaceSurfaceNormal(best->mSubShapeID2,point));
            if (!finite(result.normal)) return false;
        }
    }
    out=result;
    return true;
}
// Sweep the source collider, not a ray at its centre or a visual bounding box.
bool World::query_ground(const GroundQuery& query, GroundHit& out) const {
    if (!impl_->healthy || !positive_range(query.distance,.005f,2.0f) ||
        !positive_range(query.min_normal_y,.05f,1.0f) || query.mask==0 || (query.mask&~3U)!=0) return false;
    const auto source=impl_->bodies.find(query.source);
    if (source==impl_->bodies.end()||source->second.sensor) return false;
    const auto& api=impl_->system.GetBodyInterface();
    const auto shape=api.GetShape(source->second.backend);
    if (!shape) return false;
    const auto start=api.GetCenterOfMassTransform(source->second.backend);
    const auto origin=start.GetTranslation();
    const JPH::RShapeCast cast(shape.GetPtr(),JPH::Vec3::sOne(),start,{0,-query.distance,0});
    class LayerFilter final : public JPH::ObjectLayerFilter {
    public:
        LayerFilter(std::uint32_t bits,JPH::ObjectLayer source):mask(bits),origin_layer(source) {}
        bool ShouldCollide(JPH::ObjectLayer layer) const override {
            return query_motion(layer,mask)&&category_match(origin_layer,layer);
        }
    private:
        std::uint32_t mask;
        JPH::ObjectLayer origin_layer;
    } layers(query.mask,api.GetObjectLayer(source->second.backend));
    const JPH::IgnoreSingleBodyFilter ignored(source->second.backend);
    JPH::ShapeCastSettings settings;
    settings.mUseShrunkenShapeAndConvexRadius=true;
    settings.mReturnDeepestPoint=true; // existing ground contact can be reported at fraction zero
    JPH::AllHitCollisionCollector<JPH::CastShapeCollector> collector;
    collector.mHits.reserve(max_bodies);
    impl_->system.GetNarrowPhaseQuery().CastShape(cast,settings,origin,collector,{},layers,ignored);
    GroundHit result;
    for (const auto& hit:collector.mHits) {
        if (!std::isfinite(hit.mFraction) || hit.mFraction<0 || hit.mFraction>1) continue;
        // The penetration axis points from cast shape to counterpart. Negate it for ground normal.
        const auto axis=hit.mPenetrationAxis;
        if (!std::isfinite(axis.LengthSq()) || axis.LengthSq()<1e-12f) continue;
        const auto normal=from_vector(-axis.Normalized());
        if (!finite(normal) || normal.y<query.min_normal_y) continue;
        const auto entry=std::find_if(impl_->bodies.begin(),impl_->bodies.end(),
            [&hit](const auto& item){return item.second.backend==hit.mBodyID2;});
        if (entry==impl_->bodies.end() || entry==source) return false;
        if (entry->second.sensor) continue; // a trigger must never act as walkable support
        const auto point=from_position(origin+hit.mContactPointOn2);
        if (!finite(point)) return false;
        if (!result.body || hit.mFraction<result.fraction ||
            (hit.mFraction==result.fraction && entry->first<result.body))
            result={entry->first,hit.mFraction,point,normal};
    }
    out=result;
    return true;
}
// Inspect exact Jolt solids through the narrow phase; no temporary body or step is created.
bool World::query_sphere_overlap(const SphereOverlapQuery& query, std::vector<BodyId>& out) const {
    if (!impl_->healthy || !bounded(query.center,1000.0f) ||
        !positive_range(query.radius,0.025f,100.0f) || query.mask==0 || (query.mask&~3U)!=0) return false;
    JPH::BodyID ignore;
    if (query.ignore) {
        const auto entry=impl_->bodies.find(query.ignore);
        if (entry==impl_->bodies.end()) return false;
        ignore=entry->second.backend;
    }
    class LayerFilter final : public JPH::ObjectLayerFilter {
    public:
        explicit LayerFilter(std::uint32_t bits):mask(bits) {}
        bool ShouldCollide(JPH::ObjectLayer layer) const override {
            return query_motion(layer,mask);
        }
    private:
        std::uint32_t mask;
    } layers(query.mask);
    const JPH::IgnoreSingleBodyFilter ignored(ignore);
    const JPH::SphereShape sphere(query.radius);
    JPH::CollideShapeSettings settings;
    JPH::AllHitCollisionCollector<JPH::CollideShapeCollector> collector;
    collector.mHits.reserve(max_bodies);
    const auto center=position(query.center);
    impl_->system.GetNarrowPhaseQuery().CollideShape(&sphere,JPH::Vec3::sOne(),
        JPH::RMat44::sTranslation(center),settings,center,collector,{},layers,ignored);
    std::vector<BodyId> result;
    result.reserve(std::min<std::size_t>(collector.mHits.size(),max_bodies));
    for (const auto& hit:collector.mHits) {
        if (!std::isfinite(hit.mPenetrationDepth)) return false;
        if (hit.mPenetrationDepth<0) continue;
        const auto entry=std::find_if(impl_->bodies.begin(),impl_->bodies.end(),
            [&hit](const auto& item){return item.second.backend==hit.mBodyID2;});
        if (entry==impl_->bodies.end()) return false;
        if (!entry->second.sensor) result.push_back(entry->first);
    }
    std::sort(result.begin(),result.end());
    result.erase(std::unique(result.begin(),result.end()),result.end());
    if (result.size()>max_bodies) return false;
    out=std::move(result);
    return true;
}
// Read the backend's completed contact cache for this body, without stepping or waking sleeping bodies.
bool World::last_step_contacts(BodyId id, std::vector<BodyId>& out) const {
    if (!impl_->healthy) return false;
    const auto source=impl_->bodies.find(id);
    if (source==impl_->bodies.end()) return false;
    std::vector<BodyId> result;
    if (impl_->ticks!=0&&!source->second.sensor) {
        result.reserve(impl_->bodies.size()-1);
        for (const auto& [other,entry]:impl_->bodies) {
            if (other==id||entry.sensor||(source->second.motion==MotionType::Static && entry.motion==MotionType::Static)) continue;
            if (impl_->system.WereBodiesInContact(source->second.backend,entry.backend)) result.push_back(other);
        }
        std::sort(result.begin(),result.end());
    }
    out=std::move(result);
    return true;
}
// The snapshots are read-only and repeatable throughout a tick; invalid sources/modes leave out untouched.
bool World::contacts(BodyId id,ContactSet set,std::vector<BodyId>& out) const {
    return pair_snapshot(id,set,false,out);
}
bool World::sensor_contacts(BodyId id,ContactSet set,std::vector<BodyId>& out) const {
    return pair_snapshot(id,set,true,out);
}
bool World::pair_snapshot(BodyId id,ContactSet set,bool sensor_pairs,std::vector<BodyId>& out) const {
    if(!impl_->healthy)return false;
    const auto source=impl_->bodies.find(id);
    if(source==impl_->bodies.end())return false;
    const ContactRows* rows=nullptr;
    switch(set) {
        case ContactSet::Active: rows=&impl_->active_contacts;break;
        case ContactSet::Began: rows=&impl_->began_contacts;break;
        case ContactSet::Ended: rows=&impl_->ended_contacts;break;
        default:return false;
    }
    const auto index=source->second.backend.GetIndex();
    if(index>=max_bodies)return false;
    std::vector<BodyId> result;
    result.reserve(rows->rows[index].count());
    for(const auto& [other,entry]:impl_->bodies)
        if(other!=id&&(source->second.sensor||entry.sensor)==sensor_pairs&&rows->rows[index].test(entry.backend.GetIndex()))result.push_back(other);
    std::sort(result.begin(),result.end());
    out=std::move(result);
    return true;
}

// Construct the solver-owned constraint only after all public inputs and both lifetimes validate.
JointId World::create_distance_joint(const DistanceJointDescription& description) {
    if(!impl_->healthy||impl_->joints.size()>=max_distance_joints||!valid(description))return 0;
    const auto first=impl_->bodies.find(description.first),second=impl_->bodies.find(description.second);
    if(first==impl_->bodies.end()||second==impl_->bodies.end()||first->second.sensor||second->second.sensor||
        (first->second.motion==MotionType::Static&&second->second.motion==MotionType::Static))return 0;
    JPH::DistanceConstraintSettings settings;
    settings.mSpace=JPH::EConstraintSpace::LocalToBodyCOM;
    settings.mPoint1=position(description.anchor_first);settings.mPoint2=position(description.anchor_second);
    settings.mMinDistance=settings.mMaxDistance=description.rest_length;
    settings.mLimitsSpringSettings=JPH::SpringSettings(JPH::ESpringMode::FrequencyAndDamping,description.hertz,description.damping_ratio);
    const auto id=allocate_id();
    if(!id)return 0;
    auto& api=impl_->system.GetBodyInterface();
    JPH::Ref<JPH::TwoBodyConstraint> constraint=api.CreateConstraint(&settings,first->second.backend,second->second.backend);
    if(!constraint.GetPtr())return 0;
    try {
        impl_->joints.emplace(id,Impl::JointEntry{constraint,description});
    } catch(...) {return 0;}
    try {
        impl_->system.AddConstraint(constraint);
    } catch(...) {
        // Registration can fail allocating the manager slot; release our detached record.
        impl_->joints.erase(id);
        return 0;
    }
    api.ActivateConstraint(constraint);
    return id;
}
bool World::destroy_joint(JointId id) {
    const auto it=impl_->joints.find(id);
    if(!impl_->healthy||it==impl_->joints.end())return false;
    impl_->remove_joint(it);
    return true;
}
// Read actual transformed anchors from the solved bodies, not the initial authored poses.
std::optional<DistanceJointState> World::distance_joint_state(JointId id) const {
    const auto it=impl_->joints.find(id);
    if(!impl_->healthy||it==impl_->joints.end())return std::nullopt;
    const auto& d=it->second.description;
    const auto& api=impl_->system.GetBodyInterface();
    const auto& first=impl_->bodies.at(d.first);const auto& second=impl_->bodies.at(d.second);
    const auto a=api.GetCenterOfMassPosition(first.backend)+api.GetRotation(first.backend)*vector(d.anchor_first);
    const auto b=api.GetCenterOfMassPosition(second.backend)+api.GetRotation(second.backend)*vector(d.anchor_second);
    const auto length=static_cast<float>((b-a).Length());
    const auto world_first=from_position(a),world_second=from_position(b);
    if(!finite(world_first)||!finite(world_second)||!std::isfinite(length))return std::nullopt;
    return DistanceJointState{d.first,d.second,world_first,world_second,d.rest_length,length,d.hertz,d.damping_ratio};
}
std::size_t World::distance_joint_count() const noexcept {return impl_->joints.size();}

bool World::step() {
    if (!impl_->healthy || impl_->ticks==std::numeric_limits<std::uint64_t>::max()) return false;
    impl_->contact_observer.reset();
    const auto result=impl_->system.Update(fixed_delta,1,&impl_->temporary,&impl_->jobs);
    if (result!=JPH::EPhysicsUpdateError::None ||
        std::any_of(impl_->bodies.begin(),impl_->bodies.end(),[this](const auto& pair) {
            return !Impl::valid_state(impl_->read(pair.second));
        }) || !impl_->publish_contacts()) {
        impl_->healthy=false;
        return false;
    }
    ++impl_->ticks;
    return true;
}
} // namespace forge::physics3d
