#include <forge/renderer/bgfx_renderer.hpp>

#include <bgfx/bgfx.h>
#include <bgfx/platform.h>

#include <limits>
#include <mutex>
#include <utility>

namespace forge::renderer {
namespace {

/// Serializes bgfx's process-wide singleton ownership across renderer instances.
std::mutex g_renderer_mutex;
bool g_renderer_active = false;

/// Validates dimensions before passing them to bgfx's backbuffer API.
[[nodiscard]] bool is_valid_extent(const std::uint32_t width, const std::uint32_t height) noexcept {
    return width > 0 && height > 0 && width <= 16384 && height <= 16384;
}

} // namespace

BgfxRenderer::BgfxRenderer(const NativeRenderSurface& surface) noexcept
    : surface_(surface),
      owner_thread_(std::this_thread::get_id()) {
}

std::unique_ptr<BgfxRenderer> BgfxRenderer::create(
    const NativeRenderSurface& surface,
    std::string& error_message) {
    if (surface.window_handle == nullptr || !is_valid_extent(surface.width, surface.height)) {
        error_message = "Renderer requires a native window handle and dimensions between 1 and 16384.";
        return {};
    }

#if defined(_WIN32)
    // Windows uses HWND as nwh; no separate native display handle is required.
    bgfx::PlatformData platform_data{};
    platform_data.nwh = surface.window_handle;
    bgfx::setPlatformData(platform_data);
#elif defined(__linux__)
    // Linux currently supports X11 only; the platform layer must supply Display* and Window.
    if (surface.display_handle == nullptr) {
        error_message = "The initial Linux bgfx backend requires an X11 Display* handle.";
        return {};
    }
    bgfx::PlatformData platform_data{};
    platform_data.ndt = surface.display_handle;
    platform_data.nwh = surface.window_handle;
    bgfx::setPlatformData(platform_data);
#else
    error_message = "The bgfx native surface adapter is not implemented for this platform yet.";
    return {};
#endif

    {
        std::lock_guard lock(g_renderer_mutex);
        if (g_renderer_active) {
            error_message = "Only one bgfx device may be active in the current process.";
            return {};
        }
        g_renderer_active = true;
    }

    bgfx::Init init{};
    init.type = bgfx::RendererType::Count;
    init.resolution.width = surface.width;
    init.resolution.height = surface.height;
    init.resolution.reset = surface.vertical_sync ? BGFX_RESET_VSYNC : BGFX_RESET_NONE;

    if (!bgfx::init(init)) {
        std::lock_guard lock(g_renderer_mutex);
        g_renderer_active = false;
        error_message = "bgfx could not initialize a graphics device for the supplied native window.";
        return {};
    }

    try {
        auto renderer = std::unique_ptr<BgfxRenderer>(new BgfxRenderer(surface));
        renderer->initialized_ = true;
        error_message.clear();
        return renderer;
    } catch (...) {
        bgfx::shutdown();
        std::lock_guard lock(g_renderer_mutex);
        g_renderer_active = false;
        error_message = "Unable to allocate the Forge bgfx renderer instance.";
        return {};
    }
}

BgfxRenderer::~BgfxRenderer() {
    if (!initialized_) {
        return;
    }

    // Shutdown is performed before releasing the process-wide device slot.
    if (frame_active_) {
        bgfx::frame();
        frame_active_ = false;
    }
    bgfx::shutdown();
    initialized_ = false;

    std::lock_guard lock(g_renderer_mutex);
    g_renderer_active = false;
}

bool BgfxRenderer::check_owner_thread(std::string& error_message) const {
    if (!initialized_) {
        error_message = "Renderer device is not initialized.";
        return false;
    }
    if (std::this_thread::get_id() != owner_thread_) {
        error_message = "Renderer operations must run on the thread that created the bgfx device.";
        return false;
    }
    return true;
}

bool BgfxRenderer::resize(
    const std::uint32_t width,
    const std::uint32_t height,
    std::string& error_message) {
    if (!check_owner_thread(error_message)) {
        return false;
    }
    if (frame_active_) {
        error_message = "Renderer cannot be resized while a frame is active.";
        return false;
    }
    if (!is_valid_extent(width, height)) {
        error_message = "Renderer dimensions must be between 1 and 16384.";
        return false;
    }

    surface_.width = width;
    surface_.height = height;
    bgfx::reset(width, height, surface_.vertical_sync ? BGFX_RESET_VSYNC : BGFX_RESET_NONE);
    error_message.clear();
    return true;
}

bool BgfxRenderer::begin_frame(std::string& error_message) {
    if (!check_owner_thread(error_message)) {
        return false;
    }
    if (frame_active_) {
        error_message = "A renderer frame is already active.";
        return false;
    }

    bgfx::setViewRect(0, 0, 0, surface_.width, surface_.height);
    bgfx::setViewClear(0, BGFX_CLEAR_COLOR | BGFX_CLEAR_DEPTH, surface_.clear_color_rgba, 1.0F, 0);
    bgfx::touch(0);
    frame_active_ = true;
    error_message.clear();
    return true;
}

bool BgfxRenderer::end_frame(std::string& error_message) {
    if (!check_owner_thread(error_message)) {
        return false;
    }
    if (!frame_active_) {
        error_message = "No renderer frame is active.";
        return false;
    }

    bgfx::frame();
    frame_active_ = false;
    error_message.clear();
    return true;
}

const char* BgfxRenderer::backend_name() const noexcept {
    if (!initialized_) {
        return "Unavailable";
    }
    return bgfx::getRendererName(bgfx::getRendererType());
}

} // namespace forge::renderer
