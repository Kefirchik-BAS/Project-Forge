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

int main() {
    contact_contract();
    sensor_contract();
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
