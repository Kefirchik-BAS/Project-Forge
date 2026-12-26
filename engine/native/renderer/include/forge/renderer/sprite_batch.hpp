#pragma once

#include <forge/renderer/renderer.hpp>

#include <algorithm>
#include <cmath>
#include <cstddef>
#include <limits>
#include <vector>

namespace forge::renderer::detail {

/// Returns true only when every possible rotated corner is safely outside the real backbuffer.
/// Invalid or potentially overflowing projections stay in the batch for the existing strict validation.
[[nodiscard]] inline bool sprite_outside_surface(const Sprite2D& sprite, const Camera2D& camera,
    std::uint32_t width, std::uint32_t height) noexcept {
    if (width == 0 || height == 0 || !std::isfinite(camera.x) || !std::isfinite(camera.y) ||
        !std::isfinite(camera.zoom) || camera.zoom <= 0 || !std::isfinite(sprite.x) || !std::isfinite(sprite.y) ||
        !std::isfinite(sprite.width) || !std::isfinite(sprite.height) || !std::isfinite(sprite.degrees) ||
        sprite.width <= 0 || sprite.height <= 0) return false;

    const double x = std::abs((static_cast<double>(sprite.x) - camera.x) * camera.zoom);
    const double y = std::abs((static_cast<double>(sprite.y) - camera.y) * camera.zoom);
    const double half_width = width * .5, half_height = height * .5;
    if (x <= half_width && y <= half_height) return false;
    // Half the sum of the sides bounds the radius for any rotation, avoiding trigonometry per rejected sprite.
    const double radius = (static_cast<double>(sprite.width) + sprite.height) * .5 * camera.zoom;
    constexpr double safe_projection = std::numeric_limits<float>::max() * .25;
    if ((x + radius) / half_width > safe_projection || (y + radius) / half_height > safe_projection) return false;
    // One pixel of slack protects clipping at a rounded projection boundary (mirror does not change geometry).
    return x > half_width + radius + 1.0 || y > half_height + radius + 1.0;
}

/// Uses the caller's validated span when already visible and sorted; otherwise reuses bounded scratch storage.
/// The original visible order is preserved for equal layers. Input and scratch must not alias.
[[nodiscard]] inline std::span<const Sprite2D> prepare_sprite_batch(std::span<const Sprite2D> input,
    const Camera2D& camera, std::uint32_t width, std::uint32_t height, std::vector<Sprite2D>& scratch) {
    scratch.clear();
    bool filtered = false, sorted = true, have_previous = false;
    std::int32_t previous = 0;
    for (std::size_t index = 0; index < input.size(); ++index) {
        const auto& sprite = input[index];
        if (sprite_outside_surface(sprite, camera, width, height)) {
            if (!filtered) {
                scratch.reserve(input.size());
                scratch.insert(scratch.end(), input.begin(), input.begin() + static_cast<std::ptrdiff_t>(index));
                filtered = true;
            }
            continue;
        }
        if (have_previous && sprite.layer < previous) sorted = false;
        previous = sprite.layer;
        have_previous = true;
        if (filtered) scratch.push_back(sprite);
    }
    if (!filtered && sorted) return input;
    if (!filtered) scratch.assign(input.begin(), input.end());
    if (!sorted) std::stable_sort(scratch.begin(), scratch.end(), [](const auto& a, const auto& b) {
        return a.layer < b.layer;
    });
    return scratch;
}

} // namespace forge::renderer::detail
