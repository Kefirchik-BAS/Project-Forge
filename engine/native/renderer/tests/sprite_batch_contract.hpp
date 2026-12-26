#pragma once

#include <forge/renderer/sprite_batch.hpp>

#include <array>
#include <cmath>
#include <limits>
#include <numbers>
#include <stdexcept>

/// Device-independent regression oracle for native viewport filtering and stable painter order.
inline void verify_sprite_batch() {
    using namespace forge::renderer;
    using namespace forge::renderer::detail;
    const Camera2D camera{15, -20, 1.5F};
    constexpr std::uint32_t width = 800, height = 600;
    Sprite2D near{1, 15, -20, 64, 32, 45, -1};
    auto second = near; second.texture = 2; second.layer = 2; second.flip_x = true;
    auto third = second; third.texture = 3; third.additive = true;
    auto far = near; far.texture = 4; far.x = 4000;
    std::vector<Sprite2D> scratch;
    const std::array ordered{near, second, third};
    const auto original = prepare_sprite_batch(ordered, camera, width, height, scratch);
    if (original.data() != ordered.data() || original.size() != ordered.size() || !scratch.empty())
        throw std::runtime_error("Ordered visible batch copied");
    const std::array mixed{second, far, near, third};
    const auto result = prepare_sprite_batch(mixed, camera, width, height, scratch);
    if (result.size() != 3 || result[0].texture != 1 || result[1].texture != 2 || result[2].texture != 3 ||
        !result[1].flip_x || !result[2].additive) throw std::runtime_error("Culling or stable layer order changed");
    const auto capacity = scratch.capacity();
    const std::array ordered_filtered{near, far, second, third};
    const auto filtered = prepare_sprite_batch(ordered_filtered, camera, width, height, scratch);
    if (filtered.size() != 3 || filtered[2].texture != 3 || scratch.capacity() != capacity)
        throw std::runtime_error("Visible batch scratch was not reused");
    if (!prepare_sprite_batch(std::span<const Sprite2D>(&far, 1), camera, width, height, scratch).empty())
        throw std::runtime_error("Fully clipped batch was retained");

    // Independently project all four corners for thousands of sizes, positions, rotations and camera zooms.
    // The test rejects a false-negative whenever the exact rotated quad's AABB can touch the surface.
    for (int i = 0; i < 4000; ++i) {
        Camera2D view{float(i % 17 - 8), float(i % 19 - 9), float(i % 50 + 1) / 10};
        Sprite2D sprite{1, float((i * 73) % 1200 - 600), float((i * 97) % 900 - 450),
            float(i % 140 + 1), float(i % 107 + 1), float(i % 360), 0};
        const auto angle = static_cast<double>(sprite.degrees) * std::numbers::pi / 180;
        double min_x = std::numeric_limits<double>::infinity(), min_y = min_x;
        double max_x = -min_x, max_y = -min_y;
        for (const double x : {-0.5, 0.5}) for(const double y : {-0.5, 0.5}) {
            const double px = (static_cast<double>(sprite.x) - view.x + std::cos(angle) * x * sprite.width -
                std::sin(angle) * y * sprite.height) * view.zoom;
            const double py = (static_cast<double>(sprite.y) - view.y + std::sin(angle) * x * sprite.width +
                std::cos(angle) * y * sprite.height) * view.zoom;
            min_x = std::min(min_x, px); max_x = std::max(max_x, px);
            min_y = std::min(min_y, py); max_y = std::max(max_y, py);
        }
        if (sprite_outside_surface(sprite, view, width, height) && min_x <= width * .5 && max_x >= -(width * .5) &&
            min_y <= height * .5 && max_y >= -(height * .5)) throw std::runtime_error("Potentially visible rotated sprite was culled");
    }
    auto overflow = far; overflow.x = std::numeric_limits<float>::max();
    if (sprite_outside_surface(overflow, {0, 0, std::numeric_limits<float>::max()}, width, height) ||
        sprite_outside_surface(far, {0, 0, 0}, width, height))
        throw std::runtime_error("Culling bypassed overflow or invalid input validation");
}
