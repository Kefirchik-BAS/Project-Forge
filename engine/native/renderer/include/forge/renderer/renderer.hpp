#pragma once

#include <forge/renderer/mesh3d.hpp>

#include <cstdint>
#include <memory>
#include <span>
#include <string>
#include <string_view>

namespace forge::renderer {

/// Centered 2D view with positive Y down and zoom in pixels per world unit.
struct Camera2D {
    float x{}, y{}, zoom{1.0F};
};

/// Center-pivot quad with clockwise rotation, straight-alpha RGBA tint and stable layer order.
struct Sprite2D {
    std::uint64_t texture{};
    float x{}, y{}, width{1.0F}, height{1.0F}, degrees{};
    std::int32_t layer{};
    std::uint32_t rgba{0xFFFFFFFFU};
    float u0{}, v0{}, u1{1.0F}, v1{1.0F}; // normalized top-left / bottom-right texture region
    bool flip_x{}, flip_y{}; // mirror texture axes before center-pivot rotation
    bool additive{}; // source RGB times alpha plus destination RGB
};

/// Describes the native display and window surface owned by the platform/editor layer.
struct NativeRenderSurface {
    void* display_handle{nullptr};
    void* window_handle{nullptr};
    std::uint32_t width{0};
    std::uint32_t height{0};
    bool vertical_sync{true};
    std::uint32_t clear_color_rgba{0x151E28FFU};
};

/// Backend-neutral frame and surface operations exposed to Engine Host.
class Renderer {
public:
    /// Releases the active graphics device and its resources.
    virtual ~Renderer() = default;

    /// Submits at most one opaque, depth-tested 3D mesh batch per frame, below all 2D sprites.
    [[nodiscard]] virtual bool draw_meshes(const Camera3D& camera, std::span<const Mesh3D> meshes,
        std::string& error_message) = 0;

    /// Submits one ordered batch of up to 4096 sprites within the active frame.
    [[nodiscard]] virtual bool draw_sprites(const Camera2D& camera, std::span<const Sprite2D> sprites,
        std::string& error_message) = 0;

    /// Resizes the active backbuffer to match the native window surface.
    [[nodiscard]] virtual bool resize(std::uint32_t width, std::uint32_t height, std::string& error_message) = 0;

    /// Begins a frame and schedules the configured default view clear.
    [[nodiscard]] virtual bool begin_frame(std::string& error_message) = 0;

    /// Submits the active frame to the graphics backend.
    [[nodiscard]] virtual bool end_frame(std::string& error_message) = 0;

    /// Queues one bounded debug-text line into the active frame for backend diagnostics.
    [[nodiscard]] virtual bool draw_debug_text(
        std::uint16_t x, std::uint16_t y, std::uint8_t attribute,
        std::string_view text, std::string& error_message) = 0;

    /// Uploads tightly packed RGBA8 pixels and returns a backend-neutral resource identifier.
    [[nodiscard]] virtual bool create_texture_rgba8(
        std::uint32_t width, std::uint32_t height, const std::uint8_t* pixels,
        std::uint64_t pixel_bytes, std::uint64_t& out_texture, std::string& error_message) = 0;

    /// Releases a texture created by this Renderer instance.
    [[nodiscard]] virtual bool destroy_texture(
        std::uint64_t texture, std::string& error_message) = 0;

    /// Returns whether the current caller owns the graphics API thread.
    [[nodiscard]] virtual bool is_owner_thread() const noexcept = 0;

    /// Returns the selected backend name for diagnostics and editor status.
    [[nodiscard]] virtual const char* backend_name() const noexcept = 0;
};

/// Creates the configured backend without exposing backend-specific types to Engine Host.
[[nodiscard]] std::unique_ptr<Renderer> create_renderer(
    const NativeRenderSurface& surface,
    std::string& error_message);

} // namespace forge::renderer
