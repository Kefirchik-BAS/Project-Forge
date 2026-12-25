#include "forge/physics3d/world.hpp"

#include <cmath>
#include <cstdlib>
#include <iostream>
#include <limits>
#include <stdexcept>

using namespace forge::physics3d;

namespace {
void require(bool condition, const char* message) {
    if (!condition) {
        std::cerr << message << '\n';
        std::exit(1);
    }
}
void advance(World& world, unsigned count) {
    for (unsigned i=0;i<count;++i) require(world.step(),"Jolt fixed step failed");
}
bool near(float a,float b,float tolerance) { return std::abs(a-b)<=tolerance; }
BodyDescription ground() {
    BodyDescription d;
    d.position={0,-0.5f,0};
    d.half_extent={10,0.5f,10};
    return d;
}
BodyDescription box(Vec3 position) {
    BodyDescription d;
    d.motion=MotionType::Dynamic;
    d.position=position;
    d.density=1.0f;
    return d;
}
} // namespace

int main() {
    // Drop a box and a sphere onto a real Jolt floor; check the trajectory and resting contact.
    World world;
    const auto floor=world.create(ground());
    const auto falling=world.create(box({0,4,0}));
    auto sphere_description=box({3,6,0});
    sphere_description.shape=ShapeType::Sphere;
    const auto sphere=world.create(sphere_description);
    require(floor&&falling&&sphere&&world.body_count()==3,"create static/dynamic shapes");
    require(world.state(falling)->position.y==4 && world.tick()==0,"initial pose and clock");
    advance(world,30);
    require(world.state(falling)->position.y<3.5f && world.state(falling)->position.y>0.5f &&
        world.state(falling)->velocity.y<0,"gravity trajectory");
    advance(world,240);
    const auto resting=world.state(falling);
    const auto resting_sphere=world.state(sphere);
    require(resting && near(resting->position.y,0.5f,0.07f) && std::abs(resting->velocity.y)<0.1f,"box stopped on floor");
    require(resting_sphere && near(resting_sphere->position.y,0.5f,0.07f) &&
        std::abs(resting_sphere->velocity.y)<0.1f,"sphere stopped on floor");
    require(world.state(floor)->position==ground().position && world.tick()==270,"static body and exact tick count");

    // Initial velocity, dynamic command and impulse affect real solver motion in another independent world.
    World empty({0,0,0});
    auto controlled=box({0,2,0});
    controlled.velocity={2,0,0};
    controlled.gravity_factor=0;
    const auto moving=empty.create(controlled);
    require(moving && moving!=falling && !world.state(moving) && !empty.state(falling),"independent IDs");
    advance(empty,20);
    const auto before=empty.state(moving);
    require(before && before->position.x>0.5f && near(before->position.y,2,0.001f),"initial velocity in zero gravity");
    require(empty.set_velocity(moving,{0,0,2}) && empty.apply_impulse(moving,{0,2,0}),"dynamic velocity and impulse");
    advance(empty,20);
    const auto after=empty.state(moving);
    require(after && after->position.z>0.5f && after->position.y>2.5f,"velocity/impulse produced real displacement");
    require(world.tick()==270 && world.state(falling)->position==resting->position,"other world untouched");

    // Two freely spinning bodies: explicit damping and native angular commands.
    World spin({0,0,0});
    auto undamped=box({-4,0,0});
    undamped.velocity={0,0,2};undamped.angular_velocity={0,3,0};
    undamped.linear_damping=0;undamped.angular_damping=0;
    auto damped=undamped;damped.position.x=4;damped.linear_damping=2;damped.angular_damping=2;
    const auto free=spin.create(undamped), sluggish=spin.create(damped);
    require(free && sluggish && near(spin.state(free)->angular_velocity.y,3,.001f),"initial angular speed");
    advance(spin,30);
    require(near(spin.state(free)->angular_velocity.y,3,.01f) && spin.state(sluggish)->angular_velocity.y<1.5f &&
        spin.state(sluggish)->velocity.z<1 && spin.state(free)->rotation.y>.5f,"rotation and damping from solver");
    require(spin.set_angular_velocity(free,{0,1,0}) && spin.apply_angular_impulse(free,{0,1,0}) &&
        spin.state(free)->angular_velocity.y>1,"angular commands");
    require(!spin.set_angular_velocity(free,{0,26,0}) && !world.set_angular_velocity(floor,{1,0,0}) &&
        !spin.apply_angular_impulse(falling,{1,0,0}),"angular command bounds and ownership");
    auto invalid_spin=undamped;invalid_spin.angular_damping=-.1f;
    require(!spin.create(invalid_spin),"invalid damping");
    invalid_spin=ground();invalid_spin.angular_velocity={1,0,0};
    require(!spin.create(invalid_spin),"static angular speed rejected");

    // Initial quaternion and collision of a moving sphere against a solid wall.
    World wall_world({0,0,0});
    BodyDescription wall=ground();
    wall.position={3,0,0};wall.half_extent={0.5f,4,4};
    const auto wall_id=wall_world.create(wall);
    auto rolling=box({0,0,0});
    rolling.shape=ShapeType::Sphere;rolling.velocity={15,0,0};
    rolling.rotation={0,0,std::sqrt(0.5f),std::sqrt(0.5f)};
    const auto rolling_id=wall_world.create(rolling);
    require(wall_id && rolling_id && near(wall_world.state(rolling_id)->rotation.z,rolling.rotation.z,0.001f),"quaternion preserved");
    advance(wall_world,100);
    const auto stopped=wall_world.state(rolling_id);
    require(stopped && stopped->position.x<2.1f && stopped->position.x>1.7f && std::abs(stopped->velocity.x)<0.1f,
        "moving sphere collides with wall, no pass-through");

    // Reject invalid descriptions, cross-world and stale handles without altering live bodies.
    auto bad=controlled;bad.half_extent.x=0;
    require(empty.create(bad)==0,"zero half extent");
    bad=controlled;bad.position.x=std::numeric_limits<float>::quiet_NaN();
    require(empty.create(bad)==0,"non-finite position");
    bad=controlled;bad.rotation={0,0,0,0};
    require(empty.create(bad)==0,"invalid quaternion");
    bad=controlled;bad.motion=static_cast<MotionType>(99);
    require(empty.create(bad)==0,"invalid motion enum");
    bad=controlled;bad.shape=static_cast<ShapeType>(99);
    require(empty.create(bad)==0,"invalid shape enum");
    require(!world.set_velocity(floor,{1,0,0}) && !world.apply_impulse(floor,{1,0,0}) &&
        !empty.set_velocity(falling,{1,0,0}) && !empty.apply_impulse(moving,{0,0,std::numeric_limits<float>::infinity()}),
        "invalid and foreign command rejected");
    require(empty.destroy(moving) && !empty.destroy(moving) && !empty.state(moving),"stale body rejected");
    require(empty.create(controlled)!=moving,"ID never reused");
    try {
        World invalid({0,std::numeric_limits<float>::infinity(),0});
        require(false,"non-finite gravity accepted");
    } catch (const std::invalid_argument&) {}
    World capacity({0,0,0});
    for (std::size_t i=0;i<max_bodies;++i) {
        BodyDescription item;
        item.position={static_cast<float>(i%16)*2,static_cast<float>(i/16)*2,0};
        require(capacity.create(item)!=0,"body cap prematurely reached");
    }
    require(capacity.body_count()==max_bodies && capacity.create({})==0,"body cap enforced");
    require(capacity.step(),"bounded static world step");
    std::cout << "Jolt CPU: gravity, box and sphere contacts, quaternion, velocity/impulse, isolation, limits and stale IDs PASS\n";
}
