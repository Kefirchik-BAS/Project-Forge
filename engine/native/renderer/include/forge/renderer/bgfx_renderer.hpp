#pragma once

#include <forge/renderer/renderer.hpp>

#include <memory>
#include <string>
#include <thread>
#include <unordered_map>
#include <vector>

namespace forge::renderer {

/// Owns the bgfx device and presents a cleared frame to one native window surface.
class BgfxRenderer final : public Renderer {
public:
    /// Creates and initializes the process-wide bgfx device for a valid native window surface.
    [[nodiscard]] static std::unique_ptr<BgfxRenderer> create(
        const NativeRenderSurface& surface,
        std::string& error_message);

    /// Releases the bgfx device and its process-wide ownership.
    ~BgfxRenderer() override;

    /// Submits a single validated opaque 3D view using its own depth-tested pass.
    [[nodiscard]] bool draw_meshes(const Camera3D& camera, std::span<const Mesh3D> meshes,
        std::string& error_message) override;

    /// Validates the complete batch before submitting any GPU work.
    [[nodiscard]] bool draw_sprites(const Camera2D& camera, std::span<const Sprite2D> sprites,
        std::string& error_message) override;

    BgfxRenderer(const BgfxRenderer&) = delete;
    BgfxRenderer& operator=(const BgfxRenderer&) = delete;
    BgfxRenderer(BgfxRenderer&&) = delete;
    BgfxRenderer& operator=(BgfxRenderer&&) = delete;

    /// Resets the bgfx backbuffer after the native window surface changes size.
    [[nodiscard]] bool resize(std::uint32_t width, std::uint32_t height, std::string& error_message) override;

    /// Begins a frame by configuring the default view and scheduling its clear operation.
    [[nodiscard]] bool begin_frame(std::string& error_message) override;

    /// Submits the scheduled frame to bgfx and advances its internal frame index.
    [[nodiscard]] bool end_frame(std::string& error_message) override;

    /// Queues one bounded debug-text line while a frame is active.
    [[nodiscard]] bool draw_debug_text(
        std::uint16_t x, std::uint16_t y, std::uint8_t attribute,
        std::string_view text, std::string& error_message) override;

    /// Uploads a bounded RGBA8 image into an opaque bgfx texture resource.
    [[nodiscard]] bool create_texture_rgba8(
        std::uint32_t width, std::uint32_t height, const std::uint8_t* pixels,
        std::uint64_t pixel_bytes, std::uint64_t& out_texture, std::string& error_message) override;

    /// Destroys one texture owned by this renderer after validating its opaque identifier.
    [[nodiscard]] bool destroy_texture(
        std::uint64_t texture, std::string& error_message) override;

    /// Returns whether the current caller owns the graphics API thread.
    [[nodiscard]] bool is_owner_thread() const noexcept override;

    /// Returns the renderer backend selected by bgfx for diagnostics.
    [[nodiscard]] const char* backend_name() const noexcept override;

private:
    /// Captures the creating thread so surface and frame operations stay consistently ordered.
    explicit BgfxRenderer(const NativeRenderSurface& surface) noexcept;

    /// Rejects frame/device operations made from a thread other than the creation thread.
    [[nodiscard]] bool check_owner_thread(std::string& error_message) const;

    NativeRenderSurface surface_;
    std::thread::id owner_thread_;
    bool frame_active_{false};
    bool initialized_{false};
    bool mesh_submitted_{false};
    std::uint16_t mesh_program_{0xFFFFU};
    std::uint16_t program_{0xFFFFU};
    std::uint16_t sampler_{0xFFFFU};
    std::unordered_map<std::uint64_t, std::uint16_t> textures_;
    std::vector<Sprite2D> sprite_scratch_; // Owner-thread storage reused only when filtering or sorting is needed.
};

} // namespace forge::renderer
