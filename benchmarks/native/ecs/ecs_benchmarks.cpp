#include <forge/ecs/system.hpp>
#include <forge/ecs/world.hpp>

#include <algorithm>
#include <chrono>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <cstdlib>
#include <iomanip>
#include <iostream>
#include <limits>
#include <stdexcept>
#include <string>
#include <utility>
#include <vector>

namespace {

struct Position {
    float x{0.0F};
    float y{0.0F};
};

struct Velocity {
    float x{0.0F};
    float y{0.0F};
};

struct Category {
    std::uint32_t value{0};
};

struct Options {
    std::size_t entities{50'000};
    std::size_t samples{25};
    std::size_t iterations{10};
};

struct BenchmarkStats {
    double median_microseconds{0.0};
    double p95_microseconds{0.0};
    std::size_t sink{0};
};

/// Parses a positive bounded integer from one command-line option.
[[nodiscard]] bool parse_size(
    const char* text, const std::size_t maximum, std::size_t& output) noexcept {
    if (text == nullptr || *text == '\0' || *text == '-') return false;
    char* end = nullptr;
    const unsigned long long parsed = std::strtoull(text, &end, 10);
    if (end == text || *end != '\0' || parsed == 0 || parsed > maximum) return false;
    output = static_cast<std::size_t>(parsed);
    return true;
}

/// Reads the optional dataset, sample and iteration counts with strict upper bounds.
[[nodiscard]] bool parse_options(const int argc, char** argv, Options& options) noexcept {
    for (int index = 1; index < argc; ++index) {
        const std::string argument{argv[index]};
        if (argument == "--entities" && index + 1 < argc) {
            if (!parse_size(argv[++index], 1'000'000, options.entities)) return false;
        } else if (argument == "--samples" && index + 1 < argc) {
            if (!parse_size(argv[++index], 1'000, options.samples)) return false;
        } else if (argument == "--iterations" && index + 1 < argc) {
            if (!parse_size(argv[++index], 100'000, options.iterations)) return false;
        } else if (argument == "--help") {
            std::cout << "Usage: forge_ecs_benchmarks [--entities N] [--samples N] [--iterations N]\n";
            return false;
        } else {
            return false;
        }
    }
    return true;
}

/// Measures per-operation latency and reports median/p95 across independent samples.
template <typename TFunction>
[[nodiscard]] BenchmarkStats measure(
    const std::size_t samples, const std::size_t iterations, TFunction&& operation) {
    std::vector<double> durations;
    durations.reserve(samples);
    std::size_t sink = 0;
    for (std::size_t sample = 0; sample < samples; ++sample) {
        const auto started = std::chrono::steady_clock::now();
        for (std::size_t iteration = 0; iteration < iterations; ++iteration) {
            sink += operation();
        }
        const auto finished = std::chrono::steady_clock::now();
        const double elapsed = std::chrono::duration<double, std::micro>(
            finished - started).count();
        durations.push_back(elapsed / static_cast<double>(iterations));
    }
    std::sort(durations.begin(), durations.end());
    const std::size_t p95_index = std::min(
        durations.size() - 1,
        static_cast<std::size_t>(std::ceil(static_cast<double>(durations.size()) * 0.95)) - 1U);
    return BenchmarkStats{
        durations[durations.size() / 2], durations[p95_index], sink};
}

/// Emits one machine-readable benchmark result as a JSON object.
void print_result(
    const char* name, const Options& options, const BenchmarkStats& stats) {
    std::cout << "{\"benchmark\":\"" << name
              << "\",\"entities\":" << options.entities
              << ",\"samples\":" << options.samples
              << ",\"iterations\":" << options.iterations
              << ",\"median_us\":" << std::fixed << std::setprecision(3)
              << stats.median_microseconds
              << ",\"p95_us\":" << stats.p95_microseconds
              << ",\"sink\":" << stats.sink << "}\n";
}

/// Converts a failed typed result into a setup/runtime exception for this standalone tool.
template <typename TResult>
void require_success(const TResult& result, const char* operation) {
    if (!result) {
        throw std::runtime_error(std::string(operation) + ": " + result.error().message);
    }
}

/// Builds a mixed-signature World and measures archetype queries and component reads.
void benchmark_queries(const Options& options) {
    forge::ecs::World world;
    const auto position = world.register_component<Position>({0xA001}, 1);
    const auto velocity = world.register_component<Velocity>({0xA002}, 1);
    const auto category = world.register_component<Category>({0xA003}, 1);
    require_success(position, "register Position");
    require_success(velocity, "register Velocity");
    require_success(category, "register Category");

    for (std::size_t index = 0; index < options.entities; ++index) {
        const auto entity = world.create_entity();
        require_success(entity, "create benchmark entity");
        Position position_value{static_cast<float>(index), static_cast<float>(index % 97U)};
        Velocity velocity_value{0.5F, -0.25F};
        Category category_value{static_cast<std::uint32_t>(index % 8U)};

        if (index % 10U < 5U) {
            require_success(world.set_components(
                entity.value(), {position.value(), velocity.value()},
                {{position.value()->id, &position_value},
                 {velocity.value()->id, &velocity_value}}),
                "assign Position and Velocity");
        } else if (index % 10U < 8U) {
            require_success(world.set_components(
                entity.value(), {position.value()},
                {{position.value()->id, &position_value}}),
                "assign Position");
        } else {
            require_success(world.set_components(
                entity.value(), {category.value()},
                {{category.value()->id, &category_value}}),
                "assign Category");
        }
    }
    require_success(world.start(), "start query benchmark World");

    forge::ecs::EntityQuery required_position;
    required_position.required = {position.value()->id};
    required_position.max_results = options.entities;

    forge::ecs::EntityQuery all_entities;
    all_entities.max_results = options.entities;

    forge::ecs::EntityQuery position_without_velocity;
    position_without_velocity.required = {position.value()->id};
    position_without_velocity.excluded = {velocity.value()->id};
    position_without_velocity.max_results = options.entities;

    const auto required_stats = measure(options.samples, options.iterations, [&]() {
        const auto result = world.query(required_position);
        require_success(result, "query required Position");
        return result.value().size();
    });
    print_result("query.required.position", options, required_stats);

    const auto all_stats = measure(options.samples, options.iterations, [&]() {
        const auto result = world.query(all_entities);
        require_success(result, "query all entities");
        return result.value().size();
    });
    print_result("query.without_required_terms", options, all_stats);

    const auto excluded_stats = measure(options.samples, options.iterations, [&]() {
        const auto result = world.query(position_without_velocity);
        require_success(result, "query Position excluding Velocity");
        return result.value().size();
    });
    print_result("query.required_position.excluded_velocity", options, excluded_stats);

    const auto read_stats = measure(options.samples, options.iterations, [&]() {
        const auto result = world.query(required_position);
        require_success(result, "query Position for component reads");
        std::size_t read_count = 0;
        for (const forge::ecs::Entity entity : result.value()) {
            const auto component = world.get_component<Position>(entity);
            require_success(component, "read Position");
            read_count += static_cast<std::size_t>(
                component.value()->x >= 0.0F || component.value()->x < 0.0F);
        }
        return read_count;
    });
    print_result("query_and_typed_component_reads", options, read_stats);
}

/// Measures bounded deferred create/destroy commits on a small isolated World.
void benchmark_create_destroy(const Options& options) {
    forge::ecs::World world;
    const auto position = world.register_component<Position>({0xA101}, 1);
    require_success(position, "register structural Position");
    require_success(world.start(), "start structural benchmark World");

    const std::size_t iterations = std::max<std::size_t>(1, options.iterations / 5U);
    const auto stats = measure(options.samples, iterations, [&]() {
        Position value{1.0F, 2.0F};
        const auto entity = world.queue_create_entity(
            {position.value()}, {{position.value()->id, &value}});
        require_success(entity, "queue deferred entity creation");
        require_success(world.commit_commands(), "commit deferred entity creation");
        require_success(world.queue_destroy_entity(entity.value()), "queue entity destruction");
        require_success(world.commit_commands(), "commit entity destruction");
        return world.entity_count() + 2U;
    });
    Options display = options;
    display.entities = 1;
    display.iterations = iterations;
    print_result("structural.deferred_create_destroy_pair", display, stats);
}

/// Measures component-signature migration commits on a one-entity World.
void benchmark_component_migration(const Options& options) {
    forge::ecs::World world;
    const auto position = world.register_component<Position>({0xA201}, 1);
    const auto velocity = world.register_component<Velocity>({0xA202}, 1);
    require_success(position, "register migration Position");
    require_success(velocity, "register migration Velocity");
    const auto entity = world.create_entity();
    require_success(entity, "create migration entity");
    Position position_value{4.0F, 5.0F};
    require_success(world.set_components(
        entity.value(), {position.value()}, {{position.value()->id, &position_value}}),
        "assign migration Position");
    require_success(world.start(), "start migration benchmark World");

    const std::size_t iterations = std::max<std::size_t>(1, options.iterations / 5U);
    const auto stats = measure(options.samples, iterations, [&]() {
        Velocity velocity_value{0.1F, 0.2F};
        require_success(world.queue_set_components(
            entity.value(), {position.value(), velocity.value()},
            {{velocity.value()->id, &velocity_value}}),
            "queue component addition");
        require_success(world.commit_commands(), "commit component addition");
        require_success(world.queue_set_components(
            entity.value(), {position.value()}, {}),
            "queue component removal");
        require_success(world.commit_commands(), "commit component removal");
        return world.component_entity_count();
    });
    Options display = options;
    display.entities = 1;
    display.iterations = iterations;
    print_result("structural.component_signature_migration_pair", display, stats);
}

/// Measures sequential system callback and phase-barrier overhead.
void benchmark_scheduler(const Options& options) {
    forge::ecs::World world;
    require_success(world.configure(), "configure scheduler benchmark World");
    require_success(world.start(), "start scheduler benchmark World");
    forge::ecs::SystemScheduler scheduler;
    std::size_t callback_count = 0;
    forge::ecs::SystemDescriptor descriptor;
    descriptor.name = "BenchmarkNoOp";
    descriptor.phase = forge::ecs::SystemPhase::Update;
    descriptor.execute = [&callback_count](forge::ecs::SystemContext&) {
        ++callback_count;
        return forge::core::Result<void>::success();
    };
    require_success(scheduler.add_system(std::move(descriptor)), "register benchmark system");

    const auto stats = measure(options.samples, options.iterations, [&]() {
        require_success(scheduler.run_phase(world, forge::ecs::SystemPhase::Update, 0.016),
                        "run benchmark system phase");
        return callback_count;
    });
    Options display = options;
    display.entities = 0;
    print_result("scheduler.single_noop_system_phase", display, stats);
}

} // namespace

/// Runs the opt-in ECS microbenchmark suite and emits JSON-lines results.
int main(const int argc, char** argv) {
    Options options;
    if (!parse_options(argc, argv, options)) {
        return argc > 1 && std::string{argv[1]} == "--help" ? 0 : 2;
    }
    try {
        benchmark_queries(options);
        benchmark_create_destroy(options);
        benchmark_component_migration(options);
        benchmark_scheduler(options);
    } catch (const std::exception& exception) {
        std::cerr << "ECS benchmark failed: " << exception.what() << '\n';
        return 1;
    }
    return 0;
}
