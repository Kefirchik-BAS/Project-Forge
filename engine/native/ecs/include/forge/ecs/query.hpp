#pragma once

#include <forge/ecs/component_registry.hpp>
#include <forge/ecs/entity.hpp>

#include <cstddef>
#include <vector>

namespace forge::ecs {

/// Describes a bounded entity selection using required, optional and excluded component types.
struct EntityQuery {
    static constexpr std::size_t kMaximumTerms = 256;
    static constexpr std::size_t kMaximumResults = 1'000'000;
    static constexpr std::size_t kMaximumScannedEntities = 10'000'000;
    static constexpr std::size_t kDefaultMaximumResults = 100'000;

    std::vector<ComponentTypeId> required;
    std::vector<ComponentTypeId> optional;
    std::vector<ComponentTypeId> excluded;
    std::size_t max_results{kDefaultMaximumResults};
};

} // namespace forge::ecs
