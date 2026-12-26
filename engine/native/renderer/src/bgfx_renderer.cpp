#include <forge/renderer/bgfx_renderer.hpp>
#include <forge/renderer/sprite_batch.hpp>

#include <bgfx/bgfx.h>

#include <algorithm>
#include <array>
#include <cmath>
#include <cstring>
#include <numbers>
#include <vector>
#if defined(FORGE_SPRITES)
#include "vs_sprite.bin.h"
#include "fs_sprite.bin.h"
#include "vs_mesh.bin.h"
#include "fs_mesh.bin.h"
#endif
#include <atomic>
#include <limits>
#include <mutex>
#include <utility>

namespace forge::renderer {
namespace {

/// Serializes bgfx's process-wide singleton ownership across renderer instances.
std::mutex g_renderer_mutex;
bool g_renderer_active = false;
std::atomic<std::uint64_t> g_next_texture_identifier{1};

/// Allocates a process-unique texture identifier without wrapping or reusing stale handles.
[[nodiscard]] bool allocate_texture_identifier(std::uint64_t& out_identifier) noexcept {
    std::uint64_t candidate = g_next_texture_identifier.load(std::memory_order_relaxed);
    while (candidate != 0 && candidate != std::numeric_limits<std::uint64_t>::max()) {
        if (g_next_texture_identifier.compare_exchange_weak(
                candidate,
                candidate + 1,
                std::memory_order_relaxed,
                std::memory_order_relaxed)) {
            out_identifier = candidate;
            return true;
        }
    }
    return false;
}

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


#if defined(__linux__)
    // Linux currently supports X11 only; the platform layer must supply Display* and Window.
    if (surface.display_handle == nullptr) {
        error_message = "The initial Linux bgfx backend requires an X11 Display* handle.";
        return {};
    }
#elif !defined(_WIN32)
    error_message = "The bgfx native surface adapter is not implemented for this platform yet.";
    return {};
#endif

    std::unique_lock renderer_lock(g_renderer_mutex);
    if (g_renderer_active) {
        error_message = "Only one bgfx device may be active in the current process.";
        return {};
    }
    g_renderer_active = true;
    bgfx::Init init{};
#if defined(_WIN32)
    // The first Windows compatibility backend is explicitly Direct3D 11 per renderer policy.
    init.type = bgfx::RendererType::Direct3D11;
#elif defined(__linux__)
    // The initial Linux surface adapter is X11/GLX; OpenGL also runs on Mesa llvmpipe in headless CI.
    init.type = bgfx::RendererType::OpenGL;
#else
    init.type = bgfx::RendererType::Count;
#endif
    init.reset = surface.vertical_sync ? BGFX_RESET_VSYNC : BGFX_RESET_NONE;
    init.swapChain.nwh = surface.window_handle;
#if defined(__linux__)
    init.swapChain.ndt = surface.display_handle;
#endif
    init.swapChain.width = surface.width;
    init.swapChain.height = surface.height;

    if (!bgfx::init(init)) {
        g_renderer_active = false;
        error_message = "bgfx could not initialize a graphics device for the supplied native window.";
        return {};
    }

    bgfx::setDebug(BGFX_DEBUG_TEXT);

    try {
        auto renderer = std::unique_ptr<BgfxRenderer>(new BgfxRenderer(surface));
        renderer->initialized_ = true;
        error_message.clear();
        renderer_lock.unlock();
        return renderer;
    } catch (...) {
        bgfx::shutdown();
        g_renderer_active = false;
        error_message = "Unable to allocate the Forge bgfx renderer instance.";
        return {};
    }
}

BgfxRenderer::~BgfxRenderer() {
    if (!initialized_) {
        return;
    }

    // Release all renderer-owned GPU textures before shutting down the process-wide device.
    for (const auto& [identifier, native_index] : textures_) {
        static_cast<void>(identifier);
        bgfx::destroy(bgfx::TextureHandle{native_index});
    }
    textures_.clear();
    if (mesh_program_ != 0xFFFFU) bgfx::destroy(bgfx::ProgramHandle{mesh_program_});
    if (program_ != 0xFFFFU) bgfx::destroy(bgfx::ProgramHandle{program_});
    if (sampler_ != 0xFFFFU) bgfx::destroy(bgfx::UniformHandle{sampler_});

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
    bgfx::SwapChain swap_chain{};
    swap_chain.nwh = surface_.window_handle;
    swap_chain.ndt = surface_.display_handle;
    swap_chain.width = width;
    swap_chain.height = height;
    bgfx::reset(surface_.vertical_sync ? BGFX_RESET_VSYNC : BGFX_RESET_NONE, &swap_chain);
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

    bgfx::dbgTextClear(0x00, false);
    bgfx::setViewRect(
        0, 0, 0,
        static_cast<std::uint16_t>(surface_.width),
        static_cast<std::uint16_t>(surface_.height));
    bgfx::setViewClear(0, BGFX_CLEAR_COLOR | BGFX_CLEAR_DEPTH, surface_.clear_color_rgba, 1.0F, 0);
    // 3D is always view 0 (colour/depth clear); sprites are a depth-free sequential overlay in view 1.
    bgfx::setViewMode(0, bgfx::ViewMode::Sequential);
    bgfx::setViewRect(1, 0, 0, static_cast<std::uint16_t>(surface_.width),
        static_cast<std::uint16_t>(surface_.height));
    bgfx::setViewClear(1, BGFX_CLEAR_NONE);
    bgfx::setViewMode(1, bgfx::ViewMode::Sequential);
    bgfx::touch(0);
    mesh_submitted_ = false;
    frame_active_ = true;
    error_message.clear();
    return true;
}

bool BgfxRenderer::draw_meshes(const Camera3D& camera, std::span<const Mesh3D> meshes,
    std::string& error_message) {
    error_message.clear();
    if (!check_owner_thread(error_message)) return false;
    if (!frame_active_) {
        error_message = "3D meshes require an active frame.";
        return false;
    }
#if !defined(FORGE_SPRITES)
    (void)camera;
    (void)meshes;
    error_message = "Build with FORGE_ENABLE_BGFX_SHADER_COMPILER for 3D meshes.";
    return false;
#else
    CameraMatrices3D matrices;
    const auto aspect = static_cast<float>(surface_.width) / static_cast<float>(surface_.height);
    if (!make_camera_matrices(camera, aspect, bgfx::getCaps()->homogeneousDepth, matrices)) {
        error_message = "Invalid 3D camera.";
        return false;
    }
    MeshBatch3D batch;
    if (!assemble_mesh_batch(meshes, batch)) {
        error_message = "Invalid opaque 3D mesh geometry, colour or batch limits.";
        return false;
    }
    if (batch.indices.empty()) return true;
    if (mesh_submitted_) {
        error_message = "Only one nonempty mesh batch per frame is supported.";
        return false;
    }
    if (mesh_program_ == 0xFFFFU) {
        const auto vs = bgfx::createShader(bgfx::makeRef(forge_mesh_vertex, sizeof(forge_mesh_vertex)));
        const auto fs = bgfx::createShader(bgfx::makeRef(forge_mesh_fragment, sizeof(forge_mesh_fragment)));
        if (!bgfx::isValid(vs) || !bgfx::isValid(fs)) {
            if (bgfx::isValid(vs)) bgfx::destroy(vs);
            if (bgfx::isValid(fs)) bgfx::destroy(fs);
            error_message = "Mesh shader creation failed.";
            return false;
        }
        const auto program = bgfx::createProgram(vs, fs, true);
        if (!bgfx::isValid(program)) {
            error_message = "Mesh shader link failed.";
            return false;
        }
        mesh_program_ = program.idx;
    }
    bgfx::VertexLayout layout;
    layout.begin().add(bgfx::Attrib::Position, 3, bgfx::AttribType::Float)
        .add(bgfx::Attrib::Color0, 4, bgfx::AttribType::Uint8, true).end();
    const auto vertices = static_cast<std::uint32_t>(batch.vertices.size());
    const auto indices = static_cast<std::uint32_t>(batch.indices.size());
    if (bgfx::getAvailTransientVertexBuffer(vertices, layout) < vertices ||
        bgfx::getAvailTransientIndexBuffer(indices, false) < indices) {
        error_message = "3D transient mesh buffer exhausted.";
        return false;
    }
    bgfx::TransientVertexBuffer vb{};
    bgfx::TransientIndexBuffer ib{};
    bgfx::allocTransientVertexBuffer(&vb, vertices, layout);
    bgfx::allocTransientIndexBuffer(&ib, indices, false);
    std::memcpy(vb.data, batch.vertices.data(), batch.vertices.size() * sizeof(PackedMeshVertex3D));
    std::memcpy(ib.data, batch.indices.data(), batch.indices.size() * sizeof(std::uint16_t));
    bgfx::setViewTransform(0, matrices.view.data(), matrices.projection.data());
    bgfx::setVertexBuffer(0, &vb, 0, vertices);
    bgfx::setIndexBuffer(&ib, 0, indices);
    // Geometry is two-sided for this unlit milestone; depth, not the submission order, selects visible surfaces.
    bgfx::setState(BGFX_STATE_WRITE_RGB | BGFX_STATE_WRITE_A | BGFX_STATE_WRITE_Z | BGFX_STATE_DEPTH_TEST_LESS);
    bgfx::submit(0, bgfx::ProgramHandle{mesh_program_});
    mesh_submitted_ = true;
    return true;
#endif
}

bool BgfxRenderer::draw_sprites(const Camera2D& camera, std::span<const Sprite2D> sprites,
    std::string& error_message) {
    error_message.clear();
    if (!check_owner_thread(error_message)) return false;
    if (!frame_active_) {
        error_message = "Sprites require an active frame.";
        return false;
    }
#if !defined(FORGE_SPRITES)
    (void)camera;
    (void)sprites;
    error_message = "Build with FORGE_ENABLE_BGFX_SHADER_COMPILER for sprites.";
    return false;
#else
    if (sprites.size() > 4096 || !std::isfinite(camera.x) || !std::isfinite(camera.y) ||
        !std::isfinite(camera.zoom) || camera.zoom <= 0) {
        error_message = "Invalid camera or sprite count.";
        return false;
    }
    if (sprites.empty()) return true;
    for (const auto& s : sprites) {
        if (!textures_.contains(s.texture) || !std::isfinite(s.x) || !std::isfinite(s.y) ||
            !std::isfinite(s.width) || !std::isfinite(s.height) || !std::isfinite(s.degrees) ||
            s.width <= 0 || s.height <= 0 || !std::isfinite(s.u0) || !std::isfinite(s.v0) ||
            !std::isfinite(s.u1) || !std::isfinite(s.v1) || s.u0 < 0 || s.v0 < 0 ||
            s.u1 > 1 || s.v1 > 1 || s.u0 > s.u1 || s.v0 > s.v1) {
            error_message = "Invalid sprite geometry, UV region or texture.";
            return false;
        }
    }
    // Validate the entire submitted batch above, even sprites that cannot contribute visible pixels.
    const auto sorted = detail::prepare_sprite_batch(sprites, camera, surface_.width, surface_.height, sprite_scratch_);
    if (sorted.empty()) return true;

    struct Vertex { float x, y, z; std::uint8_t r, g, b, a; float u, v; };
    static_assert(sizeof(Vertex) == 24);
    std::vector<Vertex> vertices;
    vertices.reserve(sorted.size() * 6);
    constexpr std::array<int, 6> corners{0, 1, 2, 2, 1, 3};
    for (const auto& s : sorted) {
        const double angle = s.degrees * std::numbers::pi / 180.0;
        const double cos_a = std::cos(angle), sin_a = std::sin(angle);
        for (const int corner : corners) {
            const float u = (corner & 1) ? 1.0F : 0.0F;
            const float v = (corner & 2) ? 1.0F : 0.0F;
            const double dx = (u - 0.5) * s.width, dy = (v - 0.5) * s.height;
            const double x = (static_cast<double>(s.x) - camera.x + cos_a * dx - sin_a * dy)
                * 2.0 * camera.zoom / surface_.width;
            const double y = (static_cast<double>(s.y) - camera.y + sin_a * dx + cos_a * dy)
                * -2.0 * camera.zoom / surface_.height;
            if (std::abs(x) > std::numeric_limits<float>::max() || std::abs(y) > std::numeric_limits<float>::max()) {
                error_message = "Sprite projection overflow.";
                return false;
            }
            vertices.push_back({static_cast<float>(x), static_cast<float>(y), 0.0F,
                static_cast<std::uint8_t>(s.rgba >> 24), static_cast<std::uint8_t>(s.rgba >> 16),
                static_cast<std::uint8_t>(s.rgba >> 8), static_cast<std::uint8_t>(s.rgba),
                (u == 0) != s.flip_x ? s.u0 : s.u1, (v == 0) != s.flip_y ? s.v0 : s.v1});
        }
    }

    if (program_ == 0xFFFFU) {
        const auto vs = bgfx::createShader(bgfx::makeRef(forge_sprite_vertex, sizeof(forge_sprite_vertex)));
        const auto fs = bgfx::createShader(bgfx::makeRef(forge_sprite_fragment, sizeof(forge_sprite_fragment)));
        if (!bgfx::isValid(vs) || !bgfx::isValid(fs)) {
            if (bgfx::isValid(vs)) bgfx::destroy(vs);
            if (bgfx::isValid(fs)) bgfx::destroy(fs);
            error_message = "Sprite shader creation failed.";
            return false;
        }
        const auto program = bgfx::createProgram(vs, fs, true);
        if (!bgfx::isValid(program)) {
            error_message = "Sprite shader link failed.";
            return false;
        }
        const auto sampler = bgfx::createUniform("s_texColor", bgfx::UniformType::Sampler);
        if (!bgfx::isValid(sampler)) {
            bgfx::destroy(program);
            error_message = "Sprite sampler creation failed.";
            return false;
        }
        program_ = program.idx;
        sampler_ = sampler.idx;
    }
    bgfx::VertexLayout layout;
    layout.begin()
        .add(bgfx::Attrib::Position, 3, bgfx::AttribType::Float)
        .add(bgfx::Attrib::Color0, 4, bgfx::AttribType::Uint8, true)
        .add(bgfx::Attrib::TexCoord0, 2, bgfx::AttribType::Float).end();
    const auto count = static_cast<std::uint32_t>(vertices.size());
    if (bgfx::getAvailTransientVertexBuffer(count, layout) < count) {
        error_message = "Sprite vertex buffer exhausted.";
        return false;
    }
    bgfx::TransientVertexBuffer buffer{};
    bgfx::allocTransientVertexBuffer(&buffer, count, layout);
    std::memcpy(buffer.data, vertices.data(), vertices.size() * sizeof(Vertex));
    // Merge only adjacent runs so overlapping, translucent layers keep their order.
    for (std::size_t first = 0; first < sorted.size();) {
        auto last = first + 1;
        while (last < sorted.size() && sorted[last].texture == sorted[first].texture &&
            sorted[last].additive == sorted[first].additive) ++last;
        bgfx::setVertexBuffer(0, &buffer, static_cast<std::uint32_t>(first * 6),
            static_cast<std::uint32_t>((last - first) * 6));
        bgfx::setTexture(0, bgfx::UniformHandle{sampler_}, bgfx::TextureHandle{textures_.at(sorted[first].texture)});
        const auto blend = sorted[first].additive
            ? BGFX_STATE_BLEND_FUNC_SEPARATE(BGFX_STATE_BLEND_SRC_ALPHA, BGFX_STATE_BLEND_ONE, BGFX_STATE_BLEND_ONE, BGFX_STATE_BLEND_ONE)
            : BGFX_STATE_BLEND_ALPHA;
        bgfx::setState(BGFX_STATE_WRITE_RGB | BGFX_STATE_WRITE_A | blend);
        bgfx::submit(1, bgfx::ProgramHandle{program_});
        first = last;
    }
    return true;
#endif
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

bool BgfxRenderer::draw_debug_text(
    const std::uint16_t x,
    const std::uint16_t y,
    const std::uint8_t attribute,
    const std::string_view text,
    std::string& error_message) {
    if (!check_owner_thread(error_message)) {
        return false;
    }
    if (!frame_active_) {
        error_message = "Debug text can only be queued while a renderer frame is active.";
        return false;
    }
    if (x >= 256 || y >= 256 || text.size() > 512 || text.find('\0') != std::string_view::npos) {
        error_message = "Debug text coordinates or line length are outside supported bounds.";
        return false;
    }

    bgfx::dbgTextPrintf(
        x, y, attribute, "%.*s",
        static_cast<int>(text.size()), text.data());
    error_message.clear();
    return true;
}


bool BgfxRenderer::create_texture_rgba8(
    const std::uint32_t width,
    const std::uint32_t height,
    const std::uint8_t* pixels,
    const std::uint64_t pixel_bytes,
    std::uint64_t& out_texture,
    std::string& error_message) {
    out_texture = 0;
    if (!check_owner_thread(error_message)) {
        return false;
    }
    if (frame_active_) {
        error_message = "Texture uploads are only allowed between renderer frames.";
        return false;
    }
    if (pixels == nullptr || !is_valid_extent(width, height)) {
        error_message = "Texture pixels or dimensions are invalid.";
        return false;
    }

    constexpr std::uint64_t bytes_per_pixel = 4;
    constexpr std::uint64_t maximum_texture_bytes = 256ULL * 1024ULL * 1024ULL;
    const std::uint64_t expected_bytes =
        static_cast<std::uint64_t>(width) * static_cast<std::uint64_t>(height) * bytes_per_pixel;
    if (expected_bytes != pixel_bytes || expected_bytes > maximum_texture_bytes ||
        expected_bytes > std::numeric_limits<std::uint32_t>::max()) {
        error_message = "RGBA8 texture byte count is invalid or exceeds the 256 MiB upload limit.";
        return false;
    }
    std::uint64_t identifier = 0;
    if (!allocate_texture_identifier(identifier)) {
        error_message = "Process-wide renderer texture identifier space is exhausted.";
        return false;
    }

    const bgfx::Memory* memory = bgfx::copy(
        pixels, static_cast<std::uint32_t>(expected_bytes));
    if (memory == nullptr) {
        error_message = "bgfx could not allocate memory for the texture upload.";
        return false;
    }
    const bgfx::TextureHandle native_texture = bgfx::createTexture2D(
        static_cast<std::uint16_t>(width),
        static_cast<std::uint16_t>(height),
        false,
        1,
        bgfx::TextureFormat::RGBA8,
        BGFX_TEXTURE_NONE,
        memory);
    if (!bgfx::isValid(native_texture)) {
        error_message = "bgfx rejected the RGBA8 texture resource.";
        return false;
    }

    try {
        const auto [entry, inserted] = textures_.emplace(identifier, native_texture.idx);
        static_cast<void>(entry);
        if (!inserted) {
            bgfx::destroy(native_texture);
            error_message = "Renderer texture identifier unexpectedly collided with a live resource.";
            return false;
        }
    } catch (...) {
        bgfx::destroy(native_texture);
        throw;
    }
    out_texture = identifier;
    error_message.clear();
    return true;
}

bool BgfxRenderer::destroy_texture(
    const std::uint64_t texture,
    std::string& error_message) {
    if (!check_owner_thread(error_message)) {
        return false;
    }
    if (frame_active_) {
        error_message = "Textures can only be released between renderer frames.";
        return false;
    }
    const auto found = textures_.find(texture);
    if (texture == 0 || found == textures_.end()) {
        error_message = "Texture handle is invalid or has already been released.";
        return false;
    }
    const bgfx::TextureHandle native_texture{found->second};
    bgfx::destroy(native_texture);
    textures_.erase(found);
    error_message.clear();
    return true;
}

bool BgfxRenderer::is_owner_thread() const noexcept {
    return initialized_ && std::this_thread::get_id() == owner_thread_;
}

const char* BgfxRenderer::backend_name() const noexcept {
    if (!initialized_) {
        return "Unavailable";
    }
    return bgfx::getRendererName(bgfx::getRendererType());
}

/// Creates the backend-neutral renderer facade using the pinned bgfx implementation.
std::unique_ptr<Renderer> create_renderer(
    const NativeRenderSurface& surface,
    std::string& error_message) {
    return BgfxRenderer::create(surface, error_message);
}

} // namespace forge::renderer
