# Coordinate System and Units

**Статус:** Draft 1.0 — baseline convention for all engine subsystems.

## 1. World convention

Forge uses a right-handed world coordinate system.

- +X: right;
- +Y: up;
- +Z: forward;
- rotations are represented internally by normalized quaternions for 3D transforms;
- Euler angles are an editor/display representation, not the canonical storage form.

The renderer, physics, animation, scene serialization and asset importers must use this convention. Backend adapters perform conversion at their boundaries.

## 2. 2D convention

- 2D gameplay lies in the XY plane.
- +X is right and +Y is up.
- Z is a depth/sorting coordinate, not a second gameplay plane.
- Screen coordinates are top-left origin with +Y downward; conversion occurs in viewport/render adapter only.
- Sprite pivots and positions use project units, not implicit pixel units.

This distinction prevents screen-space coordinates from leaking into physics or scene transforms.

## 3. 3D convention

- right-handed coordinates;
- +Y up;
- +Z forward for authored world-space content;
- camera view direction is represented by camera transform and view matrix; backend-specific clip-space conventions remain private.
- glTF/GLB importers convert source node transforms and animation data to Forge convention.

## 4. Units

Default physical units:
- distance: meter;
- mass: kilogram;
- time: second;
- angle: radian internally.

Projects may define display units, but runtime physics uses SI units. Import scale is explicit and stored in asset metadata. No importer silently guesses source units when they are ambiguous.

## 5. Physics adapters

Box2D and Jolt adapters receive Forge units and coordinate convention. Backend conversion is centralized. Physics debug draw must visually align with rendered transforms.

## 6. Serialization

Scene transform fields are stored in Forge coordinates. Quaternion serialization order and handedness are specified in the schema; no backend-native matrix layout is persisted.

## 7. Acceptance tests

- transform basis vectors match documented axes;
- 2D positive Y moves upward in world space;
- screen conversion maps world-up to screen-up;
- glTF fixture orientation matches expected reference;
- physics debug draw overlays rendered colliders;
- save/load preserves transform and rotation without drift.
