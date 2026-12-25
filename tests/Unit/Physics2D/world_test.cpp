#include "forge/physics2d/world.hpp"

#include <cmath>
#include <cstdlib>
#include <iostream>
#include <limits>
#include <stdexcept>

using namespace forge::physics2d;

namespace {
// Keep checks active in Release configurations.
void require(bool result, const char* message) {
    if (!result) { std::cerr << message << '\n'; std::exit(1); }
}
bool near(float actual, float expected, float tolerance = 0.05f) {
    return std::abs(actual - expected) < tolerance;
}
BodyDescription box(Motion motion, Vec2 position, Vec2 extent) {
    BodyDescription d;
    d.motion = motion;
    d.position = position;
    d.boxes.push_back(Box{});
    d.boxes.front().half_extent = extent;
    return d;
}
void advance(World& world, int ticks) {
    for (int i = 0; i < ticks; ++i) world.step();
}
// Real angular motion: a one-kilogram unit square has inertia 1/6 kg*m^2.
void angular_contract() {
    World world({0, 0}), other({0, 0});
    auto free = box(Motion::Dynamic, {0, 0}, {.5f, .5f});
    const auto id = world.create(free);
    free.position = {5, 0};
    free.fixed_rotation = true;
    const auto locked = world.create(free);
    const auto fixed = world.create(box(Motion::Static, {10, 0}, {.5f, .5f}));
    const auto kinematic = world.create(box(Motion::Kinematic, {15, 0}, {.5f, .5f}));
    const auto tiny = world.create(box(Motion::Dynamic, {20, 0}, {.01f, .01f}));
    require(id && locked && fixed && kinematic && tiny, "angular fixtures");
    require(world.angular_velocity(id, 1) && near(world.state(id)->angular_velocity, 1)
        && near(world.state(id)->angle, 0), "angular velocity sets live state without a step");
    require(world.angular_impulse(id, 0.5f) && near(world.state(id)->angular_velocity, 4)
        && near(world.state(id)->velocity.x, 0) && near(world.state(id)->velocity.y, 0), "inertia-dependent impulse");
    for (auto invalid : {locked, fixed, kinematic}) {
        require(!world.angular_velocity(invalid, 2) && !world.angular_impulse(invalid, 0.5f),
            "no angular commands on locked, static or kinematic bodies");
    }
    require(!world.angular_velocity(id, std::numeric_limits<float>::quiet_NaN())
        && !world.angular_impulse(id, std::numeric_limits<float>::infinity())
        && !world.angular_velocity(id, 10001) && !world.angular_impulse(tiny, 100)
        && near(world.state(id)->angular_velocity, 4), "reject invalid or excessive angular values atomically");
    require(!other.angular_velocity(id, 1) && !other.angular_impulse(id, 1), "foreign body isolation");
    advance(world, 15);
    require(near(world.state(id)->angle, 1) && near(world.state(id)->position.x, 0)
        && near(world.state(id)->position.y, 0), "rotate on fixed steps without translation");
    require(world.angular_velocity(id, 0), "stop angular motion");
    const auto stopped = world.state(id)->angle;
    advance(world, 15);
    require(near(world.state(id)->angle, stopped) && near(world.state(id)->angular_velocity, 0),
        "angular stop persists");
    require(world.destroy(id) && !world.angular_velocity(id, 1) && !world.angular_impulse(id, 1),
        "stale body rejected");
}

// Inspect real solver snapshots, not ECS bounds or sensor overlap.
void contact_contract() {
    World world;
    const auto floor = world.create(box(Motion::Static, {0, -0.5f}, {20, 0.5f}));
    auto compound = box(Motion::Dynamic, {0, 3}, {0.5f, 0.5f});
    compound.fixed_rotation = true;
    compound.boxes.front().center = {-0.5f, 0};
    compound.boxes.push_back(compound.boxes.front());
    compound.boxes.back().center = {0.5f, 0};
    const auto rider = world.create(compound);
    auto sensor = box(Motion::Static, {0, 0.5f}, {2, 1});
    sensor.boxes.front().sensor = true;
    const auto trigger = world.create(sensor);
    require(floor && rider && trigger, "contact fixtures");
    require(world.contacting(rider).status == ContactStatus::Success &&
        world.contacting(rider).bodies.empty(), "no contacts before step");
    advance(world, 180);
    const auto snapshot = world.contacting(rider);
    require(snapshot.status == ContactStatus::Success &&
        snapshot.bodies == std::vector<BodyId>{floor}, "compound duplicates and sensor excluded");
    require(world.contacting(floor).bodies == std::vector<BodyId>{rider}, "reciprocal contact");
    require(world.contacting(trigger).bodies.empty(), "sensor has no solid contacts");
    World other;
    require(other.contacting(rider).status == ContactStatus::InvalidBody, "contact world isolation");
    require(world.destroy(floor) && world.contacting(floor).status == ContactStatus::InvalidBody &&
        world.contacting(rider).bodies.empty(), "destroyed contact disappears");
    require(snapshot.bodies == std::vector<BodyId>{floor}, "snapshot owns immutable copy");
    // Two distinct supports under a compound body: order is by stable ID, not backend traversal.
    World supports;
    const auto right = supports.create(box(Motion::Static, {0.5f, -0.5f}, {0.5f, 0.5f}));
    const auto left = supports.create(box(Motion::Static, {-0.5f, -0.5f}, {0.5f, 0.5f}));
    auto ignored = box(Motion::Static, {0, 0}, {2, 1});
    ignored.boxes.front().mask = 0;
    require(supports.create(ignored) != 0, "filtered support");
    const auto pair = supports.create(compound);
    advance(supports, 180);
    require(supports.contacting(pair).bodies == std::vector<BodyId>{right, left}, "unique sorted, filtered contacts");

}
// Exact sensor overlaps, filtered visitors, compound deduplication and destruction before next tick.
void sensor_contract() {
    World world({0, 0});
    auto zone = box(Motion::Static, {0, 0}, {1.5f, 1.5f});
    zone.boxes.front().sensor = true;
    zone.boxes.front().center = {-0.2f, 0};
    zone.boxes.push_back(zone.boxes.front());
    zone.boxes.back().center = {0.2f, 0};
    const auto sensor = world.create(zone);
    const auto fixed = world.create(box(Motion::Static, {0, 1}, {0.2f, 0.2f}));
    auto compound = box(Motion::Dynamic, {-3, 0}, {0.2f, 0.2f});
    compound.gravity_scale = 0;
    compound.velocity = {2, 0};
    compound.boxes.front().center = {-0.15f, 0};
    compound.boxes.push_back(compound.boxes.front());
    compound.boxes.back().center = {0.15f, 0};
    const auto visitor = world.create(compound);
    auto filtered = box(Motion::Static, {0, -1}, {0.2f, 0.2f});
    filtered.boxes.front().mask = 0;
    require(sensor && fixed && visitor && world.create(filtered) && world.create(zone), "sensor fixtures");
    require(world.overlapping(sensor).status == ContactStatus::Success &&
        world.overlapping(sensor).bodies.empty(), "sensor before fixed step");
    require(world.overlapping(visitor).status == ContactStatus::NotSensor, "non-sensor query");
    advance(world, 90);
    const auto sample = world.overlapping(sensor);
    require(sample.status == ContactStatus::Success && sample.bodies == std::vector<BodyId>{fixed, visitor},
        "sensor exact compound overlap, filters and stable IDs");
    require(world.contacting(sensor).bodies.empty(), "sensor not a solid");
    require(world.destroy(fixed) && world.overlapping(sensor).bodies == std::vector<BodyId>{visitor},
        "destroyed visitor excluded before next step");
    advance(world, 90);
    require(world.overlapping(sensor).bodies.empty() && sample.bodies == std::vector<BodyId>{fixed, visitor},
        "visitor left sensor, snapshot immutable");
    World other;
    require(other.overlapping(sensor).status == ContactStatus::InvalidBody &&
        world.destroy(sensor) && world.overlapping(sensor).status == ContactStatus::InvalidBody,
        "sensor world isolation and stale handle");
}

} // namespace

// Finite geometry, reciprocal masks, ignored bodies, sensor opt-in and deterministic ties.
void ray_contract() {
    World world({0, 0});
    auto zone = box(Motion::Static, {2, 0}, {.5f, 1});
    zone.boxes.front().sensor = true;
    const auto sensor = world.create(zone);
    auto solid = box(Motion::Static, {4, 0}, {.5f, 1});
    solid.boxes.front().layer = 1;
    solid.boxes.front().mask = 1;
    const auto first = world.create(solid);
    const auto tie = world.create(solid);
    solid.position = {6, 0}; solid.boxes.front().layer = 2;
    const auto far = world.create(solid);
    solid.position = {1, 0}; solid.boxes.front().mask = 0;
    require(world.create(solid) != 0 && sensor && first && tie && far, "ray fixtures");
    RayQuery query{{0,0},{10,0}};
    auto hit = world.raycast(query);
    require(hit.status == RayStatus::Success && hit.hit && hit.hit->body == first &&
        near(hit.hit->point.x, 3.5f) && near(hit.hit->normal.x, -1) &&
        near(hit.hit->fraction, .35f, .001f), "closest ray hit and deterministic tie");
    query.include_sensors = true;
    hit = world.raycast(query);
    require(hit.hit && hit.hit->body == sensor && near(hit.hit->point.x, 1.5f), "opt-in sensor hit");
    query.include_sensors = false; query.ignore = first;
    hit = world.raycast(query);
    require(hit.hit && hit.hit->body == tie, "ignore selected body");
    World other;
    require(other.raycast(query).status == RayStatus::InvalidArgument, "ray ignore world isolation");
    query.ignore = 0; query.mask = 4;
    hit = world.raycast(query);
    require(hit.hit && hit.hit->body == far, "ray layer mask");
    query.layer = 1;
    require(world.raycast(query).status == RayStatus::Success && !world.raycast(query).hit, "reciprocal query filter");
    query.layer = 0; query.mask = 0;
    require(world.raycast(query).status == RayStatus::Success && !world.raycast(query).hit, "zero mask is successful miss");
    query.mask = 255; query.start = {4,0};
    hit = world.raycast(query);
    require(hit.hit && hit.hit->body == far, "ignore initial overlap");
    query.start = query.end;
    require(world.raycast(query).status == RayStatus::InvalidArgument, "zero ray invalid");
    query.start = {std::numeric_limits<float>::quiet_NaN(),0};
    require(world.raycast(query).status == RayStatus::InvalidArgument, "nonfinite ray invalid");
    query.start = {0,0}; query.layer = 8;
    require(world.raycast(query).status == RayStatus::InvalidArgument, "invalid ray layer");
    query.layer = 0;
    require(world.destroy(first), "destroy ray body");
    hit = world.raycast(query);
    require(hit.hit && hit.hit->body == tie, "destroyed hit removed immediately");
    query.ignore = first;
    require(world.raycast(query).status == RayStatus::InvalidArgument, "stale ignored body");
    // A rotated compound part is queried from the real shape geometry, not an ECS AABB.
    World rotation({0,0});
    auto rotated = box(Motion::Static, {4, 3}, {2,.25f});
    rotated.angle = 1.57079632679f;
    const auto rotatedId = rotation.create(rotated);
    query = {{0,3},{10,3}};
    hit = rotation.raycast(query);
    require(hit.hit && hit.hit->body == rotatedId && near(hit.hit->point.x,3.75f), "rotated shape geometry");
    // Bound a query touching excessive raw shapes, even if they belong to the same body.
    World dense({0,0});
    auto compound = box(Motion::Static, {4,0}, {.5f,1});
    compound.boxes.resize(max_ray_candidates, compound.boxes.front());
    require(dense.create(compound) != 0 && dense.create(box(Motion::Static, {4,0}, {.5f,1})) != 0, "dense ray fixture");
    auto excessive = dense.raycast(RayQuery{{0,0},{10,0}});
    require(excessive.status == RayStatus::ResourceExhausted && !excessive.hit, "bounded raw ray hits");
}

// Live area queries include initial overlap and use narrow-phase geometry.
void area_contract() {
    World world({0,0});
    auto occupant = box(Motion::Static, {0,0}, {.25f,.25f});
    occupant.boxes.front().layer = 1;
    occupant.boxes.front().mask = 1;
    occupant.boxes.push_back(occupant.boxes.front());
    const auto first = world.create(occupant);
    occupant.position = {1,1};
    const auto second = world.create(occupant);
    occupant.position = {1,-1};
    const auto corner = world.create(occupant);
    occupant.position = {0,0};
    occupant.boxes.front().sensor = true;
    occupant.boxes.resize(1);
    const auto sensor = world.create(occupant);
    occupant.boxes.front().sensor = false;
    occupant.boxes.front().mask = 0;
    require(world.create(occupant) && first && second && corner && sensor, "area fixtures");
    AreaQuery query{{0,0},{2,.1f},.78539816339f};
    auto result = world.overlap_area(query);
    require(result.status == AreaStatus::Success && result.bodies == std::vector<BodyId>{first,second},
        "rotated narrow area, false AABB corner excluded, duplicate body removed");
    query.include_sensors = true;
    require(world.overlap_area(query).bodies == std::vector<BodyId>{first,second,sensor}, "area sensor opt-in");
    query.ignore = first;
    require(world.overlap_area(query).bodies == std::vector<BodyId>{second,sensor}, "area ignored body");
    World other;
    require(other.overlap_area(query).status == AreaStatus::InvalidArgument, "area world isolation");
    query.ignore = 0; query.layer = 1;
    require(world.overlap_area(query).bodies.empty(), "area reciprocal filter");
    query.layer = 0; query.mask = 1;
    require(world.overlap_area(query).bodies.empty(), "area layer filter");
    query.mask = 0;
    require(world.overlap_area(query).status == AreaStatus::Success && world.overlap_area(query).bodies.empty(),
        "area zero mask");
    query.mask = 255; query.angle = std::numeric_limits<float>::infinity();
    require(world.overlap_area(query).status == AreaStatus::InvalidArgument, "area invalid rotation");
    query.angle = 0; query.half_extent.x = 0;
    require(world.overlap_area(query).status == AreaStatus::InvalidArgument, "area invalid extent");
    query.half_extent = {.5f,.5f}; query.center.x = std::numeric_limits<float>::quiet_NaN();
    require(world.overlap_area(query).status == AreaStatus::InvalidArgument, "area invalid center");
    query.center = {}; query.layer = 8;
    require(world.overlap_area(query).status == AreaStatus::InvalidArgument, "area invalid layer");
    query.layer = 0;
    require(world.destroy(first) && world.overlap_area(query).bodies == std::vector<BodyId>{sensor},
        "area destroyed body removed without step");
    query.ignore = first;
    require(world.overlap_area(query).status == AreaStatus::InvalidArgument, "area stale ignore");
    World moving({0,0});
    auto rider = box(Motion::Kinematic, {0,0}, {.2f,.2f});
    rider.velocity = {2,0};
    const auto id = moving.create(rider);
    query = {{0,0},{.5f,.5f}};
    require(id && moving.overlap_area(query).bodies == std::vector<BodyId>{id}, "area live before first tick");
    advance(moving,60);
    require(moving.overlap_area(query).bodies.empty(), "area live after motion");
    query.center = {2,0};
    require(moving.overlap_area(query).bodies == std::vector<BodyId>{id}, "area moved shape");
    World dense({0,0});
    auto compound = box(Motion::Static, {0,0}, {.5f,.5f});
    compound.boxes.resize(max_area_candidates, compound.boxes.front());
    require(dense.create(compound) && dense.create(box(Motion::Static, {0,0}, {.5f,.5f})), "dense area fixture");
    result = dense.overlap_area(AreaQuery{{0,0},{1,1}});
    require(result.status == AreaStatus::ResourceExhausted && result.bodies.empty(), "area raw bound atomic");
}

// Solver-backed rigid and damped distance joints with body-local anchors and lifecycle isolation.
void distance_joint_contract() {
    World world;
    const auto support = world.create(box(Motion::Static, {0, 0}, {.2f,.2f}));
    const auto rider = world.create(box(Motion::Dynamic, {0,-2}, {.2f,.2f}));
    const auto immovable = world.create(box(Motion::Kinematic, {3,0}, {.2f,.2f}));
    DistanceJointDescription d;
    d.first = support; d.second = rider; d.rest_length = 2;
    const auto joint = world.create_distance_joint(d);
    require(joint && joint != support && joint != rider, "distance joint identity");
    const auto initial = world.distance_joint_state(joint);
    require(initial && initial->first == support && initial->second == rider &&
        !initial->spring && near(initial->current_length,2,.001f), "native current length before first step");
    require(world.impulse(rider,{.2f,0}),"pendulum impulse");
    advance(world,120);
    const auto swung = world.distance_joint_state(joint);
    require(swung && near(swung->current_length,2,.05f), "rigid constraint during simulation");
    World other;
    require(!other.distance_joint_state(joint) && !other.destroy_joint(joint) &&
        !other.create_distance_joint(d), "joint world isolation");
    auto bad = d; bad.second = support;
    require(!world.create_distance_joint(bad), "reject self constraint");
    bad.second = immovable;
    require(!world.create_distance_joint(bad), "reject two non-dynamic bodies");
    bad = d; bad.rest_length = 0;
    require(!world.create_distance_joint(bad), "reject zero length");
    bad = d; bad.anchor_first.x = std::numeric_limits<float>::quiet_NaN();
    require(!world.create_distance_joint(bad), "reject nonfinite anchor");
    bad = d; bad.spring = true; bad.hertz = 0;
    require(!world.create_distance_joint(bad), "reject invalid spring");
    require(world.destroy_joint(joint) && !world.destroy_joint(joint) && !world.distance_joint_state(joint), "explicit joint destruction");
    const auto before = world.state(rider)->position.y;
    advance(world,90);
    require(world.state(rider)->position.y < before - 3, "released body falls independently");
    const auto replacement = world.create_distance_joint(d);
    require(replacement > joint && world.destroy(support) && !world.distance_joint_state(replacement) &&
        !world.destroy_joint(replacement) && !world.create_distance_joint(d), "body destruction retires joint");
    require(initial->current_length == 2, "snapshot remains independent");

    World spring({0,0});
    const auto fixed = spring.create(box(Motion::Static,{0,0},{.1f,.1f}));
    const auto movable = spring.create(box(Motion::Dynamic,{6,0},{.1f,.1f}));
    d = {}; d.first = fixed; d.second = movable; d.anchor_first = {1,0}; d.anchor_second = {-1,0};
    d.rest_length = 2; d.spring = true; d.hertz = 2; d.damping_ratio = .8f;
    const auto elastic = spring.create_distance_joint(d);
    require(elastic && spring.distance_joint_state(elastic)->spring &&
        near(spring.distance_joint_state(elastic)->current_length,4,.001f), "local anchor distance");
    spring.step();
    const float next = spring.distance_joint_state(elastic)->current_length;
    require(next > 2.1f && next < 4, "spring contracts gradually");
    advance(spring,240);
    require(near(spring.distance_joint_state(elastic)->current_length,2,.05f), "damped spring settles");
    require(spring.destroy(movable) && !spring.distance_joint_state(elastic), "second endpoint destruction");

    // Bound the number of active joints, including multiple joints on the same pair.
    World limited({0,0});
    const auto la = limited.create(box(Motion::Static,{0,0},{.1f,.1f}));
    const auto lb = limited.create(box(Motion::Dynamic,{1,0},{.1f,.1f}));
    d = {}; d.first = la; d.second = lb;
    for (std::size_t n = 0; n < max_distance_joints; ++n)
        require(limited.create_distance_joint(d) != 0, "fill bounded joint capacity");
    require(limited.distance_joint_count() == max_distance_joints && !limited.create_distance_joint(d),
        "reject joint capacity overflow");
    require(limited.destroy(la) && limited.distance_joint_count() == 0, "bulk endpoint cleanup releases capacity");

    // Zero-gravity overlapping joined pairs: collideConnected=false suppresses solid contacts.
    for (bool collides : {false,true}) {
        World pair({0,0});
        const auto a = pair.create(box(Motion::Static,{0,0},{.5f,.5f}));
        const auto b = pair.create(box(Motion::Dynamic,{.8f,0},{.5f,.5f}));
        d = {}; d.first = a; d.second = b; d.rest_length = .8f; d.collide_connected = collides;
        require(pair.create_distance_joint(d) != 0, "collision-option fixture");
        pair.step();
        const auto contacts = pair.contacting(b);
        require(contacts.status == ContactStatus::Success &&
            (contacts.bodies == std::vector<BodyId>{a}) == collides, "joint collision option");
    }
}

int main() {
    angular_contract();
    contact_contract();
    sensor_contract();
    ray_contract();
    area_contract();
    distance_joint_contract();
    World world;
    auto floor = box(Motion::Static, {0, -0.5f}, {20, 0.5f});
    require(world.create(floor) != 0, "floor creation");
    auto moving = box(Motion::Dynamic, {0, 5}, {0.5f, 0.5f});
    moving.fixed_rotation = true;
    const auto id = world.create(moving);
    require(id != 0, "dynamic body creation");
    require(near(world.state(id)->mass, 1), "mass from area and density");
    advance(world, 180);
    const auto rest = world.state(id).value();
    require(near(rest.position.y, 0.5f, 0.08f) && near(rest.velocity.y, 0), "gravity and resting contact");
    require(world.impulse(id, {0, 5}), "apply upward impulse");
    advance(world, 12);
    require(world.state(id)->position.y > 1, "impulse moves body");
    World other;
    require(!other.state(id) && !other.impulse(id, {1, 0}), "body must belong to world");
    moving.position = {10, 4};
    moving.gravity_scale = 0;
    moving.boxes.front().density = 2;
    moving.boxes.push_back(moving.boxes.front());
    moving.boxes.back().center = {1, 0};
    const auto compound = world.create(moving);
    require(compound != 0 && near(world.state(compound)->mass, 4), "compound box mass");
    require(world.impulse(compound, {4, 0}), "compound impulse");
    advance(world, 60);
    require(near(world.state(compound)->position.x, 11, 0.1f)
        && near(world.state(compound)->position.y, 4), "mass-dependent impulse and zero gravity");
    auto skipped = box(Motion::Dynamic, {5, 2}, {0.5f, 0.5f});
    skipped.boxes.front().mask = 0;
    const auto pass = world.create(skipped);
    require(pass != 0, "filtered body");
    advance(world, 90);
    require(world.state(pass)->position.y < -1, "collision filter");
    auto trigger = box(Motion::Static, {-10, 2}, {1, 0.5f});
    trigger.boxes.front().sensor = true;
    require(world.create(trigger) != 0, "sensor creation");
    auto through = box(Motion::Dynamic, {-10, 4}, {0.5f, 0.5f});
    const auto visitor = world.create(through);
    advance(world, 120);
    require(near(world.state(visitor)->position.y, 0.5f, 0.08f), "sensor is non-blocking");
    auto kinematic = box(Motion::Kinematic, {0, 10}, {0.5f, 0.5f});
    kinematic.velocity = {2, 0};
    const auto k = world.create(kinematic);
    advance(world, 60);
    require(near(world.state(k)->position.x, 2) && near(world.state(k)->position.y, 10), "kinematic motion");
    require(!world.impulse(k, {1, 0}), "no impulse on kinematic body");
    require(world.destroy(id) && !world.destroy(id) && !world.state(id), "stale handle");
    moving.position.x = std::numeric_limits<float>::quiet_NaN();
    require(world.create(moving) == 0, "reject NaN");
    moving.position.x = 0;
    moving.boxes.front().layer = 8;
    require(world.create(moving) == 0, "reject invalid layer");
    require(!world.impulse(k, {std::numeric_limits<float>::infinity(), 0}), "reject infinite impulse");
    std::cout << "Box2D world contract passed\n";
}
