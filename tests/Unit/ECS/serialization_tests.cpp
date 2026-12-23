#include <forge/ecs/world.hpp>
#include <forge/ecs/system.hpp>

#include <bit>
#include <cstdint>
#include <iostream>
#include <limits>
#include <new>
#include <utility>
#include <vector>

namespace {

struct SerializablePosition {
    float x{0.0F};
    float y{0.0F};
};

struct PlainComponent {
    std::int32_t value{0};
};

/// Collects independent snapshot test failures without aborting later cases.
class TestContext {
public:
    /// Records a failed assertion with a concise stable label.
    void expect(const bool condition, const char* message) {
        if (!condition) {
            ++failures_;
            std::cerr << "FAILED: " << message << '\n';
        }
    }

    /// Returns the number of failed assertions.
    [[nodiscard]] int failures() const noexcept { return failures_; }

private:
    int failures_{0};
};

/// Serializes two IEEE-754 float values as explicit little-endian 32-bit words.
forge::core::Result<std::vector<std::byte>> serialize_position(const void* source) {
    static_assert(sizeof(float) == sizeof(std::uint32_t));
    static_assert(std::numeric_limits<float>::is_iec559);
    const auto& position = *static_cast<const SerializablePosition*>(source);
    std::vector<std::byte> bytes;
    bytes.reserve(8);
    for (const std::uint32_t value : {
             std::bit_cast<std::uint32_t>(position.x),
             std::bit_cast<std::uint32_t>(position.y)}) {
        for (unsigned shift = 0; shift < 32; shift += 8) {
            bytes.push_back(static_cast<std::byte>((value >> shift) & 0xFFU));
        }
    }
    return forge::core::Result<std::vector<std::byte>>::success(std::move(bytes));
}

/// Constructs a SerializablePosition from its explicit little-endian payload.
forge::core::Result<void> deserialize_position(
    void* destination, const std::byte* bytes, const std::size_t size) {
    if (destination == nullptr || bytes == nullptr || size != 8U) {
        return forge::core::Result<void>::failure(
            {forge::core::ErrorCode::InvalidArgument, "test.serialization",
             "SerializablePosition payload must contain exactly eight bytes."});
    }
    std::uint32_t values[2]{0, 0};
    for (std::size_t value_index = 0; value_index < 2; ++value_index) {
        for (unsigned byte_index = 0; byte_index < 4; ++byte_index) {
            values[value_index] |=
                static_cast<std::uint32_t>(
                    std::to_integer<std::uint8_t>(bytes[value_index * 4U + byte_index]))
                << (byte_index * 8U);
        }
    }
    ::new (destination) SerializablePosition{
        std::bit_cast<float>(values[0]), std::bit_cast<float>(values[1])};
    return forge::core::Result<void>::success();
}

/// Registers the stable test component and its explicit portable serialization contract.
forge::core::Result<const forge::ecs::ComponentDescriptor*> register_position(
    forge::ecs::World& world, const std::uint32_t schema_version = 1) {
    return world.register_component<SerializablePosition>(
        {9501}, schema_version, &serialize_position, &deserialize_position);
}

/// Verifies snapshot encode/decode, World restore and deterministic byte round-trip.
void test_snapshot_round_trip(TestContext& test) {
    forge::ecs::World source;
    const auto position = register_position(source);
    const auto componentless = source.create_entity();
    const auto positioned = source.create_entity();
    SerializablePosition value{12.5F, -3.25F};
    const auto assigned = position && positioned
        ? source.set_components(positioned.value(), {position.value()},
                                {{position.value()->id, &value}})
        : forge::core::Result<void>::failure(
              {forge::core::ErrorCode::InternalError, "test.serialization",
               "Snapshot source setup failed."});
    test.expect(position && componentless && positioned && assigned,
                "Snapshot source registers, creates and populates entities.");
    if (!position || !componentless || !positioned || !assigned) return;

    const auto source_snapshot = source.snapshot();
    test.expect(source_snapshot && source_snapshot.value().entities.size() == 2 &&
                    source_snapshot.value().entities[0].components.empty() &&
                    source_snapshot.value().entities[1].components.size() == 1,
                "A World snapshot includes componentless entities and explicit component payloads.");
    if (!source_snapshot) return;

    const auto encoded = source_snapshot.value().encode();
    test.expect(encoded.has_value(), "A valid World snapshot encodes to a bounded binary buffer.");
    if (!encoded) return;

    const auto decoded = forge::ecs::WorldSnapshot::decode(encoded.value());
    test.expect(decoded && decoded.value().entities.size() == 2 &&
                    decoded.value().entities[1].components[0].schema_version == 1,
                "The binary codec restores stable UUID, type ID and schema metadata.");
    if (!decoded) return;

    const auto reencoded = decoded.value().encode();
    test.expect(reencoded && reencoded.value() == encoded.value(),
                "Encoding after decoding produces identical deterministic bytes.");

    forge::ecs::World restored;
    const auto restored_position = register_position(restored);
    const auto started = restored.start();
    const auto restore_result = restored_position && started
        ? restored.restore_snapshot(decoded.value())
        : forge::core::Result<void>::failure(
              {forge::core::ErrorCode::InternalError, "test.serialization",
               "Snapshot destination setup failed."});
    test.expect(restore_result && restored.entity_count() == 2 &&
                    restored.component_entity_count() == 2,
                "A snapshot restores atomically into an empty Running World.");

    if (restore_result) {
        forge::ecs::EntityQuery query;
        query.required = {restored_position.value()->id};
        const auto matches = restored.query(query);
        const auto restored_uuid = matches && !matches.value().empty()
            ? restored.get_uuid(matches.value()[0])
            : forge::core::Result<forge::core::Uuid>::failure(
                  {forge::core::ErrorCode::NotFound, "test.serialization",
                   "Restored Position entity was not found."});
        const auto restored_value = matches && !matches.value().empty()
            ? restored.get_component<SerializablePosition>(matches.value()[0])
            : forge::core::Result<const SerializablePosition*>::failure(
                  {forge::core::ErrorCode::NotFound, "test.serialization",
                   "Restored Position entity was not found."});
        test.expect(restored_uuid && restored_uuid.value() == source.get_uuid(positioned.value()).value() &&
                        restored_value && restored_value.value()->x == 12.5F &&
                        restored_value.value()->y == -3.25F,
                    "Restored component values and stable entity UUIDs match the source World.");

        const auto restored_snapshot = restored.snapshot();
        const auto restored_bytes = restored_snapshot
            ? restored_snapshot.value().encode()
            : forge::core::Result<std::vector<std::byte>>::failure(
                  {forge::core::ErrorCode::InternalError, "test.serialization",
                   "Restored World snapshot failed."});
        test.expect(restored_bytes && restored_bytes.value() == encoded.value(),
                    "A restored World serializes back to the same canonical snapshot bytes.");
    }
}

/// Verifies corrupt input, duplicate records, missing serializers and schema mismatches are rejected.
void test_snapshot_validation_and_restore_rollback(TestContext& test) {
    forge::ecs::World source;
    const auto position = register_position(source);
    const auto componentless = source.create_entity();
    const auto positioned = source.create_entity();
    SerializablePosition value{1.0F, 2.0F};
    const auto assigned = position && positioned
        ? source.set_components(positioned.value(), {position.value()},
                                {{position.value()->id, &value}})
        : forge::core::Result<void>::failure(
              {forge::core::ErrorCode::InternalError, "test.serialization",
               "Snapshot source setup failed."});
    test.expect(position && componentless && positioned && assigned,
                "Validation source setup succeeds.");
    if (!position || !componentless || !positioned || !assigned) return;

    const auto snapshot = source.snapshot();
    const auto encoded = snapshot ? snapshot.value().encode()
                                  : forge::core::Result<std::vector<std::byte>>::failure(
                                        {forge::core::ErrorCode::InternalError, "test.serialization",
                                         "Snapshot encoding failed."});
    test.expect(encoded.has_value(), "Validation fixture snapshot encodes.");
    if (!encoded) return;

    auto corrupt_magic = encoded.value();
    corrupt_magic[0] = std::byte{0};
    test.expect(!forge::ecs::WorldSnapshot::decode(corrupt_magic),
                "The decoder rejects an invalid magic header.");

    auto truncated = encoded.value();
    truncated.pop_back();
    test.expect(!forge::ecs::WorldSnapshot::decode(truncated),
                "The decoder rejects truncated payload data.");

    auto trailing = encoded.value();
    trailing.push_back(std::byte{0});
    test.expect(!forge::ecs::WorldSnapshot::decode(trailing),
                "The decoder rejects trailing bytes.");

    forge::ecs::WorldSnapshot duplicate_uuid = snapshot.value();
    duplicate_uuid.entities.push_back(duplicate_uuid.entities.front());
    test.expect(!duplicate_uuid.validate(),
                "Snapshot validation rejects duplicate entity UUIDs.");

    forge::ecs::WorldSnapshot duplicate_component = snapshot.value();
    duplicate_component.entities[1].components.push_back(
        duplicate_component.entities[1].components.front());
    test.expect(!duplicate_component.validate(),
                "Snapshot validation rejects duplicate component type IDs.");

    forge::ecs::World missing_type;
    test.expect(missing_type.configure().has_value() && missing_type.start().has_value(),
                "Unknown-component destination starts.");
    const auto unknown_restore = missing_type.restore_snapshot(snapshot.value());
    test.expect(!unknown_restore &&
                    unknown_restore.error().code == forge::core::ErrorCode::NotFound &&
                    missing_type.entity_count() == 0 &&
                    missing_type.pending_command_count() == 0,
                "Unknown component types are rejected and earlier reservations are rolled back.");

    forge::ecs::World wrong_schema;
    const auto wrong_position = register_position(wrong_schema, 2);
    const auto wrong_started = wrong_schema.start();
    const auto schema_restore = wrong_position && wrong_started
        ? wrong_schema.restore_snapshot(snapshot.value())
        : forge::core::Result<void>::failure(
              {forge::core::ErrorCode::InternalError, "test.serialization",
               "Schema mismatch destination setup failed."});
    test.expect(!schema_restore &&
                    schema_restore.error().code == forge::core::ErrorCode::Unsupported &&
                    wrong_schema.entity_count() == 0 &&
                    wrong_schema.pending_command_count() == 0,
                "Schema mismatches reject restore without leaving partial entities.");

    forge::ecs::World no_serializer;
    const auto plain = no_serializer.register_component<PlainComponent>({9502}, 1);
    const auto plain_entity = no_serializer.create_entity();
    PlainComponent plain_value{42};
    const auto plain_assigned = plain && plain_entity
        ? no_serializer.set_components(plain_entity.value(), {plain.value()},
                                       {{plain.value()->id, &plain_value}})
        : forge::core::Result<void>::failure(
              {forge::core::ErrorCode::InternalError, "test.serialization",
               "Non-serializable source setup failed."});
    const auto unsupported_snapshot = no_serializer.snapshot();
    test.expect(plain && plain_entity && plain_assigned && !unsupported_snapshot &&
                    unsupported_snapshot.error().code == forge::core::ErrorCode::Unsupported,
                "Snapshot creation rejects component types without explicit serializer callbacks.");
}

/// Verifies snapshots are only taken at structural safe points and restores require an empty World.
void test_snapshot_safe_points(TestContext& test) {
    forge::ecs::World world;
    const auto position = register_position(world);
    const auto entity = world.create_entity();
    SerializablePosition value{3.0F, 4.0F};
    const auto assigned = position && entity
        ? world.set_components(entity.value(), {position.value()},
                               {{position.value()->id, &value}})
        : forge::core::Result<void>::failure(
              {forge::core::ErrorCode::InternalError, "test.serialization",
               "Safe-point source setup failed."});
    test.expect(position && entity && assigned && world.start().has_value(),
                "Safe-point fixture starts with a live entity.");
    if (!position || !entity || !assigned) return;

    const auto queued = world.queue_set_components(entity.value(), {position.value()}, {});
    const auto unsafe_snapshot = world.snapshot();
    test.expect(queued && !unsafe_snapshot &&
                    unsafe_snapshot.error().code == forge::core::ErrorCode::InvalidState,
                "Snapshot creation is rejected while structural commands are pending.");
    world.clear_commands();

    const auto snapshot = world.snapshot();
    test.expect(snapshot.has_value(), "Snapshot creation succeeds again after reaching a safe point.");
    if (!snapshot) return;
    const auto nonempty_restore = snapshot ? world.restore_snapshot(snapshot.value())
                                           : forge::core::Result<void>::failure(
                                                 {forge::core::ErrorCode::InternalError,
                                                  "test.serialization", "Snapshot fixture failed."});
    test.expect(!nonempty_restore &&
                    nonempty_restore.error().code == forge::core::ErrorCode::InvalidState,
                "Snapshot restore rejects a non-empty destination World.");

    forge::ecs::World callback_world;
    const auto callback_position = register_position(callback_world);
    const auto callback_started = callback_world.start();
    const auto empty_snapshot = callback_world.snapshot();
    test.expect(callback_position && callback_started && empty_snapshot &&
                    empty_snapshot.value().entities.empty(),
                "An empty Running World can be snapshotted before system execution.");

    bool callback_snapshot_rejected = false;
    bool callback_restore_rejected = false;
    forge::ecs::SystemScheduler scheduler;
    forge::ecs::SystemDescriptor unsafe_serialization;
    unsafe_serialization.name = "UnsafeSerialization";
    unsafe_serialization.phase = forge::ecs::SystemPhase::Update;
    unsafe_serialization.execute = [&](forge::ecs::SystemContext&) {
        const auto inside_snapshot = callback_world.snapshot();
        const auto inside_restore = callback_world.restore_snapshot(snapshot.value());
        callback_snapshot_rejected = !inside_snapshot &&
            inside_snapshot.error().code == forge::core::ErrorCode::InvalidState;
        callback_restore_rejected = !inside_restore &&
            inside_restore.error().code == forge::core::ErrorCode::InvalidState;
        return forge::core::Result<void>::success();
    };
    test.expect(scheduler.add_system(std::move(unsafe_serialization)).has_value(),
                "A system callback can register for serialization safe-point validation.");
    const auto phase = scheduler.run_phase(
        callback_world, forge::ecs::SystemPhase::Update, 0.016);
    test.expect(phase && callback_snapshot_rejected && callback_restore_rejected &&
                    callback_world.entity_count() == 0 &&
                    callback_world.pending_command_count() == 0,
                "World snapshot and restore APIs reject calls from inside callbacks without creating partial entities.");
}

} // namespace

/// Runs the isolated ECS serialization and restore tests.
int main() {
    TestContext test;
    test_snapshot_round_trip(test);
    test_snapshot_validation_and_restore_rollback(test);
    test_snapshot_safe_points(test);
    if (test.failures() != 0) {
        std::cerr << "Project Forge ECS serialization tests: FAIL ("
                  << test.failures() << " failures)\n";
        return 1;
    }
    std::cout << "Project Forge ECS serialization tests: PASS\n";
    return 0;
}
