#include "runtime_components.hpp"

#include <algorithm>
#include <bit>
#include <iostream>

namespace {
using namespace forge::abi::runtime;

/// Configure the same component descriptors that ABI Worlds use.
bool register_world(forge::ecs::World& world, const forge::ecs::ComponentDescriptor*& three) {
    const forge::ecs::ComponentDescriptor* two = nullptr;
    const forge::ecs::ComponentDescriptor* sprite = nullptr;
    return world.configure() && register_runtime_components(world,two,sprite,three) &&
        two->id == kTransform2DTypeId && sprite->id == kSprite2DTypeId && three->id == kTransform3DTypeId && world.start();
}

/// Verify real snapshot encode/restore, byte layout, and atomic rejection of malformed 3D data.
bool verify_snapshot() {
    forge::ecs::World source;
    const forge::ecs::ComponentDescriptor* descriptor = nullptr;
    if (!register_world(source,descriptor)) return false;
    const auto uuid = forge::core::Uuid::generate_v7();
    Transform3DComponent t{1.25,-2,3,10,20,-30,.5,2,4};
    const auto queued = source.queue_create_entity(uuid,{descriptor},{{descriptor->id,&t}});
    if (!queued || !source.commit_commands()) return false;
    const auto snapshot = source.snapshot();
    if (!snapshot || snapshot.value().entities.size()!=1 ||
        snapshot.value().entities.front().uuid!=uuid || snapshot.value().entities.front().components.size()!=1) return false;
    const auto& component = snapshot.value().entities.front().components.front();
    if (component.type_id != kTransform3DTypeId || component.schema_version!=1 || component.payload.size()!=72) return false;
    const auto bits=std::bit_cast<std::uint64_t>(1.25);
    for(std::size_t i=0;i<8;i++)
        if(component.payload[i]!=static_cast<std::byte>((bits>>(i*8U))&0xffU)) return false;
    const auto encoded = snapshot.value().encode();
    if (!encoded) return false;
    const auto decoded = forge::ecs::WorldSnapshot::decode(encoded.value());
    if (!decoded) return false;
    forge::ecs::World restored;
    const forge::ecs::ComponentDescriptor* restored_descriptor=nullptr;
    if (!register_world(restored,restored_descriptor)) return false;
    auto broken=decoded.value();
    broken.entities[0].components[0].payload.pop_back();
    if (restored.restore_snapshot(broken) || restored.entity_count()!=0) return false;
    broken=decoded.value();
    // Turning the first scale into zero must fail even though the payload length is correct.
    std::fill_n(broken.entities[0].components[0].payload.begin()+48,8,std::byte{0});
    if (restored.restore_snapshot(broken) || restored.entity_count()!=0) return false;
    broken=decoded.value();broken.entities[0].components[0].schema_version=2;
    if(restored.restore_snapshot(broken)||restored.entity_count()!=0) return false;
    if (!restored.restore_snapshot(decoded.value()) || restored.entity_count()!=1) return false;
    forge::ecs::EntityQuery query;query.required={restored_descriptor->id};
    const auto found=restored.query(query);
    if (!found || found.value().size()!=1) return false;
    const auto value=restored.get_component<Transform3DComponent>(found.value().front());
    const auto identity=restored.get_uuid(found.value().front());
    if (!value || !identity || identity.value()!=uuid || value.value()->position_x!=1.25 ||
        value.value()->rotation_z_degrees!=-30 || value.value()->scale_x!=.5 || value.value()->scale_z!=4) return false;
    const auto restored_snapshot=restored.snapshot();
    if (!restored_snapshot) return false;
    const auto reencoded=restored_snapshot.value().encode();
    return reencoded && reencoded.value()==encoded.value();
}
}

int main() {
    if (!verify_snapshot()) {
        std::cerr << "Transform3D snapshot/restore contract failed\n";
        return 1;
    }
    std::cout << "Transform3D 72-byte ECS snapshot and atomic malformed restore: PASS\n";
    return 0;
}
