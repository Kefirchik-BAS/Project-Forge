#include <forge/ecs/archetype.hpp>
#include <forge/ecs/archetype_storage.hpp>
#include <forge/ecs/component_chunk.hpp>
#include <forge/ecs/component_registry.hpp>
#include <forge/ecs/world.hpp>
#include <forge/ecs/query.hpp>

#include <iostream>
#include <stdexcept>

namespace {

/// Collects ECS assertions and reports concise diagnostics without aborting independent cases.
class TestContext {
public:
    /// Records a failed assertion and prints its stable diagnostic label.
    void expect(const bool condition, const char* message) {
        if (!condition) {
            ++failures_;
            std::cerr << "FAILED: " << message << '\n';
        }
    }

    /// Returns the number of failed assertions collected by this process.
    [[nodiscard]] int failures() const noexcept { return failures_; }

private:
    int failures_{0};
};

struct Position { float x; float y; };
struct Velocity { float x; float y; };

/// Can deliberately fail copying to verify migration rollback preserves source data.
struct ThrowingComponent {
    static inline bool fail_copy{false};
    int value{0};

    /// Creates a source component value.
    explicit ThrowingComponent(const int initial) : value(initial) {}

    /// Copies unless the test has enabled deterministic failure injection.
    ThrowingComponent(const ThrowingComponent& other) : value(other.value) {
        if (fail_copy) throw std::runtime_error("injected component copy failure");
    }

    /// Moves a component without throwing.
    ThrowingComponent(ThrowingComponent&& other) noexcept : value(other.value) {}

    /// Releases the component value.
    ~ThrowingComponent() noexcept = default;
};

/// Tracks component object lifetime across chunk append, erase and destruction.
struct TrackedComponent {
    static inline int live_count{0};
    int value{0};

    /// Creates one tracked source component.
    explicit TrackedComponent(const int initial) : value(initial) { ++live_count; }

    /// Copy-constructs one tracked component value.
    TrackedComponent(const TrackedComponent& other) : value(other.value) { ++live_count; }

    /// Moves one tracked component without throwing.
    TrackedComponent(TrackedComponent&& other) noexcept : value(other.value) { ++live_count; }

    /// Releases one tracked component object.
    ~TrackedComponent() noexcept { --live_count; }
};

/// Verifies world identity, UUID identity, generation reuse and stale/cross-world rejection.
void test_entity_identity(TestContext& context) {
    forge::ecs::World first_world;
    forge::ecs::World second_world;
    const auto first = first_world.create_entity();
    context.expect(first.has_value() && first.value().is_valid(),
                   "A newly created entity has a valid world/index/generation handle.");
    if (!first) return;

    context.expect(first_world.is_alive(first.value()), "The creating World recognizes its entity handle.");
    context.expect(!second_world.is_alive(first.value()), "A different World rejects a cross-world entity handle.");
    const auto uuid = first_world.get_uuid(first.value());
    context.expect(uuid.has_value() && !uuid.value().is_nil(),
                   "Each entity has a stable non-nil UUID independent of its runtime handle.");

    context.expect(first_world.destroy_entity(first.value()).has_value(), "A live entity can be destroyed.");
    context.expect(!first_world.is_alive(first.value()), "Destroying an entity invalidates its prior generation handle.");
    const auto stale_destroy = first_world.destroy_entity(first.value());
    context.expect(!stale_destroy && stale_destroy.error().code == forge::core::ErrorCode::NotFound,
                   "A stale entity cannot be destroyed a second time.");

    const auto reused = first_world.create_entity();
    context.expect(reused.has_value(), "A destroyed entity slot can be reused.");
    if (reused) {
        context.expect(reused.value().index == first.value().index, "The World reuses the most recently freed entity slot.");
        context.expect(reused.value().generation != first.value().generation,
                       "Slot reuse advances generation and cannot revive an old handle.");
        context.expect(first_world.is_alive(reused.value()) && !first_world.is_alive(first.value()),
                       "Only the new generation remains alive.");
    }
    context.expect(first_world.entity_count() == 1, "World entity accounting remains correct across create/destroy/reuse.");
}

/// Verifies caller-supplied UUID uniqueness and terminal World disposal.
void test_world_uuid_and_disposal(TestContext& context) {
    forge::ecs::World world;
    const auto stable_uuid = forge::core::Uuid::generate_v7();
    const auto entity = world.create_entity(stable_uuid);
    context.expect(entity.has_value(), "A World can restore an entity using a supplied stable UUID.");
    const auto duplicate = world.create_entity(stable_uuid);
    context.expect(!duplicate && duplicate.error().code == forge::core::ErrorCode::AlreadyExists,
                   "Duplicate stable entity UUIDs are rejected.");
    context.expect(!world.create_entity(forge::core::Uuid::nil()), "Nil UUIDs cannot identify live entities.");

    const auto disposed = world.dispose();
    context.expect(disposed.has_value() && world.is_disposed(), "World disposal enters the terminal state.");
    context.expect(!entity || !world.is_alive(entity.value()), "World disposal invalidates every outstanding entity handle.");
    context.expect(!world.create_entity(), "Disposed Worlds reject new entity creation.");
    context.expect(world.dispose().has_value(), "World disposal is idempotent.");
}

/// Verifies stable component IDs, schema metadata and duplicate-registration rejection.
void test_component_registry(TestContext& context) {
    forge::ecs::ComponentRegistry registry;
    const auto position = registry.register_component<Position>({1001}, 1);
    context.expect(position.has_value(), "A component type registers with an explicit stable ID and schema.");
    if (position) {
        context.expect(position.value()->id.value == 1001 &&
                           position.value()->schema_version == 1 &&
                           position.value()->size == sizeof(Position) &&
                           position.value()->alignment == alignof(Position),
                       "Component metadata exposes stable identity, schema, size and alignment.");
    }

    if (position) {
        alignas(Position) unsigned char source_storage[sizeof(Position)]{};
        alignas(Position) unsigned char copy_storage[sizeof(Position)]{};
        alignas(Position) unsigned char move_storage[sizeof(Position)]{};
        auto* source = ::new (source_storage) Position{3.0F, 4.0F};
        position.value()->copy_construct(copy_storage, source);
        const auto* copied = reinterpret_cast<const Position*>(copy_storage);
        context.expect(copied->x == 3.0F && copied->y == 4.0F,
                       "Registered copy operation constructs a component in caller-provided aligned storage.");
        position.value()->move_construct(move_storage, copy_storage);
        const auto* moved = reinterpret_cast<const Position*>(move_storage);
        context.expect(moved->x == 3.0F && moved->y == 4.0F,
                       "Registered noexcept move operation transfers a component into aligned storage.");
        position.value()->destroy(move_storage);
        position.value()->destroy(copy_storage);
        position.value()->destroy(source);
    }

    const auto by_id = registry.find({1001});
    const auto by_type = registry.find<Position>();
    context.expect(by_id.has_value() && by_type.has_value() && by_id.value() == by_type.value(),
                   "Component descriptors can be resolved by stable ID and C++ type.");

    const auto duplicate_id = registry.register_component<Velocity>({1001}, 1);
    context.expect(!duplicate_id && duplicate_id.error().code == forge::core::ErrorCode::AlreadyExists,
                   "A stable component ID cannot be assigned to a second C++ type.");
    const auto duplicate_type = registry.register_component<Position>({1002}, 1);
    context.expect(!duplicate_type && duplicate_type.error().code == forge::core::ErrorCode::AlreadyExists,
                   "A C++ component type cannot be registered under multiple stable IDs.");
    const auto invalid_id = registry.register_component<Velocity>({0}, 1);
    context.expect(!invalid_id && invalid_id.error().code == forge::core::ErrorCode::InvalidArgument,
                   "Zero component IDs are rejected.");
    const auto invalid_schema = registry.register_component<Velocity>({1003}, 0);
    context.expect(!invalid_schema && invalid_schema.error().code == forge::core::ErrorCode::InvalidArgument,
                   "Zero component schema versions are rejected.");
    const auto missing = registry.find({9999});
    context.expect(!missing && missing.error().code == forge::core::ErrorCode::NotFound,
                   "Unknown component IDs return a typed not-found result.");
    context.expect(registry.size() == 1, "Rejected registrations do not mutate the registry.");
}


/// Verifies aligned chunk columns, bounded append, typed lookup and swap-remove compaction.
void test_component_chunk(TestContext& context) {
    forge::ecs::ComponentRegistry registry;
    const auto position = registry.register_component<Position>({2001}, 1);
    const auto velocity = registry.register_component<Velocity>({2002}, 1);
    context.expect(position.has_value() && velocity.has_value(),
                   "Chunk component types register before storage allocation.");
    if (!position || !velocity) return;

    auto duplicate_signature = forge::ecs::detail::ComponentChunk::create(
        {position.value(), position.value()}, 2);
    context.expect(!duplicate_signature &&
                       duplicate_signature.error().code == forge::core::ErrorCode::AlreadyExists,
                   "A chunk rejects duplicate component IDs in its signature.");

    auto created = forge::ecs::detail::ComponentChunk::create(
        {position.value(), velocity.value()}, 2);
    context.expect(created.has_value(), "A chunk allocates aligned columns for its archetype signature.");
    if (!created) return;
    auto& chunk = *created.value();

    Position first_position{1.0F, 2.0F};
    Velocity first_velocity{3.0F, 4.0F};
    Position second_position{5.0F, 6.0F};
    Velocity second_velocity{7.0F, 8.0F};
    const forge::ecs::Entity first_entity{{forge::core::Uuid::generate_v7()}, 0, 1};
    const forge::ecs::Entity second_entity{{forge::core::Uuid::generate_v7()}, 1, 1};

    const auto first_row = chunk.append(first_entity, {&first_position, &first_velocity});
    const auto duplicate_entity = chunk.append(first_entity, {&first_position, &first_velocity});
    context.expect(!duplicate_entity &&
                       duplicate_entity.error().code == forge::core::ErrorCode::AlreadyExists,
                   "A chunk rejects duplicate entity handles.");
    const auto second_row = chunk.append(second_entity, {&second_position, &second_velocity});
    context.expect(first_row.has_value() && second_row.has_value() && chunk.size() == 2,
                   "Chunk appends dense entity rows up to its fixed capacity.");
    context.expect(chunk.is_full(), "Chunk reports full capacity after its final row is inserted.");

    const auto* stored_position = static_cast<const Position*>(chunk.component_data({2001}, 1));
    context.expect(stored_position != nullptr && stored_position->x == 5.0F &&
                       stored_position->y == 6.0F,
                   "Stable component IDs resolve the correct aligned column value.");

    const auto overflow = chunk.append(
        forge::ecs::Entity{{forge::core::Uuid::generate_v7()}, 2, 1},
        {&first_position, &first_velocity});
    context.expect(!overflow &&
                       overflow.error().code == forge::core::ErrorCode::ResourceExhausted,
                   "A full chunk rejects further rows without changing its size.");

    context.expect(chunk.erase(0).has_value(), "A live row can be erased.");
    context.expect(chunk.size() == 1 && chunk.entity_at(0) == second_entity,
                   "Erasing a non-final row moves the last entity handle into the vacated row.");
    const auto* compacted_position = static_cast<const Position*>(chunk.component_data({2001}, 0));
    const auto* compacted_velocity = static_cast<const Velocity*>(chunk.component_data({2002}, 0));
    context.expect(compacted_position != nullptr && compacted_position->x == 5.0F &&
                       compacted_velocity != nullptr && compacted_velocity->y == 8.0F,
                   "Swap-remove compaction preserves every component value for the moved entity.");
    context.expect(!chunk.erase(1), "A row beyond the live range cannot be erased.");
    context.expect(chunk.component_data({9999}, 0) == nullptr,
                   "Unknown component IDs do not expose a column address.");
    context.expect(chunk.erase(0).has_value() && chunk.size() == 0,
                   "The final live row can be removed from a chunk.");
}

/// Verifies that removing a final row destroys its component objects exactly once.
void test_component_chunk_lifetimes(TestContext& context) {
    forge::ecs::ComponentRegistry registry;
    const auto tracked = registry.register_component<TrackedComponent>({3001}, 1);
    context.expect(tracked.has_value(), "A tracked component type can be registered.");
    if (!tracked) return;

    {
        TrackedComponent source{77};
        {
            auto created = forge::ecs::detail::ComponentChunk::create({tracked.value()}, 1);
            context.expect(created.has_value(), "A tracked component chunk can be allocated.");
            if (!created) return;
            const forge::ecs::Entity entity{{forge::core::Uuid::generate_v7()}, 3, 1};
            const auto inserted = created.value()->append(entity, {&source});
            context.expect(inserted.has_value() && TrackedComponent::live_count == 2,
                           "Appending creates one independently owned component instance.");
            const auto erased = created.value()->erase(0);
            context.expect(erased.has_value() && TrackedComponent::live_count == 1,
                           "Erasing the final row destroys its component immediately.");
        }
        context.expect(TrackedComponent::live_count == 1,
                       "Destroying an empty chunk does not destroy an already erased component twice.");
    }
    context.expect(TrackedComponent::live_count == 0,
                   "All tracked component instances are released exactly once.");
}


/// Verifies canonical archetype signatures, automatic chunk growth and erase relocation reporting.
void test_archetype(TestContext& context) {
    forge::ecs::ComponentRegistry registry;
    const auto position = registry.register_component<Position>({4001}, 1);
    const auto velocity = registry.register_component<Velocity>({4002}, 1);
    context.expect(position.has_value() && velocity.has_value(),
                   "Archetype component descriptors register successfully.");
    if (!position || !velocity) return;

    auto created = forge::ecs::detail::Archetype::create({velocity.value(), position.value()}, 2);
    context.expect(created.has_value(), "An archetype accepts an unordered descriptor list.");
    if (!created) return;
    auto& archetype = *created.value();
    context.expect(archetype.signature().size() == 2 &&
                       archetype.signature()[0].value == 4001 &&
                       archetype.signature()[1].value == 4002,
                   "Archetype signatures are sorted by stable component ID.");

    Position p1{1.0F, 2.0F}, p2{3.0F, 4.0F}, p3{5.0F, 6.0F};
    Velocity v1{7.0F, 8.0F}, v2{9.0F, 10.0F}, v3{11.0F, 12.0F};
    const forge::ecs::Entity e1{{forge::core::Uuid::generate_v7()}, 10, 1};
    const forge::ecs::Entity e2{{forge::core::Uuid::generate_v7()}, 11, 1};
    const forge::ecs::Entity e3{{forge::core::Uuid::generate_v7()}, 12, 1};

    const auto l1 = archetype.append(e1, {&p1, &v1});
    const auto l2 = archetype.append(e2, {&p2, &v2});
    const auto l3 = archetype.append(e3, {&p3, &v3});
    context.expect(l1 && l2 && l3 && archetype.chunk_count() == 2 && archetype.size() == 3,
                   "Appending beyond chunk capacity allocates a second chunk automatically.");
    if (!l1 || !l2 || !l3) return;
    context.expect(l1.value() == forge::ecs::detail::EntityLocation{0, 0} &&
                       l2.value() == forge::ecs::detail::EntityLocation{0, 1} &&
                       l3.value() == forge::ecs::detail::EntityLocation{1, 0},
                   "Entity locations identify dense rows across allocated chunks.");
    context.expect(archetype.entity_at(l3.value()) == e3,
                   "Entity lookup resolves the expected handle in a later chunk.");

    const auto duplicate = archetype.append(e1, {&p1, &v1});
    context.expect(!duplicate && duplicate.error().code == forge::core::ErrorCode::AlreadyExists,
                   "An entity cannot be inserted twice into one archetype.");
    const auto wrong_values = archetype.append(
        forge::ecs::Entity{{forge::core::Uuid::generate_v7()}, 13, 1}, {&p1});
    context.expect(!wrong_values && wrong_values.error().code == forge::core::ErrorCode::InvalidArgument,
                   "An append with a mismatched signature value count is rejected.");

    const auto erased = archetype.erase(l1.value());
    context.expect(erased && erased.value().entity_moved &&
                       erased.value().moved_entity == e2 &&
                       erased.value().moved_from == forge::ecs::detail::EntityLocation{0, 1},
                   "Erase reports the entity compacted from the last row into the removed location.");
    context.expect(archetype.entity_at({0, 0}) == e2 && archetype.size() == 2,
                   "Archetype compaction preserves dense entity storage and live counts.");
    const auto invalid_erase = archetype.erase({9, 0});
    context.expect(!invalid_erase && invalid_erase.error().code == forge::core::ErrorCode::NotFound,
                   "Invalid chunk coordinates are rejected without changing archetype state.");

    auto duplicate_signature = forge::ecs::detail::Archetype::create(
        {position.value(), position.value()}, 2);
    context.expect(!duplicate_signature &&
                       duplicate_signature.error().code == forge::core::ErrorCode::AlreadyExists,
                   "Duplicate component IDs are rejected in archetype signatures.");
}


/// Verifies entity indexing, swap-remove location repair and failure-atomic archetype migration.
void test_archetype_storage(TestContext& context) {
    forge::ecs::ComponentRegistry registry;
    const auto position = registry.register_component<Position>({5001}, 1);
    const auto velocity = registry.register_component<Velocity>({5002}, 1);
    const auto throwing = registry.register_component<ThrowingComponent>({5003}, 1);
    context.expect(position && velocity && throwing,
                   "Storage component descriptors register successfully.");
    if (!position || !velocity || !throwing) return;

    forge::ecs::ArchetypeStorage storage;
    Position first_position{1.0F, 2.0F}, second_position{3.0F, 4.0F};
    Velocity first_velocity{5.0F, 6.0F};
    ThrowingComponent fragile{77};
    const forge::ecs::Entity first{{forge::core::Uuid::generate_v7()}, 20, 1};
    const forge::ecs::Entity second{{forge::core::Uuid::generate_v7()}, 21, 1};

    const auto first_inserted = storage.set_components(
        first, {position.value()}, {{position.value()->id, &first_position}});
    const auto second_inserted = storage.set_components(
        second, {position.value()}, {{position.value()->id, &second_position}});
    context.expect(first_inserted && second_inserted && storage.size() == 2 &&
                       storage.archetype_count() == 1,
                   "Entities with equal signatures share one archetype.");
    if (!first_inserted || !second_inserted) return;

    const auto added = storage.set_components(
        first, {velocity.value(), position.value()}, {{velocity.value()->id, &first_velocity}});
    context.expect(added && storage.archetype_count() == 2,
                   "Adding a component migrates an entity to a new canonical archetype.");
    const auto* preserved = static_cast<const Position*>(storage.component_data(first, position.value()->id));
    const auto* added_velocity = static_cast<const Velocity*>(storage.component_data(first, velocity.value()->id));
    context.expect(preserved && preserved->x == 1.0F && added_velocity && added_velocity->y == 6.0F,
                   "Migration preserves existing values and copies the newly supplied component.");
    const auto* second_position_after_move =
        static_cast<const Position*>(storage.component_data(second, position.value()->id));
    context.expect(second_position_after_move && second_position_after_move->x == 3.0F,
                   "Source archetype swap-remove updates the location of the compacted entity.");

    ThrowingComponent::fail_copy = true;
    const auto failed = storage.set_components(
        first, {position.value(), throwing.value()}, {{throwing.value()->id, &fragile}});
    ThrowingComponent::fail_copy = false;
    context.expect(!failed && storage.contains(first) && storage.size() == 2,
                   "A failed destination copy leaves the entity indexed in its source archetype.");
    preserved = static_cast<const Position*>(storage.component_data(first, position.value()->id));
    context.expect(preserved && preserved->x == 1.0F &&
                       storage.component_data(first, velocity.value()->id) != nullptr,
                   "Failed migration preserves all source component values.");

    const auto removed_component = storage.set_components(first, {position.value()});
    context.expect(removed_component && storage.component_data(first, velocity.value()->id) == nullptr,
                   "Removing a component migrates the entity to the reduced signature.");
    preserved = static_cast<const Position*>(storage.component_data(first, position.value()->id));
    context.expect(preserved && preserved->y == 2.0F,
                   "Component removal preserves values shared by source and destination signatures.");

    context.expect(storage.erase(second).has_value() && !storage.contains(second),
                   "Entity removal erases its row and index entry.");
    context.expect(storage.erase(first).has_value() && storage.size() == 0,
                   "The final entity can be removed from archetype storage.");
}


/// Verifies that World owns component registration/storage and clears rows on entity/world disposal.
void test_world_component_storage(TestContext& context) {
    forge::ecs::World world;
    const auto position = world.register_component<Position>({6001}, 1);
    const auto entity = world.create_entity();
    context.expect(position && entity, "World registers component types and creates entities.");
    if (!position || !entity) return;

    Position initial{12.0F, 34.0F};
    const auto assigned = world.set_components(
        entity.value(), {position.value()}, {{position.value()->id, &initial}});
    const auto retrieved = world.get_component<Position>(entity.value());
    context.expect(assigned && retrieved && retrieved.value()->x == 12.0F &&
                       world.component_entity_count() == 1,
                   "World exposes typed component access backed by archetype storage.");

    forge::ecs::ComponentRegistry foreign_registry;
    const auto foreign_descriptor = foreign_registry.register_component<Position>({6001}, 1);
    const auto foreign_update = world.set_components(
        entity.value(), {foreign_descriptor.value()}, {{foreign_descriptor.value()->id, &initial}});
    context.expect(!foreign_update &&
                       foreign_update.error().code == forge::core::ErrorCode::InvalidArgument,
                   "World rejects component descriptors owned by another registry.");
    forge::ecs::World other_world;
    const auto foreign_entity = other_world.create_entity();
    const auto cross_world_update = world.set_components(
        foreign_entity.value(), {position.value()}, {{position.value()->id, &initial}});
    context.expect(!cross_world_update &&
                       cross_world_update.error().code == forge::core::ErrorCode::NotFound,
                   "World rejects structural changes for cross-world entity handles.");

    context.expect(world.destroy_entity(entity.value()).has_value() &&
                       world.component_entity_count() == 0,
                   "Destroying an entity removes its component row before its handle is recycled.");
    context.expect(!world.get_component<Position>(entity.value()),
                   "A destroyed entity cannot expose a stale component pointer.");

    const auto second = world.create_entity();
    context.expect(second.has_value(), "World remains usable after entity/component destruction.");
    if (!second) return;
    const auto second_assignment = world.set_components(
        second.value(), {position.value()}, {{position.value()->id, &initial}});
    context.expect(second_assignment && world.component_entity_count() == 1,
                   "A reused entity slot starts without stale component data.");

    context.expect(world.dispose().has_value() && world.component_entity_count() == 0,
                   "World disposal releases all component storage.");
    context.expect(!world.get_component<Position>(second.value()),
                   "World disposal invalidates component access along with entity handles.");
}


/// Verifies required/optional/excluded query semantics, bounds and generation-checked snapshots.
void test_world_queries(TestContext& context) {
    forge::ecs::World world;
    const auto position = world.register_component<Position>({7001}, 1);
    const auto velocity = world.register_component<Velocity>({7002}, 1);
    const auto first = world.create_entity();
    const auto second = world.create_entity();
    const auto third = world.create_entity();
    const auto fourth = world.create_entity();
    context.expect(position && velocity && first && second && third && fourth,
                   "Query fixture registers components and creates four entities.");
    if (!position || !velocity || !first || !second || !third || !fourth) return;

    Position p1{1.0F, 1.0F}, p2{2.0F, 2.0F};
    Velocity v1{3.0F, 3.0F}, v3{4.0F, 4.0F};
    context.expect(world.set_components(first.value(), {position.value()}, {{position.value()->id, &p1}}) &&
                       world.set_components(second.value(), {position.value()}, {{position.value()->id, &p2}}) &&
                       world.set_components(third.value(), {velocity.value()}, {{velocity.value()->id, &v3}}),
                   "Query fixture assigns distinct component signatures.");
    context.expect(world.set_components(
                       first.value(), {position.value(), velocity.value()},
                       {{velocity.value()->id, &v1}}).has_value(),
                   "Query fixture migrates one entity to a combined signature.");

    forge::ecs::EntityQuery required_position;
    required_position.required = {position.value()->id};
    const auto required_results = world.query(required_position);
    context.expect(required_results && required_results.value().size() == 2,
                   "Required filters include only entities containing every required component.");

    forge::ecs::EntityQuery optional_velocity = required_position;
    optional_velocity.optional = {velocity.value()->id};
    const auto optional_results = world.query(optional_velocity);
    context.expect(optional_results && optional_results.value().size() == 2,
                   "Optional filters do not exclude entities that lack the optional component.");

    forge::ecs::EntityQuery exclude_velocity = required_position;
    exclude_velocity.excluded = {velocity.value()->id};
    const auto excluded_results = world.query(exclude_velocity);
    context.expect(excluded_results && excluded_results.value().size() == 1 &&
                       excluded_results.value()[0] == second.value(),
                   "Excluded filters remove entities containing any excluded component.");

    forge::ecs::EntityQuery all_entities;
    const auto all_results = world.query(all_entities);
    context.expect(all_results && all_results.value().size() == 4,
                   "An empty query includes live entities even when they have no components.");

    all_entities.max_results = 2;
    const auto limited_results = world.query(all_entities);
    context.expect(!limited_results &&
                       limited_results.error().code == forge::core::ErrorCode::ResourceExhausted,
                   "Query snapshots fail rather than returning a silently truncated result.");

    forge::ecs::EntityQuery duplicate_query;
    duplicate_query.required = {position.value()->id, position.value()->id};
    const auto duplicate_results = world.query(duplicate_query);
    context.expect(!duplicate_results &&
                       duplicate_results.error().code == forge::core::ErrorCode::InvalidArgument,
                   "Duplicate component terms are rejected.");

    forge::ecs::EntityQuery overlap_query;
    overlap_query.required = {position.value()->id};
    overlap_query.excluded = {position.value()->id};
    const auto overlap_results = world.query(overlap_query);
    context.expect(!overlap_results &&
                       overlap_results.error().code == forge::core::ErrorCode::InvalidArgument,
                   "Required and excluded terms cannot overlap.");

    forge::ecs::EntityQuery unknown_query;
    unknown_query.required = {{7999}};
    const auto unknown_results = world.query(unknown_query);
    context.expect(!unknown_results &&
                       unknown_results.error().code == forge::core::ErrorCode::NotFound,
                   "Query terms must refer to component types registered by the World.");

    context.expect(world.destroy_entity(second.value()).has_value(),
                   "Query fixture can destroy a previously matched entity.");
    const auto after_destroy = world.query(required_position);
    context.expect(after_destroy && after_destroy.value().size() == 1 &&
                       after_destroy.value()[0] == first.value(),
                   "Subsequent query snapshots omit destroyed or stale entity handles.");
}


/// Verifies owned deferred values, failure-atomic command batches and safe-point entity destruction.
void test_world_command_buffer(TestContext& context) {
    forge::ecs::World world;
    const auto position = world.register_component<Position>({8001}, 1);
    const auto velocity = world.register_component<Velocity>({8002}, 1);
    const auto throwing = world.register_component<ThrowingComponent>({8003}, 1);
    const auto first = world.create_entity();
    const auto second = world.create_entity();
    context.expect(position && velocity && throwing && first && second,
                   "Command-buffer fixture registers components and creates entities.");
    if (!position || !velocity || !throwing || !first || !second) return;

    Position p1{1.0F, 2.0F}, p2{3.0F, 4.0F};
    Velocity queued_velocity{7.0F, 8.0F};
    ThrowingComponent queued_throwing{91};
    context.expect(world.set_components(
                       first.value(), {position.value()}, {{position.value()->id, &p1}}) &&
                       world.set_components(
                       second.value(), {position.value()}, {{position.value()->id, &p2}}),
                   "Command-buffer fixture assigns initial source components.");
    context.expect(world.start().has_value(),
                   "Command-buffer fixture starts the World before runtime structural commands.");

    const auto first_queued = world.queue_set_components(
        first.value(), {position.value(), velocity.value()},
        {{velocity.value()->id, &queued_velocity}});
    const auto second_queued = world.queue_set_components(
        second.value(), {position.value(), throwing.value()},
        {{throwing.value()->id, &queued_throwing}});
    queued_velocity.x = 100.0F;
    context.expect(first_queued && second_queued && world.pending_command_count() == 2,
                   "World queues structural changes and owns copied input values.");
    context.expect(!world.get_component<Velocity>(first.value()),
                   "Queued changes remain invisible until the safe-point commit.");

    ThrowingComponent::fail_copy = true;
    const auto failed_commit = world.commit_commands();
    ThrowingComponent::fail_copy = false;
    context.expect(!failed_commit && world.pending_command_count() == 2 &&
                       world.component_entity_count() == 2,
                   "A failed command leaves the original World state and pending batch intact.");
    context.expect(!world.get_component<Velocity>(first.value()) &&
                       !world.get_component<ThrowingComponent>(second.value()),
                   "No earlier command in a failed batch becomes visible.");

    const auto committed = world.commit_commands();
    const auto first_velocity = world.get_component<Velocity>(first.value());
    const auto second_throwing = world.get_component<ThrowingComponent>(second.value());
    context.expect(committed && world.pending_command_count() == 0 &&
                       first_velocity && first_velocity.value()->x == 7.0F &&
                       second_throwing && second_throwing.value()->value == 91,
                   "A successful retry applies the full batch using values copied when queued.");

    const auto destroy_queued = world.queue_destroy_entity(second.value());
    const auto direct_destroy = world.destroy_entity(second.value());
    context.expect(destroy_queued && !direct_destroy &&
                       direct_destroy.error().code == forge::core::ErrorCode::InvalidState,
                   "Immediate destruction is rejected while a destroy command is pending.");
    context.expect(world.commit_commands().has_value() && !world.is_alive(second.value()),
                   "A committed destroy command invalidates the entity and removes its components.");

    const forge::core::Uuid deferred_uuid = forge::core::Uuid::generate_v7();
    Position deferred_position{11.0F, 12.0F};
    ThrowingComponent deferred_throwing{123};
    const auto incomplete_create = world.queue_create_entity(
        deferred_uuid, {position.value(), throwing.value()},
        {{position.value()->id, &deferred_position}});
    context.expect(!incomplete_create &&
                       incomplete_create.error().code == forge::core::ErrorCode::InvalidArgument &&
                       world.pending_command_count() == 0 && world.entity_count() == 1,
                   "Deferred creation rejects missing initial component values and cancels its identity reservation.");
    const auto deferred = world.queue_create_entity(
        deferred_uuid, {position.value(), throwing.value()},
        {{position.value()->id, &deferred_position},
         {throwing.value()->id, &deferred_throwing}});
    const auto duplicate_reservation = world.queue_create_entity(
        deferred_uuid, {}, {});
    context.expect(deferred && !world.is_alive(deferred.value()) &&
                       !world.get_uuid(deferred.value()) &&
                       world.entity_count() == 1 && !duplicate_reservation &&
                       duplicate_reservation.error().code == forge::core::ErrorCode::AlreadyExists,
                   "Deferred creation reserves a unique identity without exposing a live entity before commit.");
    if (!deferred) return;

    ThrowingComponent::fail_copy = true;
    const auto failed_create_commit = world.commit_commands();
    ThrowingComponent::fail_copy = false;
    context.expect(!failed_create_commit && deferred && !world.is_alive(deferred.value()) &&
                       world.pending_command_count() == 1 && world.entity_count() == 1,
                   "A failed deferred creation commit preserves its reservation and the previous World state.");

    const auto created_commit = world.commit_commands();
    const auto deferred_position_value = deferred
        ? world.get_component<Position>(deferred.value())
        : forge::core::Result<const Position*>::failure(
              {forge::core::ErrorCode::InternalError, "test.ecs", "Deferred entity reservation failed."});
    const auto deferred_throwing_value = deferred
        ? world.get_component<ThrowingComponent>(deferred.value())
        : forge::core::Result<const ThrowingComponent*>::failure(
              {forge::core::ErrorCode::InternalError, "test.ecs", "Deferred entity reservation failed."});
    const auto deferred_uuid_value = deferred
        ? world.get_uuid(deferred.value())
        : forge::core::Result<forge::core::Uuid>::failure(
              {forge::core::ErrorCode::InternalError, "test.ecs", "Deferred entity reservation failed."});
    context.expect(created_commit && deferred && world.is_alive(deferred.value()) &&
                       world.entity_count() == 2 &&
                       deferred_position_value && deferred_position_value.value()->x == 11.0F &&
                       deferred_throwing_value && deferred_throwing_value.value()->value == 123 &&
                       deferred_uuid_value && deferred_uuid_value.value() == deferred_uuid,
                   "A successful retry activates the reserved handle with its copied initial components and stable UUID.");

    const forge::core::Uuid cancelled_uuid = forge::core::Uuid::generate_v7();
    const auto cancelled_reservation = world.queue_create_entity(cancelled_uuid, {}, {});
    context.expect(cancelled_reservation && !world.is_alive(cancelled_reservation.value()),
                   "A componentless deferred entity can be reserved.");
    if (!cancelled_reservation) return;
    world.clear_commands();
    context.expect(cancelled_reservation && !world.is_alive(cancelled_reservation.value()) &&
                       world.pending_command_count() == 0 && world.entity_count() == 2,
                   "Clearing commands cancels pending entity reservations and invalidates their handles.");
    const auto reused_reservation = world.queue_create_entity(cancelled_uuid, {}, {});
    context.expect(reused_reservation &&
                       reused_reservation.value().index == cancelled_reservation.value().index &&
                       reused_reservation.value().generation != cancelled_reservation.value().generation,
                   "A cancelled reservation can reuse its slot only with an advanced generation.");
    if (!reused_reservation) return;
    context.expect(world.commit_commands().has_value() && reused_reservation &&
                       world.is_alive(reused_reservation.value()),
                   "A componentless deferred entity becomes live after its successful commit.");

    const auto conflict_destroy = world.queue_destroy_entity(first.value());
    const auto conflict_set = world.queue_set_components(
        first.value(), {position.value(), velocity.value()});
    const auto conflicting_commit = world.commit_commands();
    context.expect(conflict_destroy && conflict_set && !conflicting_commit &&
                       conflicting_commit.error().code == forge::core::ErrorCode::InvalidArgument &&
                       world.is_alive(first.value()),
                   "Conflicting destroy and component commands reject the whole batch atomically.");
    world.clear_commands();
    context.expect(world.pending_command_count() == 0 && world.is_alive(first.value()),
                   "Clearing a rejected command batch preserves World state.");

    context.expect(world.queue_destroy_entity(first.value()).has_value() &&
                       world.queue_destroy_entity(deferred.value()).has_value() &&
                       world.queue_destroy_entity(reused_reservation.value()).has_value() &&
                       world.commit_commands().has_value() &&
                       world.entity_count() == 0 && world.component_entity_count() == 0,
                   "A final safe-point destroy removes all live entities and their component rows.");
}


/// Verifies legal World lifecycle transitions and their structural-operation gates.
void test_world_lifecycle(TestContext& context) {
    forge::ecs::World world;
    context.expect(world.state() == forge::ecs::WorldState::Created,
                   "A new World begins in Created.");
    context.expect(world.configure().has_value() &&
                       world.state() == forge::ecs::WorldState::Configured,
                   "A new World can be configured exactly once or idempotently.");
    context.expect(world.configure().has_value(),
                   "Configuring an already configured World is idempotent.");

    const auto position = world.register_component<Position>({9901}, 1);
    const auto entity = world.create_entity();
    Position initial{6.0F, 7.0F};
    const auto assigned = position && entity
        ? world.set_components(entity.value(), {position.value()}, {{position.value()->id, &initial}})
        : forge::core::Result<void>::failure(
              {forge::core::ErrorCode::InternalError, "test.lifecycle", "Setup failed."});
    context.expect(position && entity && assigned,
                   "A Configured World accepts component registration, entity creation and setup assignment.");

    context.expect(world.start().has_value() &&
                       world.state() == forge::ecs::WorldState::Running,
                   "A Configured World can transition to Running.");
    const auto blocked_create = world.create_entity();
    context.expect(!blocked_create &&
                       blocked_create.error().code == forge::core::ErrorCode::InvalidState,
                   "Direct entity creation is rejected while Running.");

    context.expect(world.pause().has_value() &&
                       world.state() == forge::ecs::WorldState::Paused,
                   "A Running World can pause.");
    const auto paused_commit = world.commit_commands();
    context.expect(!paused_commit &&
                       paused_commit.error().code == forge::core::ErrorCode::InvalidState,
                   "Structural commits are deferred while Paused.");
    context.expect(world.resume().has_value() &&
                       world.state() == forge::ecs::WorldState::Running,
                   "A Paused World can resume.");

    const auto pending_entity = world.queue_create_entity(
        std::vector<const forge::ecs::ComponentDescriptor*>{}, std::vector<forge::ecs::ComponentInput>{});
    context.expect(pending_entity && !world.is_alive(pending_entity.value()),
                   "A Running World can hold a reserved entity before shutdown.");
    const auto stopped = world.stop();
    context.expect(stopped &&
                       world.state() == forge::ecs::WorldState::Disposed &&
                       !world.is_alive(entity.value()) &&
                       pending_entity && !world.is_alive(pending_entity.value()) &&
                       world.pending_command_count() == 0 &&
                       world.entity_count() == 0 &&
                       world.component_entity_count() == 0,
                   "Stopping clears storage and pending reservations and invalidates every entity handle.");
    context.expect(world.stop().has_value() && world.dispose().has_value(),
                   "Stop and legacy dispose are idempotent after terminal disposal.");
    context.expect(!world.start() && !world.create_entity(),
                   "A Disposed World cannot restart or create new entities.");
}

} // namespace

/// Runs the isolated ECS identity, component-registration and chunk-storage test suite.
int main() {
    TestContext context;
    test_entity_identity(context);
    test_world_component_storage(context);
    test_world_queries(context);
    test_world_command_buffer(context);
    test_world_lifecycle(context);
    test_world_uuid_and_disposal(context);
    test_component_registry(context);
    test_component_chunk(context);
    test_component_chunk_lifetimes(context);
    test_archetype(context);
    test_archetype_storage(context);
    if (context.failures() != 0) {
        std::cerr << "Project Forge ECS tests: FAIL (" << context.failures() << " failures)\n";
        return 1;
    }
    std::cout << "Project Forge ECS tests: PASS\n";
    return 0;
}
