#include <forge/ecs/serialization.hpp>

#include <algorithm>
#include <array>
#include <new>
#include <string>
#include <unordered_set>
#include <utility>

namespace forge::ecs {
namespace {

constexpr std::array<std::uint8_t, 8> kMagic{
    'P', 'F', 'E', 'C', 'S', '0', '0', '1'
};

/// Creates a stable typed error for snapshot encoding and decoding.
[[nodiscard]] forge::core::Error snapshot_error(
    const forge::core::ErrorCode code, const char* message) {
    return forge::core::Error{code, "ecs.serialization", message};
}

/// Appends a 32-bit unsigned integer in the snapshot's little-endian byte order.
void append_u32(std::vector<std::byte>& output, const std::uint32_t value) {
    for (unsigned shift = 0; shift < 32; shift += 8) {
        output.push_back(static_cast<std::byte>((value >> shift) & 0xFFU));
    }
}

/// Appends a 64-bit unsigned integer in the snapshot's little-endian byte order.
void append_u64(std::vector<std::byte>& output, const std::uint64_t value) {
    for (unsigned shift = 0; shift < 64; shift += 8) {
        output.push_back(static_cast<std::byte>((value >> shift) & 0xFFU));
    }
}

/// Reads a 32-bit little-endian integer without advancing past the input boundary.
[[nodiscard]] bool read_u32(
    const std::span<const std::byte> input, std::size_t& offset, std::uint32_t& value) noexcept {
    if (input.size() - offset < 4U) return false;
    value = 0;
    for (unsigned index = 0; index < 4; ++index) {
        value |= static_cast<std::uint32_t>(std::to_integer<std::uint8_t>(input[offset++]))
                 << (index * 8U);
    }
    return true;
}

/// Reads a 64-bit little-endian integer without advancing past the input boundary.
[[nodiscard]] bool read_u64(
    const std::span<const std::byte> input, std::size_t& offset, std::uint64_t& value) noexcept {
    if (input.size() - offset < 8U) return false;
    value = 0;
    for (unsigned index = 0; index < 8; ++index) {
        value |= static_cast<std::uint64_t>(std::to_integer<std::uint8_t>(input[offset++]))
                 << (index * 8U);
    }
    return true;
}

/// Validates entity UUID uniqueness and per-entity component signature constraints.
[[nodiscard]] forge::core::Result<void> validate_snapshot_records(
    const std::vector<SerializedEntity>& entities) {
    if (entities.size() > WorldSnapshot::kMaximumEntities) {
        return forge::core::Result<void>::failure(
            snapshot_error(forge::core::ErrorCode::ResourceExhausted,
                           "The snapshot exceeds the maximum entity count."));
    }

    std::unordered_set<std::string> entity_uuids;
    std::size_t total_components = 0;
    std::size_t total_payload_bytes = 0;
    std::size_t encoded_size = 16U;
    if (entities.size() > (WorldSnapshot::kMaximumEncodedBytes - encoded_size) / 20U) {
        return forge::core::Result<void>::failure(
            snapshot_error(forge::core::ErrorCode::ResourceExhausted,
                           "The snapshot entity headers exceed the encoded byte limit."));
    }
    encoded_size += entities.size() * 20U;
    try {
        entity_uuids.reserve(entities.size());
        for (const SerializedEntity& entity : entities) {
            if (entity.uuid.is_nil()) {
                return forge::core::Result<void>::failure(
                    snapshot_error(forge::core::ErrorCode::InvalidArgument,
                                   "Serialized entity UUIDs cannot be nil."));
            }
            if (!entity_uuids.emplace(entity.uuid.to_string()).second) {
                return forge::core::Result<void>::failure(
                    snapshot_error(forge::core::ErrorCode::AlreadyExists,
                                   "A snapshot cannot contain duplicate entity UUIDs."));
            }
            if (entity.components.size() > WorldSnapshot::kMaximumComponentsPerEntity) {
                return forge::core::Result<void>::failure(
                    snapshot_error(forge::core::ErrorCode::ResourceExhausted,
                                   "An entity exceeds the maximum serialized component count."));
            }
            if (entity.components.size() >
                WorldSnapshot::kMaximumTotalComponents - total_components) {
                return forge::core::Result<void>::failure(
                    snapshot_error(forge::core::ErrorCode::ResourceExhausted,
                                   "The snapshot exceeds the total component count limit."));
            }
            total_components += entity.components.size();

            for (std::size_t index = 0; index < entity.components.size(); ++index) {
                const SerializedComponent& component = entity.components[index];
                if (!component.type_id.is_valid() || component.schema_version == 0) {
                    return forge::core::Result<void>::failure(
                        snapshot_error(forge::core::ErrorCode::InvalidArgument,
                                       "Serialized components require a valid type ID and schema version."));
                }
                if (component.payload.size() > WorldSnapshot::kMaximumComponentPayloadBytes) {
                    return forge::core::Result<void>::failure(
                        snapshot_error(forge::core::ErrorCode::ResourceExhausted,
                                       "A component payload exceeds its maximum byte size."));
                }
                if (component.payload.size() >
                    WorldSnapshot::kMaximumTotalPayloadBytes - total_payload_bytes) {
                    return forge::core::Result<void>::failure(
                        snapshot_error(forge::core::ErrorCode::ResourceExhausted,
                                       "The snapshot exceeds its total payload byte limit."));
                }
                total_payload_bytes += component.payload.size();
                if (encoded_size > WorldSnapshot::kMaximumEncodedBytes - 16U ||
                    component.payload.size() >
                        WorldSnapshot::kMaximumEncodedBytes - encoded_size - 16U) {
                    return forge::core::Result<void>::failure(
                        snapshot_error(forge::core::ErrorCode::ResourceExhausted,
                                       "The snapshot metadata and payload exceed the encoded byte limit."));
                }
                encoded_size += 16U + component.payload.size();
                for (std::size_t other = index + 1; other < entity.components.size(); ++other) {
                    if (component.type_id == entity.components[other].type_id) {
                        return forge::core::Result<void>::failure(
                            snapshot_error(forge::core::ErrorCode::AlreadyExists,
                                           "An entity cannot serialize the same component type twice."));
                    }
                }
            }
        }
    } catch (const std::bad_alloc&) {
        return forge::core::Result<void>::failure(
            snapshot_error(forge::core::ErrorCode::OutOfMemory,
                           "Validating snapshot records exhausted memory."));
    }
    return forge::core::Result<void>::success();
}

} // namespace

/// Validates format version, UUID uniqueness, component signatures and payload bounds.
forge::core::Result<void> WorldSnapshot::validate() const {
    if (format_version != kCurrentFormatVersion) {
        return forge::core::Result<void>::failure(
            snapshot_error(forge::core::ErrorCode::Unsupported,
                           "The requested snapshot format version is not supported."));
    }
    return validate_snapshot_records(entities);
}

/// Encodes a validated snapshot with a fixed little-endian header and bounded payload lengths.
forge::core::Result<std::vector<std::byte>> WorldSnapshot::encode() const {
    const auto valid = validate();
    if (!valid) {
        return forge::core::Result<std::vector<std::byte>>::failure(valid.error());
    }

    std::vector<std::byte> encoded;
    try {
        for (const std::uint8_t byte : kMagic) {
            encoded.push_back(static_cast<std::byte>(byte));
        }
        append_u32(encoded, format_version);
        append_u32(encoded, static_cast<std::uint32_t>(entities.size()));

        for (const SerializedEntity& entity : entities) {
            for (const std::uint8_t byte : entity.uuid.bytes()) {
                encoded.push_back(static_cast<std::byte>(byte));
            }
            append_u32(encoded, static_cast<std::uint32_t>(entity.components.size()));
            for (const SerializedComponent& component : entity.components) {
                append_u64(encoded, component.type_id.value);
                append_u32(encoded, component.schema_version);
                append_u32(encoded, static_cast<std::uint32_t>(component.payload.size()));
                encoded.insert(encoded.end(), component.payload.begin(), component.payload.end());
                if (encoded.size() > kMaximumEncodedBytes) {
                    return forge::core::Result<std::vector<std::byte>>::failure(
                        snapshot_error(forge::core::ErrorCode::ResourceExhausted,
                                       "The encoded snapshot exceeds its maximum byte size."));
                }
            }
        }
    } catch (const std::bad_alloc&) {
        return forge::core::Result<std::vector<std::byte>>::failure(
            snapshot_error(forge::core::ErrorCode::OutOfMemory,
                           "Encoding the World snapshot exhausted memory."));
    }
    if (encoded.size() > kMaximumEncodedBytes) {
        return forge::core::Result<std::vector<std::byte>>::failure(
            snapshot_error(forge::core::ErrorCode::ResourceExhausted,
                           "The encoded snapshot exceeds its maximum byte size."));
    }
    return forge::core::Result<std::vector<std::byte>>::success(std::move(encoded));
}

/// Decodes and validates a bounded snapshot without resolving component types or pointers.
forge::core::Result<WorldSnapshot> WorldSnapshot::decode(
    const std::span<const std::byte> encoded) {
    if (encoded.size() > kMaximumEncodedBytes || encoded.size() < 16U) {
        return forge::core::Result<WorldSnapshot>::failure(
            snapshot_error(forge::core::ErrorCode::InvalidArgument,
                           "The encoded snapshot size is outside the supported bounds."));
    }
    std::size_t offset = 0;
    for (const std::uint8_t expected : kMagic) {
        if (std::to_integer<std::uint8_t>(encoded[offset++]) != expected) {
            return forge::core::Result<WorldSnapshot>::failure(
                snapshot_error(forge::core::ErrorCode::InvalidArgument,
                               "The encoded snapshot magic header is invalid."));
        }
    }

    WorldSnapshot snapshot;
    std::uint32_t entity_count = 0;
    if (!read_u32(encoded, offset, snapshot.format_version) ||
        snapshot.format_version != kCurrentFormatVersion ||
        !read_u32(encoded, offset, entity_count)) {
        return forge::core::Result<WorldSnapshot>::failure(
            snapshot_error(forge::core::ErrorCode::Unsupported,
                           "The encoded snapshot version or header is unsupported."));
    }
    if (entity_count > kMaximumEntities) {
        return forge::core::Result<WorldSnapshot>::failure(
            snapshot_error(forge::core::ErrorCode::ResourceExhausted,
                           "The encoded snapshot exceeds the maximum entity count."));
    }

    std::size_t total_components = 0;
    std::size_t total_payload_bytes = 0;
    try {
        snapshot.entities.reserve(entity_count);
        for (std::uint32_t entity_index = 0; entity_index < entity_count; ++entity_index) {
            if (encoded.size() - offset < 20U) {
                return forge::core::Result<WorldSnapshot>::failure(
                    snapshot_error(forge::core::ErrorCode::InvalidArgument,
                                   "The encoded snapshot ends inside an entity header."));
            }
            std::array<std::uint8_t, 16> uuid_bytes{};
            for (std::uint8_t& byte : uuid_bytes) {
                byte = std::to_integer<std::uint8_t>(encoded[offset++]);
            }
            SerializedEntity entity;
            entity.uuid = forge::core::Uuid::from_bytes(uuid_bytes);
            std::uint32_t component_count = 0;
            if (entity.uuid.is_nil() || !read_u32(encoded, offset, component_count)) {
                return forge::core::Result<WorldSnapshot>::failure(
                    snapshot_error(forge::core::ErrorCode::InvalidArgument,
                                   "The encoded entity UUID or component count is invalid."));
            }
            if (component_count > kMaximumComponentsPerEntity ||
                component_count > kMaximumTotalComponents - total_components) {
                return forge::core::Result<WorldSnapshot>::failure(
                    snapshot_error(forge::core::ErrorCode::ResourceExhausted,
                                   "The encoded snapshot exceeds a component count limit."));
            }
            total_components += component_count;
            entity.components.reserve(component_count);

            for (std::uint32_t component_index = 0;
                 component_index < component_count; ++component_index) {
                std::uint64_t type_id = 0;
                std::uint32_t schema_version = 0;
                std::uint32_t payload_size = 0;
                if (!read_u64(encoded, offset, type_id) ||
                    !read_u32(encoded, offset, schema_version) ||
                    !read_u32(encoded, offset, payload_size) ||
                    type_id == 0 || schema_version == 0) {
                    return forge::core::Result<WorldSnapshot>::failure(
                        snapshot_error(forge::core::ErrorCode::InvalidArgument,
                                       "The encoded component header is invalid or truncated."));
                }
                if (payload_size > kMaximumComponentPayloadBytes ||
                    payload_size > kMaximumTotalPayloadBytes - total_payload_bytes ||
                    payload_size > encoded.size() - offset) {
                    return forge::core::Result<WorldSnapshot>::failure(
                        snapshot_error(forge::core::ErrorCode::ResourceExhausted,
                                       "The encoded component payload exceeds bounds or is truncated."));
                }
                SerializedComponent component;
                component.type_id = ComponentTypeId{type_id};
                component.schema_version = schema_version;
                component.payload.assign(
                    encoded.begin() + static_cast<std::ptrdiff_t>(offset),
                    encoded.begin() + static_cast<std::ptrdiff_t>(offset + payload_size));
                offset += payload_size;
                total_payload_bytes += payload_size;
                for (const SerializedComponent& existing : entity.components) {
                    if (existing.type_id == component.type_id) {
                        return forge::core::Result<WorldSnapshot>::failure(
                            snapshot_error(forge::core::ErrorCode::AlreadyExists,
                                           "The encoded entity repeats a component type ID."));
                    }
                }
                entity.components.push_back(std::move(component));
            }
            snapshot.entities.push_back(std::move(entity));
        }
    } catch (const std::bad_alloc&) {
        return forge::core::Result<WorldSnapshot>::failure(
            snapshot_error(forge::core::ErrorCode::OutOfMemory,
                           "Decoding the World snapshot exhausted memory."));
    }

    if (offset != encoded.size()) {
        return forge::core::Result<WorldSnapshot>::failure(
            snapshot_error(forge::core::ErrorCode::InvalidArgument,
                           "The encoded snapshot contains trailing bytes."));
    }
    const auto valid = validate_snapshot_records(snapshot.entities);
    if (!valid) {
        return forge::core::Result<WorldSnapshot>::failure(valid.error());
    }
    return forge::core::Result<WorldSnapshot>::success(std::move(snapshot));
}

} // namespace forge::ecs
