#pragma once

#include <forge/renderer/camera3d.hpp>

#include <cmath>
#include <cstddef>
#include <cstdint>
#include <span>
#include <utility>
#include <vector>

namespace forge::renderer {

/// World-space XYZ and opaque straight RGBA8 colour for an unlit mesh.
struct MeshVertex3D { Point3D position; std::uint32_t rgba{0xFFFFFFFFU}; };

/// Borrowed triangle list; indices are relative to the vertices of each mesh.
struct Mesh3D {
    std::span<const MeshVertex3D> vertices;
    std::span<const std::uint16_t> indices;
};

/// Layout shared by the CPU batch builder and the native graphics vertex buffer.
struct PackedMeshVertex3D { float x, y, z; std::uint8_t r, g, b, a; };
static_assert(sizeof(PackedMeshVertex3D) == 16);
static_assert(offsetof(PackedMeshVertex3D, r) == 12);

struct MeshBatch3D {
    static constexpr std::size_t MaxMeshes = 1024;
    static constexpr std::size_t MaxVertices = 65535;
    static constexpr std::size_t MaxIndices = 196608;
    std::vector<PackedMeshVertex3D> vertices;
    std::vector<std::uint16_t> indices;
};

/// Validate the complete borrowed batch before building an independent, bounded indexed triangle list.
/// Invalid input leaves output intact; no partial mesh or index buffer is ever submitted.
[[nodiscard]] inline bool assemble_mesh_batch(std::span<const Mesh3D> meshes, MeshBatch3D& output) {
    std::size_t vertex_count = 0, index_count = 0;
    if (meshes.size() > MeshBatch3D::MaxMeshes) return false;
    for (const auto& mesh : meshes) {
        if (mesh.vertices.empty() || mesh.indices.empty() || mesh.indices.size() % 3 != 0 ||
            mesh.vertices.size() > MeshBatch3D::MaxVertices - vertex_count ||
            mesh.indices.size() > MeshBatch3D::MaxIndices - index_count) return false;
        for (const auto& vertex : mesh.vertices) {
            const auto& p = vertex.position;
            if (!std::isfinite(p.x) || !std::isfinite(p.y) || !std::isfinite(p.z) ||
                std::abs(p.x) > 1e6F || std::abs(p.y) > 1e6F || std::abs(p.z) > 1e6F ||
                (vertex.rgba & 255U) != 255U) return false;
        }
        for (auto index : mesh.indices) if (index >= mesh.vertices.size()) return false;
        vertex_count += mesh.vertices.size();
        index_count += mesh.indices.size();
    }
    MeshBatch3D candidate;
    candidate.vertices.reserve(vertex_count);
    candidate.indices.reserve(index_count);
    for (const auto& mesh : meshes) {
        const auto first = candidate.vertices.size();
        for (const auto& v : mesh.vertices) {
            candidate.vertices.push_back({v.position.x, v.position.y, v.position.z,
                static_cast<std::uint8_t>(v.rgba >> 24), static_cast<std::uint8_t>(v.rgba >> 16),
                static_cast<std::uint8_t>(v.rgba >> 8), 255});
        }
        for (const auto index : mesh.indices) candidate.indices.push_back(static_cast<std::uint16_t>(first + index));
    }
    output = std::move(candidate);
    return true;
}

} // namespace forge::renderer
