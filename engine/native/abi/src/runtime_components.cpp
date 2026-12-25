#include "runtime_components.hpp"

#include <array>
#include <bit>
#include <cmath>
#include <cstring>
#include <new>
#include <utility>

namespace forge::abi::runtime {
namespace {

/// Writes one unsigned 64-bit value in the snapshot format's little-endian byte order.
void write_u64(std::byte* destination, const std::uint64_t value) noexcept {
    for (std::size_t index = 0; index < sizeof(value); ++index) {
        destination[index] = static_cast<std::byte>((value >> (index * 8U)) & 0xFFU);
    }
}

/// Reads one unsigned 64-bit value from a little-endian component payload.
[[nodiscard]] std::uint64_t read_u64(const std::byte* source) noexcept {
    std::uint64_t value = 0;
    for (std::size_t index = 0; index < sizeof(value); ++index) {
        value |= static_cast<std::uint64_t>(std::to_integer<std::uint8_t>(source[index])) << (index * 8U);
    }
    return value;
}

/// Creates a component serialization error with a stable subsystem identifier.
[[nodiscard]] forge::core::Error component_error(
    const forge::core::ErrorCode code, const char* message) {
    return {code, "forge.runtime_components", message};
}

/// Compares an extension to a lowercase ASCII token without allocating memory.
[[nodiscard]] bool equals_ascii_case_insensitive(
    const std::string_view value, const std::string_view expected) noexcept {
    if (value.size() != expected.size()) return false;
    for (std::size_t index = 0; index < value.size(); ++index) {
        char character = value[index];
        if (character >= 'A' && character <= 'Z') character = static_cast<char>(character - 'A' + 'a');
        if (character != expected[index]) return false;
    }
    return true;
}

} // namespace

/// Validates finite transform values and supported coordinate/scale bounds.
bool is_valid_transform2d(const Transform2DComponent& value) noexcept {
    return std::isfinite(value.position_x) && std::isfinite(value.position_y) &&
           std::abs(value.position_x) <= 10000.0 && std::abs(value.position_y) <= 10000.0 &&
           std::isfinite(value.rotation_degrees) && std::isfinite(value.scale_x) &&
           std::isfinite(value.scale_y) && value.scale_x > 0.0 && value.scale_y > 0.0 &&
           value.scale_x <= 10.0 && value.scale_y <= 10.0;
}

/// Rejects invalid 3D values before the component is stored or restored.
bool is_valid_transform3d(const Transform3DComponent& value) noexcept {
    const auto position = [](double x) { return std::isfinite(x) && std::abs(x) <= 100.0; };
    const auto rotation = [](double x) { return std::isfinite(x) && std::abs(x) <= 360.0; };
    const auto scale = [](double x) { return std::isfinite(x) && x >= 0.05 && x <= 20.0; };
    return position(value.position_x) && position(value.position_y) && position(value.position_z) &&
        rotation(value.rotation_x_degrees) && rotation(value.rotation_y_degrees) && rotation(value.rotation_z_degrees) &&
        scale(value.scale_x) && scale(value.scale_y) && scale(value.scale_z);
}

/// Serializes the explicit 3D fields as nine little-endian doubles.
forge::core::Result<std::vector<std::byte>> serialize_transform3d(const void* value) {
    using Result = forge::core::Result<std::vector<std::byte>>;
    if (value == nullptr || !is_valid_transform3d(*static_cast<const Transform3DComponent*>(value)))
        return Result::failure(component_error(forge::core::ErrorCode::InvalidArgument, "Transform3D values are invalid."));
    const auto& t = *static_cast<const Transform3DComponent*>(value);
    const std::array<double, 9> fields{t.position_x,t.position_y,t.position_z,
        t.rotation_x_degrees,t.rotation_y_degrees,t.rotation_z_degrees,t.scale_x,t.scale_y,t.scale_z};
    try {
        std::vector<std::byte> payload(fields.size() * sizeof(std::uint64_t));
        for (std::size_t i = 0; i < fields.size(); ++i)
            write_u64(payload.data() + i * sizeof(std::uint64_t), std::bit_cast<std::uint64_t>(fields[i]));
        return Result::success(std::move(payload));
    } catch (const std::bad_alloc&) {
        return Result::failure(component_error(forge::core::ErrorCode::OutOfMemory, "Transform3D serialization exhausted memory."));
    }
}

/// Restores only an exact, validated 72-byte payload and leaves the destination untouched on failure.
forge::core::Result<void> deserialize_transform3d(void* destination, const std::byte* bytes, const std::size_t size) {
    using Result = forge::core::Result<void>;
    if (destination == nullptr || bytes == nullptr || size != 9U * sizeof(std::uint64_t))
        return Result::failure(component_error(forge::core::ErrorCode::InvalidArgument, "Transform3D payload must contain exactly 72 bytes."));
    std::array<double, 9> fields{};
    for (std::size_t i = 0; i < fields.size(); ++i)
        fields[i] = std::bit_cast<double>(read_u64(bytes + i * sizeof(std::uint64_t)));
    const Transform3DComponent value{fields[0],fields[1],fields[2],fields[3],fields[4],fields[5],fields[6],fields[7],fields[8]};
    if (!is_valid_transform3d(value))
        return Result::failure(component_error(forge::core::ErrorCode::InvalidArgument, "Transform3D payload values are invalid."));
    ::new (destination) Transform3DComponent(value);
    return Result::success();
}

/// Validates a relative PNG/JPEG reference confined to Assets/Sprites.
bool is_valid_sprite_asset_path(const std::string_view path) noexcept {
    if (path.empty() || path.size() > kMaximumSpritePathBytes ||
        !path.starts_with("Assets/Sprites/") || path.front() == '/' ||
        path.find('\\') != std::string_view::npos ||
        path.find(':') != std::string_view::npos ||
        path.find('\0') != std::string_view::npos) {
        return false;
    }
    std::size_t segment_start = 0;
    while (segment_start <= path.size()) {
        const auto separator = path.find('/', segment_start);
        const auto segment_end = separator == std::string_view::npos ? path.size() : separator;
        const auto segment = path.substr(segment_start, segment_end - segment_start);
        if (segment.empty() || segment == "." || segment == "..") return false;
        if (separator == std::string_view::npos) break;
        segment_start = separator + 1;
    }
    const auto extension_start = path.find_last_of('.');
    if (extension_start == std::string_view::npos) return false;
    const auto extension = path.substr(extension_start);
    return equals_ascii_case_insensitive(extension, ".png") ||
           equals_ascii_case_insensitive(extension, ".jpg") ||
           equals_ascii_case_insensitive(extension, ".jpeg");
}

/// Serializes a Transform2D component using five little-endian IEEE-754 values.
forge::core::Result<std::vector<std::byte>> serialize_transform2d(const void* value) {
    if (value == nullptr) {
        return forge::core::Result<std::vector<std::byte>>::failure(
            component_error(forge::core::ErrorCode::InvalidArgument, "Transform2D value is null."));
    }
    const auto& transform = *static_cast<const Transform2DComponent*>(value);
    if (!is_valid_transform2d(transform)) {
        return forge::core::Result<std::vector<std::byte>>::failure(
            component_error(forge::core::ErrorCode::InvalidArgument, "Transform2D values are invalid."));
    }
    try {
        const std::array<double, 5> values{
            transform.position_x, transform.position_y, transform.rotation_degrees,
            transform.scale_x, transform.scale_y
        };
        std::vector<std::byte> payload(values.size() * sizeof(std::uint64_t));
        for (std::size_t index = 0; index < values.size(); ++index) {
            write_u64(payload.data() + index * sizeof(std::uint64_t), std::bit_cast<std::uint64_t>(values[index]));
        }
        return forge::core::Result<std::vector<std::byte>>::success(std::move(payload));
    } catch (const std::bad_alloc&) {
        return forge::core::Result<std::vector<std::byte>>::failure(
            component_error(forge::core::ErrorCode::OutOfMemory, "Transform2D serialization exhausted memory."));
    }
}

/// Deserializes and constructs one Transform2D component from its fixed 40-byte payload.
forge::core::Result<void> deserialize_transform2d(
    void* destination, const std::byte* bytes, const std::size_t size) {
    if (destination == nullptr || bytes == nullptr || size != 5U * sizeof(std::uint64_t)) {
        return forge::core::Result<void>::failure(
            component_error(forge::core::ErrorCode::InvalidArgument, "Transform2D payload must contain exactly 40 bytes."));
    }
    std::array<double, 5> values{};
    for (std::size_t index = 0; index < values.size(); ++index) {
        values[index] = std::bit_cast<double>(read_u64(bytes + index * sizeof(std::uint64_t)));
    }
    const Transform2DComponent transform{values[0], values[1], values[2], values[3], values[4]};
    if (!is_valid_transform2d(transform)) {
        return forge::core::Result<void>::failure(
            component_error(forge::core::ErrorCode::InvalidArgument, "Transform2D payload contains invalid values."));
    }
    ::new (destination) Transform2DComponent(transform);
    return forge::core::Result<void>::success();
}

/// Serializes a Sprite2D component as its validated UTF-8 relative asset path.
forge::core::Result<std::vector<std::byte>> serialize_sprite2d(const void* value) {
    if (value == nullptr) {
        return forge::core::Result<std::vector<std::byte>>::failure(
            component_error(forge::core::ErrorCode::InvalidArgument, "Sprite2D value is null."));
    }
    const auto& sprite = *static_cast<const Sprite2DComponent*>(value);
    if (!is_valid_sprite_asset_path(sprite.asset_path)) {
        return forge::core::Result<std::vector<std::byte>>::failure(
            component_error(forge::core::ErrorCode::InvalidArgument, "Sprite2D asset path is invalid."));
    }
    try {
        std::vector<std::byte> payload(sprite.asset_path.size());
        std::memcpy(payload.data(), sprite.asset_path.data(), sprite.asset_path.size());
        return forge::core::Result<std::vector<std::byte>>::success(std::move(payload));
    } catch (const std::bad_alloc&) {
        return forge::core::Result<std::vector<std::byte>>::failure(
            component_error(forge::core::ErrorCode::OutOfMemory, "Sprite2D serialization exhausted memory."));
    }
}

/// Deserializes and constructs one Sprite2D component from a bounded UTF-8 path.
forge::core::Result<void> deserialize_sprite2d(
    void* destination, const std::byte* bytes, const std::size_t size) {
    if (destination == nullptr || bytes == nullptr || size == 0 || size > kMaximumSpritePathBytes) {
        return forge::core::Result<void>::failure(
            component_error(forge::core::ErrorCode::InvalidArgument, "Sprite2D payload length is invalid."));
    }
    try {
        std::string path(reinterpret_cast<const char*>(bytes), size);
        if (!is_valid_sprite_asset_path(path)) {
            return forge::core::Result<void>::failure(
                component_error(forge::core::ErrorCode::InvalidArgument, "Sprite2D payload path is invalid."));
        }
        ::new (destination) Sprite2DComponent{std::move(path)};
        return forge::core::Result<void>::success();
    } catch (const std::bad_alloc&) {
        return forge::core::Result<void>::failure(
            component_error(forge::core::ErrorCode::OutOfMemory, "Sprite2D deserialization exhausted memory."));
    }
}

/// Registers built-in 2D and 3D types before the World starts.
forge::core::Result<void> register_runtime_components(
    forge::ecs::World& world,
    const forge::ecs::ComponentDescriptor*& transform_descriptor,
    const forge::ecs::ComponentDescriptor*& sprite_descriptor,
    const forge::ecs::ComponentDescriptor*& transform3d_descriptor) {
    const auto transform = world.register_component<Transform2DComponent>(
        kTransform2DTypeId, 1, serialize_transform2d, deserialize_transform2d);
    if (!transform) return forge::core::Result<void>::failure(transform.error());
    const auto sprite = world.register_component<Sprite2DComponent>(
        kSprite2DTypeId, 1, serialize_sprite2d, deserialize_sprite2d);
    if (!sprite) return forge::core::Result<void>::failure(sprite.error());
    const auto transform3d = world.register_component<Transform3DComponent>(
        kTransform3DTypeId, 1, serialize_transform3d, deserialize_transform3d);
    if (!transform3d) return forge::core::Result<void>::failure(transform3d.error());
    transform3d_descriptor = transform3d.value();
    transform_descriptor = transform.value();
    sprite_descriptor = sprite.value();
    return forge::core::Result<void>::success();
}

} // namespace forge::abi::runtime
