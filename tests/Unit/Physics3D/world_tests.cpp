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
// Exercise real Jolt constraints, not merely an authored distance or projected render pose.
void distance_joints() {
    World world;
    BodyDescription fixed;fixed.position={0,5,0};fixed.half_extent={.2f,.2f,.2f};
    const auto anchor=world.create(fixed);
    auto bob_desc=box({0,3,0});bob_desc.collision_mask=0;
    const auto bob=world.create(bob_desc);
    DistanceJointDescription rigid{anchor,bob,{}, {},2,0,0};
    const auto rod=world.create_distance_joint(rigid);
    require(rod&&rod!=anchor&&rod!=bob&&world.distance_joint_count()==1,"rigid distance creation with independent filter");
    const auto initial=world.distance_joint_state(rod);
    require(initial&&initial->first==anchor&&initial->second==bob&&near(initial->current_length,2,.001f)&&
        initial->world_anchor_first==fixed.position&&initial->world_anchor_second==bob_desc.position&&world.tick()==0,
        "joint snapshot initial world anchors without stepping");
    require(world.set_velocity(bob,{3,0,0}),"drive pendulum");advance(world,30);
    const auto swinging=world.distance_joint_state(rod);
    require(swinging&&near(swinging->current_length,2,.025f)&&std::abs(swinging->world_anchor_second.x)>.3f,
        "real Jolt rod holds distance while swinging");
    advance(world,120);
    require(near(world.distance_joint_state(rod)->current_length,2,.025f),"rigid constraint remains stable");
    const auto before=world.state(bob)->position.y;
    require(world.destroy_joint(rod)&&!world.distance_joint_state(rod)&&!world.destroy_joint(rod)&&!world.distance_joint_count(),
        "explicit removal invalidates joint ID immediately");
    require(world.set_velocity(bob,{}),"released body reset velocity");advance(world,30);
    require(world.state(bob)->position.y<before-.8f,"released body falls without the constraint");

    World springs({0,0,0});
    const auto pin=springs.create(fixed);
    auto end_desc=bob_desc;end_desc.position={3,5,0};end_desc.linear_damping=0;
    const auto end=springs.create(end_desc);
    DistanceJointDescription elastic{pin,end,{}, {},1.5f,3,.65f};
    const auto spring=springs.create_distance_joint(elastic);
    require(spring&&spring!=rod&&near(springs.distance_joint_state(spring)->current_length,3,.001f),"spring stretched initially");
    advance(springs,1);
    require(springs.distance_joint_state(spring)->current_length>2.7f&&springs.distance_joint_state(spring)->current_length<3,
        "spring yields gradually instead of snapping like rigid distance");
    advance(springs,180);
    require(near(springs.distance_joint_state(spring)->current_length,1.5f,.04f)&&
        springs.distance_joint_state(spring)->hertz==3&&near(springs.distance_joint_state(spring)->damping_ratio,.65f,.0001f),
        "damped spring converges to rest length");
    require(!world.distance_joint_state(spring)&&!world.destroy_joint(spring)&&!springs.distance_joint_state(rod),"foreign joint IDs rejected");
    require(springs.destroy(pin)&&!springs.distance_joint_count()&&!springs.distance_joint_state(spring)&&springs.state(end),
        "destroying endpoint removes joint before backend body; survivor remains live");
    advance(springs,3);

    World rotated({0,0,0});
    BodyDescription turned=fixed;turned.position={0,0,0};turned.rotation={0,0,.70710678f,.70710678f};
    const auto a=rotated.create(turned);auto d=bob_desc;d.position={3,1,0};
    const auto b=rotated.create(d);const auto c=rotated.create(fixed);
    auto sensor_desc=fixed;sensor_desc.sensor=true;const auto sensor=rotated.create(sensor_desc);
    DistanceJointDescription offset{a,b,{1,0,0},{.5f,0,0},3.5f,0,0};
    const auto off=rotated.create_distance_joint(offset);const auto pose=rotated.distance_joint_state(off);
    require(off&&pose&&near(pose->world_anchor_first.x,0,.001f)&&near(pose->world_anchor_first.y,1,.001f)&&
        near(pose->world_anchor_second.x,3.5f,.001f)&&near(pose->current_length,3.5f,.001f),"anchors rotate with local COM frame");
    auto bad=offset;bad.first=b;require(!rotated.create_distance_joint(bad),"self joint fails");
    bad=offset;bad.first=end;require(!rotated.create_distance_joint(bad),"foreign body fails");
    bad=offset;bad.first=0;require(!rotated.create_distance_joint(bad),"zero body fails");
    bad=offset;bad.second=c;require(!rotated.create_distance_joint(bad),"static-static fails");
    bad=offset;bad.first=sensor;require(!rotated.create_distance_joint(bad),"sensor joint fails");
    bad=offset;bad.anchor_first.x=std::numeric_limits<float>::quiet_NaN();require(!rotated.create_distance_joint(bad),"NaN anchor fails");
    bad=offset;bad.anchor_second.z=101;require(!rotated.create_distance_joint(bad),"oversized anchor fails");
    bad=offset;bad.rest_length=0;require(!rotated.create_distance_joint(bad),"zero rest length fails");
    bad=offset;bad.rest_length=201;require(!rotated.create_distance_joint(bad),"extreme rest length fails");
    bad=offset;bad.hertz=31;require(!rotated.create_distance_joint(bad),"spring frequency bound");
    bad=offset;bad.hertz=.01f;require(!rotated.create_distance_joint(bad),"spring minimum frequency");
    bad=offset;bad.damping_ratio=.5f;require(!rotated.create_distance_joint(bad),"rigid damping rejected");
    bad=offset;bad.hertz=3;bad.damping_ratio=1.1f;require(!rotated.create_distance_joint(bad),"spring damping bound");
    require(rotated.distance_joint_count()==1,"invalid descriptions do not modify world");
    const auto dynamic_peer=rotated.create(box({5,1,0}));
    const auto pair=rotated.create_distance_joint({b,dynamic_peer,{}, {},2,0,0});
    require(pair,"dynamic-dynamic joint");
    require(rotated.set_velocity(dynamic_peer,{2,0,0}),"dynamic pair drive");advance(rotated,10);
    require(near(rotated.distance_joint_state(pair)->current_length,2,.04f),"both dynamic body solver constraint");
    const auto independent=rotated.create_distance_joint({c,dynamic_peer,{}, {},5,0,0});
    require(independent&&rotated.destroy(b)&&rotated.distance_joint_count()==1&&!rotated.distance_joint_state(off)&&
        !rotated.distance_joint_state(pair)&&rotated.distance_joint_state(independent),"destroy removes all and only attached joints");
    bad=offset;require(!rotated.create_distance_joint(bad),"destroyed body cannot create constraint");
    advance(rotated,10);

    // Adding a constraint to an already sleeping body must activate it. Removal must likewise wake it.
    World sleeper;
    const auto floor=sleeper.create(ground());const auto suspended=sleeper.create(box({0,1.5f,0}));
    const auto ceiling=sleeper.create(fixed);advance(sleeper,400);
    std::vector<BodyId> contacts;
    require(sleeper.contacts(suspended,ContactSet::Active,contacts)&&contacts==std::vector<BodyId>{floor},
        "sleeping dynamic body on solid floor");
    const auto lift=sleeper.create_distance_joint({ceiling,suspended,{}, {},1,0,0});
    require(lift,"constraint added to sleeping body");advance(sleeper,400);
    require(near(sleeper.state(suspended)->position.y,4,.06f)&&
        sleeper.contacts(suspended,ContactSet::Active,contacts)&&contacts.empty(),"constraint wakes and lifts sleeping body");
    require(sleeper.destroy_joint(lift),"remove sleeping constraint");advance(sleeper,240);
    require(near(sleeper.state(suspended)->position.y,.5f,.07f)&&
        sleeper.contacts(suspended,ContactSet::Active,contacts)&&contacts==std::vector<BodyId>{floor},
        "constraint removal wakes body; original collision remains in effect");

    // The creation budget is deterministic. A full table does not invalidate existing records.
    World limited({0,0,0});const auto l=limited.create(fixed),r=limited.create(bob_desc);
    JointId last{};
    for(std::size_t n=0;n<max_distance_joints;++n) {last=limited.create_distance_joint({l,r,{}, {},2,0,0});require(last,"bounded joint slot");}
    require(limited.distance_joint_count()==max_distance_joints&&!limited.create_distance_joint({l,r,{}, {},2,0,0}),"joint capacity rejection");
    require(limited.destroy_joint(last),"capacity slot released");
    const auto replacement=limited.create_distance_joint({l,r,{}, {},2,0,0});
    require(replacement&&replacement!=last&&limited.destroy(r)&&!limited.distance_joint_count(),"joint IDs never reused; complete endpoint cleanup");
}
} // namespace

int main() {
    distance_joints();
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

    // Eight collision categories and a two-way filter are independent of motion-type queries.
    World filtered;
    auto filtered_floor=ground();filtered_floor.collision_layer=7;filtered_floor.collision_mask=1U<<2;
    const auto accepted_floor=filtered.create(filtered_floor);
    auto allowed_desc=box({-3,1.05f,0});allowed_desc.collision_layer=2;allowed_desc.collision_mask=1U<<7;
    const auto allowed=filtered.create(allowed_desc);
    auto blocked_desc=allowed_desc;blocked_desc.position={0,1.05f,0};blocked_desc.collision_mask=0;
    const auto blocked=filtered.create(blocked_desc);
    auto reverse_desc=allowed_desc;reverse_desc.position={3,1.05f,0};reverse_desc.collision_layer=1;
    const auto reverse_blocked=filtered.create(reverse_desc);
    require(accepted_floor&&allowed&&blocked&&reverse_blocked,"valid boundary category and zero mask");
    GroundHit allowed_support,blocked_support;
    require(filtered.query_ground({allowed,.7f,.5f,1},allowed_support)&&allowed_support.body==accepted_floor,
        "mutually accepted floor supports body");
    require(filtered.query_ground({blocked,.7f,.5f,1},blocked_support)&&!blocked_support.body&&
        filtered.query_ground({reverse_blocked,.7f,.5f,1},blocked_support)&&!blocked_support.body,
        "support cannot use a mutually excluded solid");
    SegmentHit spatial;
    require(filtered.query_segment({{0,3,0},{0,-2,0},2,0},spatial)&&spatial.body==blocked,
        "motion-filtered spatial ray still sees excluded collider");
    std::vector<BodyId> overlap;
    require(filtered.query_sphere_overlap({{0,1.05f,0},.2f,2,0},overlap)&&overlap==std::vector<BodyId>{blocked},
        "spatial overlap is independent of physical category masks");
    advance(filtered,90);
    require(near(filtered.state(allowed)->position.y,.5f,.07f)&&filtered.state(blocked)->position.y<-1&&
        filtered.state(reverse_blocked)->position.y<-1,"only mutual category acceptance collides");
    std::vector<BodyId> filtered_pairs;
    require(filtered.contacts(accepted_floor,ContactSet::Active,filtered_pairs)&&filtered_pairs==std::vector<BodyId>{allowed},
        "persistent contacts exclude both directions of blocked pairs");
    auto invalid_layer=allowed_desc;invalid_layer.collision_layer=8;
    require(!filtered.create(invalid_layer),"invalid category rejected");
    invalid_layer=allowed_desc;invalid_layer.collision_mask=256;
    require(!filtered.create(invalid_layer),"invalid category mask rejected");

    // A real Jolt static trigger reports separate transitions and never responds as a solid.
    World triggers;
    auto trigger=ground();trigger.sensor=true;trigger.position={0,2,0};trigger.half_extent={4,.3f,2};
    trigger.collision_layer=7;trigger.collision_mask=1U<<2;
    const auto volume=triggers.create(trigger);
    const auto trigger_floor=triggers.create(ground());
    auto passing=box({-2,3.05f,0});passing.collision_layer=2;
    const auto entrant=triggers.create(passing);
    auto rejected=passing;rejected.position={2,3.05f,0};rejected.collision_mask=1;
    const auto excluded=triggers.create(rejected);
    auto reverse=passing;reverse.position={0,3.05f,0};reverse.collision_layer=1;
    const auto reverse_excluded=triggers.create(reverse);
    auto dynamic_sensor=passing;dynamic_sensor.sensor=true;
    require(volume&&trigger_floor&&entrant&&excluded&&reverse_excluded&&!triggers.create(dynamic_sensor),"static-only sensor flag");
    std::vector<BodyId> trigger_pairs{999};
    require(triggers.sensor_contacts(volume,ContactSet::Active,trigger_pairs)&&trigger_pairs.empty(),"initial trigger snapshot empty");
    GroundHit trigger_support;SegmentHit trigger_ray;
    require(triggers.query_ground({entrant,.7f,.5f,1},trigger_support)&&!trigger_support.body,
        "sensor cannot support character");
    require(!triggers.query_ground({volume,.7f,.5f,1},trigger_support)&&!trigger_support.body,"sensor source has no support");
    require(triggers.query_segment({{0,3,0},{0,-1,0},1,0},trigger_ray)&&trigger_ray.body==trigger_floor,
        "solid ray passes sensor to actual floor");
    require(triggers.query_sphere_overlap({{0,2,0},.2f,1,0},trigger_pairs)&&trigger_pairs.empty(),
        "solid overlap excludes trigger volume");
    unsigned entered=0,ended=0;bool saw_active=false;
    for(unsigned tick=0;tick<150;++tick) {
        advance(triggers,1);
        require(triggers.sensor_contacts(volume,ContactSet::Began,trigger_pairs),"trigger enter snapshot");
        if(!trigger_pairs.empty()) { require(trigger_pairs==std::vector<BodyId>{entrant},"mutual category filtering");++entered;
            require(triggers.sensor_contacts(entrant,ContactSet::Began,trigger_pairs)&&trigger_pairs==std::vector<BodyId>{volume},"symmetric enter"); }
        require(triggers.sensor_contacts(volume,ContactSet::Active,trigger_pairs),"trigger active snapshot");
        if(!trigger_pairs.empty()) { require(trigger_pairs==std::vector<BodyId>{entrant},"only accepted body inside");saw_active=true;
            require(triggers.contacts(entrant,ContactSet::Active,trigger_pairs)&&trigger_pairs.empty()&&
                triggers.last_step_contacts(entrant,trigger_pairs)&&trigger_pairs.empty(),"dynamic side solid contacts exclude sensor"); }
        require(triggers.sensor_contacts(volume,ContactSet::Ended,trigger_pairs),"trigger exit snapshot");
        if(!trigger_pairs.empty()) { require(trigger_pairs==std::vector<BodyId>{entrant},"matching exit");++ended; }
        require(triggers.last_step_contacts(volume,trigger_pairs)&&trigger_pairs.empty()&&
            triggers.contacts(volume,ContactSet::Active,trigger_pairs)&&trigger_pairs.empty(),"solid contacts never include sensors");
    }
    require(entered==1&&ended==1&&saw_active&&near(triggers.state(entrant)->position.y,.5f,.07f)&&
        near(triggers.state(excluded)->position.y,.5f,.07f)&&near(triggers.state(reverse_excluded)->position.y,.5f,.07f),"trigger enter/exit exactly once; all bodies rest on real floor");
    require(triggers.contacts(entrant,ContactSet::Active,trigger_pairs)&&trigger_pairs==std::vector<BodyId>{trigger_floor},"solid floor contact retained");
    World sleeping_trigger;
    trigger.position={0,.5f,0};trigger.half_extent={2,.5f,2};trigger.collision_mask=255;
    const auto sleep_volume=sleeping_trigger.create(trigger);
    const auto sleep_floor=sleeping_trigger.create(ground());
    const auto sleeper=sleeping_trigger.create(box({0,1.2f,0}));
    require(sleep_volume&&sleep_floor&&sleeper,"sleep trigger setup");advance(sleeping_trigger,300);
    require(sleeping_trigger.sensor_contacts(sleeper,ContactSet::Active,trigger_pairs)&&trigger_pairs==std::vector<BodyId>{sleep_volume}&&
        sleeping_trigger.sensor_contacts(sleeper,ContactSet::Ended,trigger_pairs)&&trigger_pairs.empty(),"sleep does not generate false sensor exit");
    require(sleeping_trigger.destroy(sleep_volume)&&sleeping_trigger.sensor_contacts(sleeper,ContactSet::Active,trigger_pairs)&&trigger_pairs.empty(),
        "destroy sensor purges all pairs");
    trigger_pairs={999};require(!sleeping_trigger.sensor_contacts(sleep_volume,ContactSet::Active,trigger_pairs)&&trigger_pairs==std::vector<BodyId>{999},"stale trigger output untouched");

    // Contacts refer to the last completed Jolt solve, not a geometric overlap or durable sleep pair.
    World contact_world;
    const auto contact_floor=contact_world.create(ground());
    const auto left=contact_world.create(box({-2,1.5f,0}));
    const auto right=contact_world.create(box({2,1.5f,0}));
    std::vector<BodyId> contacts{999};
    require(contact_world.last_step_contacts(contact_floor,contacts)&&contacts.empty()&&contact_world.tick()==0,
        "initial solver contact snapshot empty without ticking");
    bool pair_seen=false;
    for (unsigned i=0;i<120&&!pair_seen;++i) {
        advance(contact_world,1);
        require(contact_world.last_step_contacts(contact_floor,contacts),"contact query succeeds");
        pair_seen=contacts==std::vector<BodyId>{left,right};
    }
    require(pair_seen,"Jolt floor contact snapshot has both sorted live dynamic bodies");
    const auto contact_tick=contact_world.tick();
    require(contact_world.last_step_contacts(left,contacts)&&contacts==std::vector<BodyId>{contact_floor}&&
        contact_world.last_step_contacts(right,contacts)&&contacts==std::vector<BodyId>{contact_floor}&&
        contact_world.tick()==contact_tick,"symmetric read-only solver contact snapshot");
    require(!contact_world.last_step_contacts(falling,contacts)&&contacts==std::vector<BodyId>{contact_floor},
        "foreign contact source leaves result unchanged");
    require(contact_world.destroy(right)&&contact_world.last_step_contacts(contact_floor,contacts)&&contacts==std::vector<BodyId>{left}&&
        !contact_world.last_step_contacts(right,contacts)&&contacts==std::vector<BodyId>{left},
        "destroyed counterpart not published even before next step");
    require(contact_world.set_velocity(left,{0,8,0}),"separate contact body");
    advance(contact_world,10);
    require(contact_world.last_step_contacts(left,contacts)&&contacts.empty(),"last step no contact after separation");

    // Persistent pair transitions remain stable through sleep, separate exactly once on wake,
    // re-enter on a second real impact and never retain a destroyed/reused backend slot.
    World persistent;
    const auto persistent_floor=persistent.create(ground());
    auto ball=box({0,2,0});ball.shape=ShapeType::Sphere;
    const auto resting_ball=persistent.create(ball);
    for(const auto mode:{ContactSet::Active,ContactSet::Began,ContactSet::Ended})
        require(persistent.contacts(resting_ball,mode,contacts)&&contacts.empty(),"persistent sets empty before first solve");
    unsigned enters=0,exits=0;bool asleep_cache_absent=false;
    for(unsigned i=0;i<360;++i) {
        advance(persistent,1);
        require(persistent.contacts(resting_ball,ContactSet::Began,contacts),"read begin");
        if(!contacts.empty()) {
            require(contacts==std::vector<BodyId>{persistent_floor},"unique begin pair");
            ++enters;
            require(persistent.contacts(persistent_floor,ContactSet::Began,contacts)&&contacts==std::vector<BodyId>{resting_ball},"symmetric begin");
            require(persistent.contacts(resting_ball,ContactSet::Began,contacts)&&contacts==std::vector<BodyId>{persistent_floor},"non-consuming begin");
        }
        require(persistent.contacts(resting_ball,ContactSet::Ended,contacts),"read end");exits+=static_cast<unsigned>(contacts.size());
        if(i>200) {
            require(persistent.contacts(resting_ball,ContactSet::Active,contacts)&&contacts==std::vector<BodyId>{persistent_floor},"sleep retained persistent pair");
            require(persistent.last_step_contacts(resting_ball,contacts),"raw cache read");
            asleep_cache_absent|=contacts.empty();
        }
    }
    require(enters==1&&exits==0&&asleep_cache_absent,"no synthetic sleep exit or repeated begin");
    require(persistent.set_velocity(resting_ball,{0,8,0}),"wake and separate");
    unsigned separated=0;
    for(unsigned i=0;i<12;++i) {
        advance(persistent,1);
        require(persistent.contacts(resting_ball,ContactSet::Ended,contacts),"read separation");
        if(!contacts.empty()) {
            require(contacts==std::vector<BodyId>{persistent_floor},"end pair");
            ++separated;
            require(persistent.contacts(persistent_floor,ContactSet::Ended,contacts)&&contacts==std::vector<BodyId>{resting_ball},"symmetric end");
        }
    }
    require(separated==1&&persistent.contacts(resting_ball,ContactSet::Active,contacts)&&contacts.empty(),"one real exit");
    bool reentered=false;
    for(unsigned i=0;i<180&&!reentered;++i) {
        advance(persistent,1);
        require(persistent.contacts(resting_ball,ContactSet::Began,contacts),"read reenter");
        reentered=contacts==std::vector<BodyId>{persistent_floor};
    }
    require(reentered&&persistent.contacts(resting_ball,ContactSet::Active,contacts)&&contacts==std::vector<BodyId>{persistent_floor},"second real entry");
    require(!persistent.contacts(falling,ContactSet::Active,contacts)&&contacts==std::vector<BodyId>{persistent_floor}&&
        !persistent.contacts(resting_ball,static_cast<ContactSet>(4),contacts)&&contacts==std::vector<BodyId>{persistent_floor},"foreign and invalid query output untouched");
    require(persistent.destroy(resting_ball),"destroy contacting body");
    for(const auto mode:{ContactSet::Active,ContactSet::Began,ContactSet::Ended})
        require(persistent.contacts(persistent_floor,mode,contacts)&&contacts.empty(),"structural purge from all sets");
    const auto replacement=persistent.create(ball);
    require(replacement!=resting_ball&&persistent.contacts(replacement,ContactSet::Active,contacts)&&contacts.empty()&&
        !persistent.contacts(resting_ball,ContactSet::Active,contacts),"reused slot cannot inherit pair");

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

    // Exact read-only segment geometry, layer filtering, ownership and tie ordering.
    World queries({0,0,0});
    auto wall_box=ground();wall_box.position={0,0,0};wall_box.half_extent={1,1,1};
    const auto static_box=queries.create(wall_box);
    auto round=box({0,4,0});round.shape=ShapeType::Sphere;round.radius=1;
    const auto dynamic_sphere=queries.create(round);
    SegmentHit hit{};
    SegmentQuery vertical{{0,8,0},{0,-4,0},3,0};
    require(queries.query_segment(vertical,hit)&&hit.body==dynamic_sphere&&near(hit.point.y,5,.005f)&&
        near(hit.normal.y,1,.005f),"nearest exact sphere hit");
    vertical.mask=1;
    require(queries.query_segment(vertical,hit)&&hit.body==static_box&&near(hit.point.y,1,.005f),"static filter");
    vertical.mask=3;vertical.ignore=dynamic_sphere;
    require(queries.query_segment(vertical,hit)&&hit.body==static_box,"single body exclusion");
    require(queries.query_segment({{0,4,0},{0,8,0},2,0},hit)&&hit.body==dynamic_sphere&&hit.fraction==0&&
        hit.normal==Vec3{},"start inside solid");
    require(queries.query_segment({{4,8,0},{4,-4,0},3,0},hit)&&!hit.body&&hit.fraction==1&&
        hit.point==Vec3{4,-4,0}&&hit.normal==Vec3{},"successful miss");
    const auto previous=hit;
    require(!queries.query_segment({{0,0,0},{0,0,0},3,0},hit)&&hit.body==previous.body&&hit.point==previous.point&&
        !queries.query_segment({{0,8,0},{0,-4,0},8,0},hit)&&
        !queries.query_segment({{0,8,0},{0,-4,0},3,falling},hit),"invalid queries leave output unchanged");
    const auto tied=queries.create(wall_box);
    require(tied&&queries.query_segment({{0,8,0},{0,-4,0},1,0},hit)&&hit.body==static_box&&queries.tick()==0,
        "stable tie and read-only clock");
    require(queries.destroy(static_box)&&queries.query_segment({{0,8,0},{0,-4,0},1,0},hit)&&hit.body==tied,
        "destroyed geometry cannot be queried");

    // Actual narrow-phase overlap: multiple solids, mask, exclusion and exact corner miss.
    std::vector<BodyId> overlaps;
    require(queries.query_sphere_overlap({{0,2,0},2,3,0},overlaps)&&
        overlaps==std::vector<BodyId>{dynamic_sphere,tied},"sphere overlaps sorted live IDs");
    require(queries.query_sphere_overlap({{0,2,0},2,1,0},overlaps)&&
        overlaps==std::vector<BodyId>{tied},"sphere static-only mask");
    require(queries.query_sphere_overlap({{0,2,0},2,2,0},overlaps)&&
        overlaps==std::vector<BodyId>{dynamic_sphere},"sphere dynamic-only mask");
    require(queries.query_sphere_overlap({{0,2,0},2,3,dynamic_sphere},overlaps)&&
        overlaps==std::vector<BodyId>{tied},"sphere ignore owned body");
    const auto before_overlap=overlaps;
    require(!queries.query_sphere_overlap({{0,0,0},0,3,0},overlaps)&&overlaps==before_overlap&&
        !queries.query_sphere_overlap({{0,0,0},1,3,static_box},overlaps)&&overlaps==before_overlap&&
        !queries.query_sphere_overlap({{0,0,0},1,3,falling},overlaps)&&overlaps==before_overlap&&
        !queries.query_sphere_overlap({{0,0,0},1,4,0},overlaps)&&overlaps==before_overlap,
        "invalid sphere overlap preserves result");
    require(queries.query_sphere_overlap({{1.3f,1.3f,1.3f},0.4f,1,0},overlaps)&&overlaps.empty(),
        "sphere misses exact box corner despite bounding boxes intersecting");
    require(queries.query_sphere_overlap({{0,4,0},0.1f,2,0},overlaps)&&
        overlaps==std::vector<BodyId>{dynamic_sphere}&&queries.tick()==0,"sphere inside solid without stepping");
    require(queries.destroy(tied)&&queries.query_sphere_overlap({{0,0,0},1,1,0},overlaps)&&overlaps.empty(),
        "sphere never reports destroyed body");
    advance(queries,180);
    require(queries.query_sphere_overlap({{0,4,0},0.1f,2,0},overlaps)&&
        overlaps==std::vector<BodyId>{dynamic_sphere},"sphere overlap after resting simulation");
    require(queries.set_velocity(dynamic_sphere,{4,0,0}),"move queried sphere");
    advance(queries,60);
    require(queries.query_sphere_overlap({{0,4,0},0.1f,2,0},overlaps)&&overlaps.empty()&&
        queries.query_sphere_overlap({queries.state(dynamic_sphere)->position,0.1f,2,0},overlaps)&&
        overlaps==std::vector<BodyId>{dynamic_sphere},"sphere overlap follows live solver geometry");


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

    // Cylinders use local Y half-height and circular XZ cross-section, not a box approximation.
    World cylinders({0,0,0});
    auto cylinder=ground();
    cylinder.shape=ShapeType::Cylinder; cylinder.position={0,0,0};
    cylinder.radius=1; cylinder.half_extent={0,2,0};
    const auto cylinder_id=cylinders.create(cylinder);
    require(cylinder_id!=0,"static cylinder created");
    SegmentHit cylinder_hit;
    require(cylinders.query_segment({{0,3,0},{0,-3,0},1,0},cylinder_hit)&&
        cylinder_hit.body==cylinder_id&&near(cylinder_hit.point.y,2,0.005f)&&near(cylinder_hit.normal.y,1,0.005f),
        "cylinder cap hit matches half height");
    require(cylinders.query_segment({{3,0,0},{0,0,0},1,0},cylinder_hit)&&
        cylinder_hit.body==cylinder_id&&near(cylinder_hit.point.x,1,0.005f)&&near(cylinder_hit.normal.x,1,0.005f),
        "cylinder side hit matches radius");
    require(cylinders.query_segment({{0.9f,3,0.9f},{0.9f,-3,0.9f},1,0},cylinder_hit)&&cylinder_hit.body==0,
        "cylinder box corner misses");
    std::vector<BodyId> cylinder_overlap;
    require(cylinders.query_sphere_overlap({{0,1.9f,0},0.1f,1,0},cylinder_overlap)&&
        cylinder_overlap==std::vector<BodyId>{cylinder_id},"cylinder cap overlaps");
    require(cylinders.query_sphere_overlap({{0.9f,0,0.9f},0.1f,1,0},cylinder_overlap)&&
        cylinder_overlap.empty(),"cylinder curved side excludes box corner");
    auto invalid_cylinder=cylinder; invalid_cylinder.radius=0;
    require(cylinders.create(invalid_cylinder)==0,"reject zero cylinder radius");
    invalid_cylinder=cylinder; invalid_cylinder.half_extent.y=std::numeric_limits<float>::quiet_NaN();
    require(cylinders.create(invalid_cylinder)==0,"reject nonfinite cylinder height");
    World cylinder_drop;
    require(cylinder_drop.create(ground())!=0,"cylinder ground");
    auto falling_cylinder=cylinder; falling_cylinder.motion=MotionType::Dynamic;
    falling_cylinder.position={0,5,0};
    auto falling_cylinder_id=cylinder_drop.create(falling_cylinder);
    require(falling_cylinder_id!=0,"dynamic cylinder");
    advance(cylinder_drop,240);
    const auto cylinder_state=cylinder_drop.state(falling_cylinder_id);
    require(cylinder_state&&near(cylinder_state->position.y,2,0.08f)&&std::abs(cylinder_state->velocity.y)<0.2f,
        "dynamic cylinder settles upright on plane");

    // Capsule uses the half-length between spherical cap centres, not the total half-height.
    World capsules({0,0,0});
    auto capsule=cylinder;capsule.shape=ShapeType::Capsule;
    const auto capsule_id=capsules.create(capsule);
    require(capsule_id!=0,"static capsule created");
    SegmentHit capsule_hit;
    require(capsules.query_segment({{0,4,0},{0,-4,0},1,0},capsule_hit)&&
        capsule_hit.body==capsule_id&&near(capsule_hit.point.y,3,.005f)&&near(capsule_hit.normal.y,1,.005f),
        "capsule pole includes radius");
    require(capsules.query_segment({{.8f,4,0},{.8f,-4,0},1,0},capsule_hit)&&
        capsule_hit.body==capsule_id&&near(capsule_hit.point.y,2.6f,.005f),"rounded caps are not flat cylinders");
    require(capsules.query_segment({{3,0,0},{0,0,0},1,0},capsule_hit)&&capsule_hit.body==capsule_id&&
        near(capsule_hit.point.x,1,.005f),"capsule side radius");
    require(capsules.query_sphere_overlap({{.9f,2.9f,0},.1f,1,0},cylinder_overlap)&&
        cylinder_overlap.empty(),"capsule excludes space outside rounded cap");
    require(capsules.query_sphere_overlap({{0,2.9f,0},.1f,1,0},cylinder_overlap)&&
        cylinder_overlap==std::vector<BodyId>{capsule_id},"capsule true cap overlap");
    auto bad_capsule=capsule;bad_capsule.radius=0;
    require(capsules.create(bad_capsule)==0,"reject zero capsule radius");
    bad_capsule=capsule;bad_capsule.half_extent.y=std::numeric_limits<float>::quiet_NaN();
    require(capsules.create(bad_capsule)==0,"reject nonfinite capsule length");
    World capsule_drop;
    require(capsule_drop.create(ground())!=0,"capsule ground");
    auto falling_capsule=capsule;falling_capsule.motion=MotionType::Dynamic;
    falling_capsule.rotation={0,0,std::sqrt(.5f),std::sqrt(.5f)};falling_capsule.position={0,5,0};
    auto falling_capsule_id=capsule_drop.create(falling_capsule);
    require(falling_capsule_id!=0,"dynamic horizontal capsule");
    advance(capsule_drop,240);
    const auto capsule_state=capsule_drop.state(falling_capsule_id);
    require(capsule_state&&near(capsule_state->position.y,1,.08f)&&std::abs(capsule_state->velocity.y)<.2f,
        "rotated dynamic capsule settles on its cylindrical side");

    // World-space X/Z rotation locks allow yaw while keeping an initially upright capsule upright.
    World locked_world;
    require(locked_world.create(ground())!=0,"rotation-lock floor");
    auto walker=capsule;walker.motion=MotionType::Dynamic;walker.position={0,5,0};
    walker.rotation_locks=5;walker.radius=.5f;walker.half_extent.y=.5f;
    auto invalid_lock=walker;invalid_lock.rotation_locks=8;
    require(locked_world.create(invalid_lock)==0,"reject unknown rotation lock bit");
    invalid_lock=walker;invalid_lock.angular_velocity.x=1;
    require(locked_world.create(invalid_lock)==0,"reject locked initial angular speed");
    invalid_lock=walker;invalid_lock.motion=MotionType::Static;
    require(locked_world.create(invalid_lock)==0,"reject static rotation lock");
    auto walker_id=locked_world.create(walker);
    require(walker_id!=0,"create rotation-locked capsule");
    require(locked_world.set_angular_velocity(walker_id,{3,2,-4}),"accept finite command and use solver locks");
    auto upright=locked_world.state(walker_id);
    require(upright&&near(upright->angular_velocity.x,0,.001f)&&near(upright->angular_velocity.y,2,.001f)&&near(upright->angular_velocity.z,0,.001f),
        "locked angular components are zero immediately");
    require(locked_world.apply_angular_impulse(walker_id,{100,0,100}),"locked angular impulse");
    advance(locked_world,240);
    upright=locked_world.state(walker_id);
    require(upright&&near(upright->position.y,1,.08f)&&near(upright->rotation.x,0,.001f)&&near(upright->rotation.z,0,.001f)&&
        std::abs(upright->velocity.y)<.2f,"locked capsule remains upright after ground contact");
    // Sweep the actual live capsule downward, excluding its own collider.
    GroundHit resting_support;
    require(locked_world.query_ground({walker_id,.15f,.5f,1},resting_support)&&resting_support.body&&
        resting_support.normal.y>.95f&&resting_support.fraction<.8f,"resting_support capsule support");
    World probe({0,0,0});
    const auto probe_floor=probe.create(ground());
    walker.position={0,1.05f,0};const auto probe_body=probe.create(walker);
    GroundHit support;
    require(probe_floor&&probe_body&&probe.query_ground({probe_body,.1f,.5f,1},support)&&
        support.body==probe_floor&&near(support.fraction,.5f,.03f)&&near(support.normal.y,1,.005f)&&
        near(support.point.y,0,.005f)&&probe.tick()==0,"capsule support sweep geometry");
    const auto previous_support=support;
    require(!probe.query_ground({probe_body,0,.5f,1},support)&&support.body==previous_support.body&&
        !probe.query_ground({probe_body,.1f,.5f,4},support)&&support.body==previous_support.body&&
        !probe.query_ground({walker_id,.1f,.5f,1},support)&&support.body==previous_support.body,"invalid queries leave result intact");
    require(probe.query_ground({probe_body,.02f,.5f,1},support)&&!support.body&&support.fraction==1&&
        support.normal==Vec3{}&&support.point==Vec3{},"short sweep misses");
    require(probe.query_ground({probe_body,.1f,.5f,2},support)&&!support.body,"static body mask");
    World ledge({0,0,0});
    auto edge=ground();edge.position={.4f,-.5f,0};edge.half_extent={.15f,.5f,1};
    const auto edge_id=ledge.create(edge);const auto edge_body=ledge.create(walker);
    SegmentHit center;
    require(ledge.query_segment({{0,.5f,0},{0,-.5f,0},1,0},center)&&!center.body,
        "center ray misses offset ledge");
    require(ledge.query_ground({edge_body,.4f,.5f,1},support)&&support.body==edge_id&&support.normal.y>.5f,
        "capsule footprint detects offset ledge");
    World wall_only({0,0,0});
    auto side=ground();side.position={.75f,1,0};side.half_extent={.25f,2,2};
    require(wall_only.create(side)!=0,"side wall");
    const auto wall_body=wall_only.create(walker);
    require(wall_only.query_ground({wall_body,.2f,.5f,1},support)&&!support.body,"wall is not ground");
    World slope_probe({0,0,0});
    auto ramp=ground();ramp.position={0,-.5f,0};ramp.half_extent={3,.5f,3};
    // Thirty-degree ramp: upward normal cosine is about .866.
    ramp.rotation={0,0,std::sin(3.14159265f/12),std::cos(3.14159265f/12)};
    const auto ramp_id=slope_probe.create(ramp);
    walker.position={0,1.3f,0};const auto ramp_body=slope_probe.create(walker);
    require(slope_probe.query_ground({ramp_body,.6f,.7f,1},support)&&support.body==ramp_id&&
        near(support.normal.y,.866f,.03f),"gentle slope passes threshold");
    require(slope_probe.query_ground({ramp_body,.6f,.95f,1},support)&&!support.body,"steep slope threshold rejection");
    World moving_platform({0,0,0});auto platform=ground();platform.motion=MotionType::Dynamic;
    const auto platform_id=moving_platform.create(platform);walker.position={0,1.05f,0};
    const auto platform_walker=moving_platform.create(walker);
    require(moving_platform.query_ground({platform_walker,.1f,.5f,2},support)&&support.body==platform_id,
        "moving platform counts under dynamic mask");
    World fixed_rotation({0,0,0});
    auto fixed_body=walker;fixed_body.position={0,0,0};fixed_body.rotation_locks=7;
    auto fixed_id=fixed_rotation.create(fixed_body);
    require(fixed_id&&fixed_rotation.set_angular_velocity(fixed_id,{3,3,3})&&fixed_rotation.apply_angular_impulse(fixed_id,{50,50,50})&&
        fixed_rotation.set_velocity(fixed_id,{2,0,1}),"all rotation axes locked, translation free");
    advance(fixed_rotation,60);
    const auto fixed_state=fixed_rotation.state(fixed_id);
    require(fixed_state&&fixed_state->rotation==Quaternion{}&&fixed_state->angular_velocity==Vec3{}&&fixed_state->position.x>1.8f&&fixed_state->position.z>.9f,
        "full rotation lock preserves orientation without freezing position");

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
