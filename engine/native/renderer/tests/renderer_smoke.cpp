#include <forge/abi/forge_abi.h>

#if defined(FORGE_SPRITES)
#include <forge/renderer/renderer.hpp>
#endif
#include <chrono>
#include <cstdint>
#include <filesystem>
#include <iostream>
#include <stdexcept>
#include <string>
#include <vector>

#if defined(_WIN32)
    #include <windows.h>
#else
    #include <X11/Xlib.h>
    #include <X11/Xutil.h>
#endif

namespace {

/// Reads the native thread-local diagnostic message after an ABI operation fails.
std::string read_last_error() {
    std::uint64_t required_bytes = 0;
    const ForgeResult query = Forge_GetLastError(nullptr, 0, &required_bytes);
    if (query != FORGE_BUFFER_TOO_SMALL || required_bytes == 0 || required_bytes > 65536) {
        return "Native diagnostic text is unavailable.";
    }

    std::vector<char> buffer(static_cast<std::size_t>(required_bytes), '\0');
    if (Forge_GetLastError(buffer.data(), required_bytes, &required_bytes) != FORGE_OK) {
        return "Native diagnostic text could not be copied.";
    }
    return std::string(buffer.data());
}

/// Reports one failed ABI call and preserves its native diagnostic text.
bool expect_ok(const ForgeResult result, const char* operation) {
    if (result == FORGE_OK) {
        return true;
    }
    std::cerr << operation << " failed (" << static_cast<std::uint32_t>(result)
              << "): " << read_last_error() << '\n';
    return false;
}

/// Creates a unique temporary project root for the Engine Host sandbox.
std::filesystem::path create_project_root() {
    const auto stamp = std::chrono::steady_clock::now().time_since_epoch().count();
    const auto path = std::filesystem::temp_directory_path() /
        ("forge-renderer-smoke-" + std::to_string(stamp));
    std::filesystem::create_directories(path);
    return path;
}

#if defined(_WIN32)
/// Creates a hidden top-level HWND for the D3D11 swap-chain smoke test.
HWND create_native_window() {
    const HINSTANCE instance = GetModuleHandleW(nullptr);
    constexpr wchar_t class_name[] = L"ForgeRendererSmokeWindow";
    WNDCLASSW window_class{};
    window_class.lpfnWndProc = DefWindowProcW;
    window_class.hInstance = instance;
    window_class.lpszClassName = class_name;
    if (RegisterClassW(&window_class) == 0 && GetLastError() != ERROR_CLASS_ALREADY_EXISTS) {
        return nullptr;
    }

    return CreateWindowExW(
        0,
        class_name,
        L"Project Forge renderer smoke",
        WS_OVERLAPPEDWINDOW,
        0, 0, 320, 240,
        nullptr,
        nullptr,
        instance,
        nullptr);
}
#endif

} // namespace

/// Exercises Engine, World, native device creation, one diagnostic frame, resize and teardown.
int main() {
    std::filesystem::path project_root;
    ForgeEngineHandle engine = 0;
    ForgeWorldHandle world = 0;
    bool renderer_created = false;
    ForgeTextureHandle texture = 0;

#if defined(_WIN32)
    HWND native_window = nullptr;
#else
    Display* display = nullptr;
    Window native_window = 0;
#endif

    int exit_code = 1;
    try {
        project_root = create_project_root();
        const auto root_utf8 = project_root.u8string();
        const std::string root_bytes(
            reinterpret_cast<const char*>(root_utf8.data()),
            root_utf8.size());

        const ForgeHostConfig host_config{
            static_cast<std::uint32_t>(sizeof(ForgeHostConfig)),
            0,
            root_bytes.c_str(),
            static_cast<std::uint32_t>(root_bytes.size()),
            nullptr,
            0
        };
        if (!expect_ok(Forge_Initialize(&host_config, &engine), "Forge_Initialize")) {
            throw std::runtime_error("Engine initialization failed.");
        }

        const ForgeWorldConfig world_config{
            static_cast<std::uint32_t>(sizeof(ForgeWorldConfig)),
            FORGE_WORLD_KIND_2D,
            1.0 / 60.0,
            4,
            1.0,
            0
        };
        if (!expect_ok(Forge_CreateWorld(engine, &world_config, &world), "Forge_CreateWorld")) {
            throw std::runtime_error("World creation failed.");
        }

        ForgeRenderSurface surface{};
        surface.struct_size = static_cast<std::uint32_t>(sizeof(ForgeRenderSurface));
        surface.flags = 0;
        surface.width = 320;
        surface.height = 240;
        surface.clear_color_rgba = 0x151E28FFU;

#if defined(_WIN32)
        native_window = create_native_window();
        if (native_window == nullptr) {
            std::cerr << "Could not create the hidden Win32 renderer HWND.\n";
            throw std::runtime_error("Win32 surface creation failed.");
        }
        surface.native_display_handle = nullptr;
        surface.native_window_handle = native_window;
#else
        if (XInitThreads() == 0) {
            std::cerr << "XInitThreads failed.\n";
            throw std::runtime_error("X11 thread initialization failed.");
        }
        display = XOpenDisplay(nullptr);
        if (display == nullptr) {
            std::cerr << "XOpenDisplay failed; run this test under Xvfb or an X11 session.\n";
            throw std::runtime_error("X11 display connection failed.");
        }
        native_window = XCreateSimpleWindow(
            display,
            DefaultRootWindow(display),
            0, 0, 320, 240,
            0,
            BlackPixel(display, DefaultScreen(display)),
            BlackPixel(display, DefaultScreen(display)));
        if (native_window == 0) {
            throw std::runtime_error("X11 child window creation failed.");
        }
        XMapWindow(display, native_window);
        XSync(display, False);
        surface.native_display_handle = display;
        surface.native_window_handle =
            reinterpret_cast<void*>(static_cast<std::uintptr_t>(native_window));
#endif

        if (!expect_ok(Forge_CreateRenderer(engine, &surface), "Forge_CreateRenderer")) {
            throw std::runtime_error("Native graphics device creation failed.");
        }
        renderer_created = true;

        std::uint32_t backend_required_bytes = 0;
        const ForgeResult backend_query = Forge_GetRendererBackend(
            engine, nullptr, 0, &backend_required_bytes);
        if (backend_query != FORGE_BUFFER_TOO_SMALL ||
            backend_required_bytes == 0 || backend_required_bytes > 256) {
            std::cerr << "Forge_GetRendererBackend size query returned an invalid result.\n";
            throw std::runtime_error("Backend name size query failed.");
        }
        std::vector<char> backend_name(backend_required_bytes, '\0');
        if (!expect_ok(
                Forge_GetRendererBackend(
                    engine,
                    backend_name.data(),
                    backend_required_bytes,
                    &backend_required_bytes),
                "Forge_GetRendererBackend")) {
            throw std::runtime_error("Backend name read failed.");
        }

        const std::uint8_t rgba_pixels[16] = {
            255, 0, 0, 255, 0, 255, 0, 255,
            0, 0, 255, 255, 255, 255, 255, 255
        };
        const ForgeTexture2DDesc texture_desc{
            static_cast<std::uint32_t>(sizeof(ForgeTexture2DDesc)),
            2,
            2,
            FORGE_TEXTURE_FORMAT_RGBA8,
            0
        };
        ForgeTexture2DDesc oversized_texture_desc = texture_desc;
        oversized_texture_desc.width = 16385;
        ForgeTextureHandle invalid_texture = 99;
        if (Forge_CreateTexture2D(engine, &oversized_texture_desc, rgba_pixels, sizeof(rgba_pixels), &invalid_texture) !=
                FORGE_INVALID_ARGUMENT || invalid_texture != 0) {
            throw std::runtime_error("Oversized texture dimensions were not rejected safely.");
        }
        invalid_texture = 99;
        if (Forge_CreateTexture2D(engine, &texture_desc, rgba_pixels, sizeof(rgba_pixels) - 1, &invalid_texture) !=
                FORGE_INVALID_ARGUMENT || invalid_texture != 0) {
            throw std::runtime_error("Mismatched RGBA8 pixel byte count was not rejected.");
        }
        if (!expect_ok(
                Forge_CreateTexture2D(engine, &texture_desc, rgba_pixels, sizeof(rgba_pixels), &texture),
                "Forge_CreateTexture2D") || texture == 0) {
            throw std::runtime_error("RGBA8 GPU texture upload failed.");
        }

        const auto render_one_frame = [&]() {
            if (!expect_ok(Forge_BeginFrame(engine), "Forge_BeginFrame")) {
                return false;
            }
            ForgeTextureHandle forbidden_texture = 0;
            if (Forge_CreateTexture2D(
                    engine, &texture_desc, rgba_pixels, sizeof(rgba_pixels), &forbidden_texture) !=
                    FORGE_INVALID_STATE || forbidden_texture != 0) {
                std::cerr << "Texture upload during an active frame was not rejected.\\n";
                return false;
            }
#if defined(FORGE_SPRITES)
            const ForgeSpriteDraw sprite{texture, 0, 0, 64, 32, 30, 0, 0xFFFFFFFFU, 0};
            if (Forge_DrawSprites(engine, 0, 0, 1, nullptr, 1) != FORGE_INVALID_ARGUMENT ||
                Forge_DrawSprites(engine, 0, 0, 1, &sprite, 4097) != FORGE_INVALID_ARGUMENT ||
                !expect_ok(Forge_DrawSprites(engine, 0, 0, 1, &sprite, 1), "Forge_DrawSprites")) return false;
            const ForgeSpriteRegionDraw regions[] = {{sprite, 0.0F, 0.0F, 0.5F, 1.0F}, {sprite, 0.5F, 0.0F, 1.0F, 1.0F}};
            auto mirrored = regions[0];
            mirrored.sprite.flags = FORGE_SPRITE_REGION_FLIP_X | FORGE_SPRITE_REGION_FLIP_Y;
            auto unknown_flags = mirrored;
            unknown_flags.sprite.flags = 8;
            auto additive = mirrored;
            additive.sprite.flags |= FORGE_SPRITE_REGION_ADDITIVE;
            if (Forge_DrawSprites(engine, 0, 0, 1, &mirrored.sprite, 1) != FORGE_INVALID_ARGUMENT ||
                Forge_DrawSpriteRegions(engine, 0, 0, 1, &unknown_flags, 1) != FORGE_INVALID_ARGUMENT ||
                !expect_ok(Forge_DrawSpriteRegions(engine, 0, 0, 1, &mirrored, 1), "Forge_DrawSpriteRegions flags") ||
                !expect_ok(Forge_DrawSpriteRegions(engine, 0, 0, 1, &additive, 1), "Forge_DrawSpriteRegions additive")) return false;
            auto bad_region = regions[0];
            bad_region.u1 = 1.1F;
            if (Forge_DrawSpriteRegions(engine, 0, 0, 1, nullptr, 1) != FORGE_INVALID_ARGUMENT ||
                Forge_DrawSpriteRegions(engine, 0, 0, 1, regions, 4097) != FORGE_INVALID_ARGUMENT ||
                Forge_DrawSpriteRegions(engine, 0, 0, 1, &bad_region, 1) != FORGE_INVALID_ARGUMENT ||
                !expect_ok(Forge_DrawSpriteRegions(engine, 0, 0, 1, regions, 2), "Forge_DrawSpriteRegions")) return false;
#endif
            return expect_ok(Forge_RenderFrame(engine, world), "Forge_RenderFrame") &&
                expect_ok(Forge_EndFrame(engine), "Forge_EndFrame");
        };
        if (!render_one_frame()) {
            throw std::runtime_error("Initial native diagnostic frame failed.");
        }

        if (!expect_ok(Forge_ResizeRenderer(engine, 480, 320), "Forge_ResizeRenderer")) {
            throw std::runtime_error("Native swap-chain resize failed.");
        }
        if (!render_one_frame()) {
            throw std::runtime_error("Post-resize native diagnostic frame failed.");
        }

        const ForgeTextureHandle released_texture = texture;
        if (!expect_ok(Forge_DestroyTexture2D(engine, texture), "Forge_DestroyTexture2D")) {
            throw std::runtime_error("GPU texture release failed.");
        }
        const ForgeResult stale_texture_result = Forge_DestroyTexture2D(engine, released_texture);
        if (stale_texture_result != FORGE_NOT_FOUND) {
            throw std::runtime_error("Released texture handle was not rejected as stale.");
        }
        texture = 0;

        if (!expect_ok(Forge_DestroyRenderer(engine), "Forge_DestroyRenderer")) {
            throw std::runtime_error("Native graphics device teardown failed.");
        }
        renderer_created = false;

        // Recreating the device must never recycle a previously released public texture identifier.
        if (!expect_ok(Forge_CreateRenderer(engine, &surface), "Forge_CreateRenderer(recreate)")) {
            throw std::runtime_error("Renderer recreation failed.");
        }
        renderer_created = true;
        if (!expect_ok(
                Forge_CreateTexture2D(engine, &texture_desc, rgba_pixels, sizeof(rgba_pixels), &texture),
                "Forge_CreateTexture2D(recreated renderer)") ||
            texture == 0 || texture == released_texture) {
            throw std::runtime_error("Texture identifiers were reused after renderer recreation.");
        }
        if (Forge_DestroyTexture2D(engine, released_texture) != FORGE_NOT_FOUND) {
            throw std::runtime_error("A previous renderer's texture handle became valid again.");
        }
        if (!expect_ok(Forge_DestroyTexture2D(engine, texture), "Forge_DestroyTexture2D(recreated renderer)")) {
            throw std::runtime_error("Recreated renderer texture release failed.");
        }
        texture = 0;
        if (!expect_ok(Forge_DestroyRenderer(engine), "Forge_DestroyRenderer(recreated renderer)")) {
            throw std::runtime_error("Recreated renderer teardown failed.");
        }
        renderer_created = false;

        if (!expect_ok(Forge_DestroyWorld(engine, world), "Forge_DestroyWorld")) {
            throw std::runtime_error("World teardown failed.");
        }
        world = 0;
        if (!expect_ok(Forge_Shutdown(engine), "Forge_Shutdown")) {
            throw std::runtime_error("Engine shutdown failed.");
        }
        engine = 0;

#if defined(FORGE_SPRITES)
        // Exercise the C++ facade independently after the C ABI has released the device.
        std::string diagnostic;
        auto device = forge::renderer::create_renderer(
            {surface.native_display_handle, surface.native_window_handle, 320, 240, false}, diagnostic);
        if (!device) throw std::runtime_error(diagnostic);
        std::uint64_t atlas = 0;
        constexpr std::uint8_t white[] = {255, 255, 255, 255};
        if (!device->create_texture_rgba8(1, 1, white, sizeof(white), atlas, diagnostic))
            throw std::runtime_error(diagnostic);
        forge::renderer::Sprite2D batch[] = {
            {atlas, 20, 0, 64, 32, 45, 2, 0x0000FF80U},
            {atlas, 0, 0, 96, 96, 0, -1, 0xFF0000FFU}
        };
        if (device->draw_sprites({}, batch, diagnostic)) throw std::runtime_error("Outside frame");
        if (!device->begin_frame(diagnostic)) throw std::runtime_error(diagnostic);
        if (device->draw_sprites({0, 0, 0}, batch, diagnostic)) throw std::runtime_error("Zero zoom");
        batch[1].texture = 0;
        if (device->draw_sprites({}, batch, diagnostic)) throw std::runtime_error("Invalid sprite");
        batch[1].texture = atlas;
        batch[1].u1 = -0.5F;
        if (device->draw_sprites({}, batch, diagnostic)) throw std::runtime_error("Invalid sprite UV rectangle");
        batch[1].u1 = 1.0F;
        if (!device->draw_sprites({10, 0, 1.5F}, batch, diagnostic) || !device->end_frame(diagnostic))
            throw std::runtime_error(diagnostic);
#if defined(__linux__)
        // Present identical frames to drain bgfx's asynchronous queue, then sample the actual X11 window.
        for (int frame = 0; frame < 6; ++frame) {
            if (!device->begin_frame(diagnostic) ||
                !device->draw_sprites({10, 0, 1.5F}, batch, diagnostic) || !device->end_frame(diagnostic))
                throw std::runtime_error(diagnostic);
        }
        XSync(display, False);
        XImage* image = XGetImage(display, native_window, 0, 0, 320, 240, AllPlanes, ZPixmap);
        if (!image) throw std::runtime_error("Unable to sample the rendered X11 window.");
        const auto red = XGetPixel(image, 95, 120) & 0xFFFFFFUL;
        const auto mixed = XGetPixel(image, 175, 120) & 0xFFFFFFUL;
        const auto outside = XGetPixel(image, 226, 120) & 0xFFFFFFUL;
        XDestroyImage(image);
        std::cout << "Sprite pixels: " << std::hex << red << ' ' << mixed << ' ' << outside << std::dec << '\n';
        if (red != 0xFF0000UL || outside != 0x151E28UL ||
            (mixed & 0xFF00UL) != 0 || (mixed >> 16) < 125 || (mixed >> 16) > 129 ||
            (mixed & 255UL) < 126 || (mixed & 255UL) > 130)
            throw std::runtime_error("Sprite camera, blending or layer order mismatch.");
#endif

        // A shared texture changes blend state between neighboring draw runs without reordering.
        const forge::renderer::Sprite2D blend_batch[] = {
            {atlas, 0, 0, 200, 80, 0, 0, 0x64320AFFU},
            {atlas, -35, 0, 50, 50, 0, 0, 0x503C2880U, 0, 0, 1, 1, false, false, true},
            {atlas, 35, 0, 50, 50, 0, 0, 0x503C2880U},
            {atlas, -35, 0, 20, 20, 0, 0, 0xFFFFFF00U, 0, 0, 1, 1, false, false, true}
        };
        for (int frame = 0; frame < 6; ++frame) {
            if (!device->begin_frame(diagnostic) ||
                !device->draw_sprites({}, blend_batch, diagnostic) || !device->end_frame(diagnostic))
                throw std::runtime_error(diagnostic);
        }
#if defined(__linux__)
        XSync(display, False);
        XImage* blend_image = XGetImage(display, native_window, 0, 0, 320, 240, AllPlanes, ZPixmap);
        if (!blend_image) throw std::runtime_error("Unable to sample additive sprites.");
        const auto plus = XGetPixel(blend_image, 125, 120) & 0xFFFFFFUL;
        const auto normal = XGetPixel(blend_image, 195, 120) & 0xFFFFFFUL;
        const auto base = XGetPixel(blend_image, 160, 120) & 0xFFFFFFUL;
        XDestroyImage(blend_image);
        const auto near_rgb = [](unsigned long actual, unsigned long expected) {
            for (unsigned shift : {0U, 8U, 16U})
                if (std::abs(static_cast<int>((actual >> shift) & 255U) -
                    static_cast<int>((expected >> shift) & 255U)) > 1) return false;
            return true;
        };
        std::cout << "Blend pixels: " << std::hex << plus << ' ' << normal << ' ' << base << std::dec << '\n';
        if (!near_rgb(plus, 0x8C501EUL) || !near_rgb(normal, 0x5A3719UL) || base != 0x64320AUL)
            throw std::runtime_error("Additive, source-over or blend run ordering mismatch.");
#endif

        // Two different regions of the same texture must stay independently sampled.
        // Four texels of each colour keep the centre samples away from filter boundaries.
        std::uint8_t region_pixels[8 * 4 * 4]{};
        for (std::size_t y = 0; y < 4; ++y) {
            for (std::size_t x = 0; x < 8; ++x) {
                const auto offset = (y * 8 + x) * 4;
                region_pixels[offset + (x < 4 ? 0 : 1)] = 255;
                region_pixels[offset + 3] = 255;
            }
        }
        std::uint64_t regions_texture = 0;
        if (!device->create_texture_rgba8(8, 4, region_pixels, sizeof(region_pixels), regions_texture, diagnostic))
            throw std::runtime_error(diagnostic);
        const forge::renderer::Sprite2D regions[] = {
            {regions_texture, -60, 0, 80, 80, 0, 0, 0xFFFFFFFFU, 0, 0, 0.5F, 1},
            {regions_texture,  60, 0, 80, 80, 0, 0, 0xFFFFFFFFU, 0.5F, 0, 1, 1},
            {regions_texture, 0, 70, 40, 40, 0, 0, 0xFFFFFFFFU, 0.25F, 0.5F, 0.25F, 0.5F}
        };
        for (int frame = 0; frame < 6; ++frame) {
            if (!device->begin_frame(diagnostic) ||
                !device->draw_sprites({}, regions, diagnostic) || !device->end_frame(diagnostic))
                throw std::runtime_error(diagnostic);
        }
#if defined(__linux__)
        XSync(display, False);
        XImage* region_image = XGetImage(display, native_window, 0, 0, 320, 240, AllPlanes, ZPixmap);
        if (!region_image) throw std::runtime_error("Unable to sample UV regions.");
        const auto left = XGetPixel(region_image, 100, 120) & 0xFFFFFFUL;
        const auto right = XGetPixel(region_image, 220, 120) & 0xFFFFFFUL;
        const auto gap = XGetPixel(region_image, 160, 120) & 0xFFFFFFUL;
        const auto texel = XGetPixel(region_image, 160, 190) & 0xFFFFFFUL;
        XDestroyImage(region_image);
        std::cout << "UV region pixels: " << std::hex << left << ' ' << right << ' ' << gap << ' ' << texel << std::dec << '\n';
        if (left != 0xFF0000UL || right != 0x00FF00UL || gap != 0x151E28UL || texel != 0xFF0000UL)
            throw std::runtime_error("Sprite UV region sampling mismatch.");
#endif
        // A four-colour atlas verifies both mirror axes composed with clockwise rotation.
        std::uint8_t transform_pixels[8 * 8 * 4]{};
        for (std::size_t y = 0; y < 8; ++y) {
            for (std::size_t x = 0; x < 8; ++x) {
                const auto offset = (y * 8 + x) * 4;
                if (y < 4 && x < 4) transform_pixels[offset] = 255; // red
                else if (y < 4) transform_pixels[offset + 1] = 255; // green
                else if (x < 4) transform_pixels[offset + 2] = 255; // blue
                else { transform_pixels[offset] = 255; transform_pixels[offset + 1] = 255; } // yellow
                transform_pixels[offset + 3] = 255;
            }
        }
        std::uint64_t transform_texture = 0;
        if (!device->create_texture_rgba8(8, 8, transform_pixels, sizeof(transform_pixels), transform_texture, diagnostic))
            throw std::runtime_error(diagnostic);
        const forge::renderer::Sprite2D transformed[] = {
            {transform_texture, -60, 0, 80, 80, 90, 0, 0xFFFFFFFFU, 0, 0, 1, 1, true, false},
            {transform_texture, 60, 0, 80, 80, 0, 0, 0xFFFFFFFFU, 0, 0, 1, 1, false, true}
        };
        for (int frame = 0; frame < 6; ++frame) {
            if (!device->begin_frame(diagnostic) ||
                !device->draw_sprites({}, transformed, diagnostic) || !device->end_frame(diagnostic))
                throw std::runtime_error(diagnostic);
        }
#if defined(__linux__)
        XSync(display, False);
        XImage* transform_image = XGetImage(display, native_window, 0, 0, 320, 240, AllPlanes, ZPixmap);
        if (!transform_image) throw std::runtime_error("Unable to sample mirrored UV regions.");
        const auto first_tl = XGetPixel(transform_image, 80, 100) & 0xFFFFFFUL;
        const auto first_tr = XGetPixel(transform_image, 120, 100) & 0xFFFFFFUL;
        const auto first_bl = XGetPixel(transform_image, 80, 140) & 0xFFFFFFUL;
        const auto first_br = XGetPixel(transform_image, 120, 140) & 0xFFFFFFUL;
        const auto second_tl = XGetPixel(transform_image, 200, 100) & 0xFFFFFFUL;
        const auto second_br = XGetPixel(transform_image, 240, 140) & 0xFFFFFFUL;
        XDestroyImage(transform_image);
        if (first_tl != 0xFFFF00UL || first_tr != 0x00FF00UL ||
            first_bl != 0x0000FFUL || first_br != 0xFF0000UL ||
            second_tl != 0x0000FFUL || second_br != 0x00FF00UL)
            throw std::runtime_error("Mirrored and rotated UV region sampling mismatch.");
#endif
        if (!device->destroy_texture(transform_texture, diagnostic)) throw std::runtime_error(diagnostic);
        if (!device->destroy_texture(regions_texture, diagnostic)) throw std::runtime_error(diagnostic);
        if (!device->destroy_texture(atlas, diagnostic)) throw std::runtime_error(diagnostic);
        device.reset();
#endif
        std::cout << "Forge native renderer smoke passed. Backend: " << backend_name.data() << '\n';
        exit_code = 0;
    }
    catch (const std::exception& exception) {
        std::cerr << "Forge renderer smoke aborted: " << exception.what() << '\n';
    }

    if (texture != 0 && engine != 0) {
        static_cast<void>(Forge_DestroyTexture2D(engine, texture));
    }
    if (renderer_created && engine != 0) {
        static_cast<void>(Forge_DestroyRenderer(engine));
    }
    if (world != 0 && engine != 0) {
        static_cast<void>(Forge_DestroyWorld(engine, world));
    }
    if (engine != 0) {
        static_cast<void>(Forge_Shutdown(engine));
    }

#if defined(_WIN32)
    if (native_window != nullptr) {
        static_cast<void>(DestroyWindow(native_window));
        static_cast<void>(UnregisterClassW(L"ForgeRendererSmokeWindow", GetModuleHandleW(nullptr)));
    }
#else
    if (display != nullptr) {
        if (native_window != 0) {
            XDestroyWindow(display, native_window);
        }
        XCloseDisplay(display);
    }
#endif

    if (!project_root.empty()) {
        std::error_code cleanup_error;
        std::filesystem::remove_all(project_root, cleanup_error);
    }
    return exit_code;
}
