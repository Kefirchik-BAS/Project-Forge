#pragma once

#include <cstdint>
#include <memory>
#include <string>
#include <thread>

namespace forge::renderer {

/// Describes the native display and window surface owned by the platform/editor layer.
struct NativeRenderSurface {
    void* display_handle{nullptr};
    void* window_handle{nullptr};
    std::uint32_t width{0};
    std::uint32_t height{0};
    bool vertical_sync{true};
    std::uint32_t clear_color_rgba{0x151E28FFU};
};

/// Owns the bgfx device and presents a cleared frame to one native window surface.
class BgfxRenderer final {
public:
    /// Creates and initializes the process-wide bgfx device for a valid native window surface.
    [[nodiscard]] static std::unique_ptr<BgfxRenderer> create(
        const NativeRenderSurface& surface,
        std::string& error_message);

    /// Releases the bgfx device and its process-wide ownership.
    ~BgfxRenderer();

    BgfxRenderer(const BgfxRenderer&) = delete;
    BgfxRenderer& operator=(const BgfxRenderer&) = delete;
    BgfxRenderer(BgfxRenderer&&) = delete;
    BgfxRenderer& operator=(BgfxRenderer&&) = delete;

    /// Resets the bgfx backbuffer after the native window surface changes size.
    [[nodiscard]] bool resize(std::uint32_t width, std::uint32_t height, std::string& error_message);

    /// Begins a frame by configuring the default view and scheduling its clear operation.
    [[nodiscard]] bool begin_frame(std::string& error_message);

    /// Submits the scheduled frame to bgfx and advances its internal frame index.
    [[nodiscard]] bool end_frame(std::string& error_message);

    /// Returns the renderer backend selected by bgfx for diagnostics.
    [[nodiscard]] const char* backend_name() const noexcept;

private:
    /// Captures the creating thread so surface and frame operations stay consistently ordered.
    explicit BgfxRenderer(const NativeRenderSurface& surface) noexcept;

    /// Rejects frame/device operations made from a thread other than the creation thread.
    [[nodiscard]] bool check_owner_thread(std::string& error_message) const;

    NativeRenderSurface surface_;
    std::thread::id owner_thread_;
    bool frame_active_{false};
    bool initialized_{false};
};

} // namespace forge::renderer
