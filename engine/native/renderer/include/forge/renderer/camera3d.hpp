#pragma once

#include <array>
#include <cmath>
#include <limits>
#include <numbers>

namespace forge::renderer {

/// Right-handed 3D coordinates: X right, Y up, camera looks along its local -Z.
struct Point3D { float x{}, y{}, z{}; };
struct Camera3D {
    Point3D eye{0, 0, 5};
    Point3D target{};
    Point3D up{0, 1, 0};
    float vertical_fov_degrees{60};
    float near_plane{0.1F}, far_plane{1000};
};

/// Column-major matrices consumed by the GPU. Depth convention is supplied by the backend.
struct CameraMatrices3D { std::array<float, 16> view{}, projection{}; };

/// Builds a finite view/projection pair atomically, rejecting invalid or degenerate cameras.
[[nodiscard]] inline bool make_camera_matrices(const Camera3D& camera, float aspect,
    bool homogeneous_depth, CameraMatrices3D& result) noexcept {
    using V = std::array<double, 3>;
    const auto vector = [](Point3D p) -> V { return {p.x, p.y, p.z}; };
    const auto dot = [](const V& a, const V& b) { return a[0]*b[0]+a[1]*b[1]+a[2]*b[2]; };
    const auto cross = [](const V& a, const V& b) -> V {
        return {a[1]*b[2]-a[2]*b[1], a[2]*b[0]-a[0]*b[2], a[0]*b[1]-a[1]*b[0]};
    };
    const auto normalize = [&](V& v) {
        const double length = std::sqrt(dot(v, v));
        if (!std::isfinite(length) || length < 1e-12) return false;
        for (auto& i : v) i /= length;
        return true;
    };
    const auto eye = vector(camera.eye), target = vector(camera.target);
    for (std::size_t i = 0; i < 3; ++i) {
        if (!std::isfinite(eye[i]) || !std::isfinite(target[i]) ||
            std::abs(eye[i]) > 1e6 || std::abs(target[i]) > 1e6) return false;
    }
    auto up = vector(camera.up);
    V z{eye[0]-target[0], eye[1]-target[1], eye[2]-target[2]};
    if (!normalize(z) || !normalize(up)) return false;
    auto x = cross(up,z);
    if (!normalize(x)) return false;
    auto y = cross(z,x);
    const double n = camera.near_plane, f = camera.far_plane;
    const double angle = camera.vertical_fov_degrees;
    if (!std::isfinite(aspect) || aspect <= 0 || !std::isfinite(angle) || angle < 1 || angle > 179 ||
        !std::isfinite(n) || !std::isfinite(f) || n < .001 || f <= n || f > 1e7) return false;
    const double scale = 1/std::tan(angle*std::numbers::pi/360);
    const std::array<double,16> view{x[0], y[0], z[0], 0,
        x[1], y[1], z[1], 0, x[2], y[2], z[2], 0, -dot(x,eye), -dot(y,eye), -dot(z,eye), 1};
    const std::array<double,16> projection{scale/aspect,0,0,0, 0,scale,0,0,
        0,0,homogeneous_depth ? (f+n)/(n-f) : f/(n-f),-1,
        0,0,homogeneous_depth ? 2*f*n/(n-f) : f*n/(n-f),0};
    CameraMatrices3D candidate;
    for (std::size_t i=0; i<16; ++i) {
        if (!std::isfinite(view[i]) || !std::isfinite(projection[i]) ||
            std::abs(view[i]) > std::numeric_limits<float>::max() ||
            std::abs(projection[i]) > std::numeric_limits<float>::max()) return false;
        candidate.view[i]=static_cast<float>(view[i]);
        candidate.projection[i]=static_cast<float>(projection[i]);
    }
    result=candidate;
    return true;
}

} // namespace forge::renderer
