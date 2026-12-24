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
} // namespace

int main() {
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
