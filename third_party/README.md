# Third-Party Components

The authoritative inventory is manifest.json, validated against manifest.schema.json and the repository semantic validator.

## Admission rules

A component is not approved merely because it appears in the planning inventory. Before a third-party component can be used by a Forge build or bundled into a release, its manifest entry must include:

- canonical package ID and exact version or immutable commit;
- canonical HTTPS source and retrieval timestamp;
- SHA-256 of the retrieved archive/package;
- SPDX license expression and the actual license file path;
- transitive dependency IDs;
- local patch list, supported platforms and build options;
- validation status and a review reference.

The validator rejects duplicate IDs, unresolved dependency references, dependency cycles, unsafe/missing license paths and non-HTTPS origins. A package with validation_status=approved still requires human source, license and security review; the manifest is evidence, not an automated legal or malware verdict.

## Current inventory

Box2D is recorded as a candidate for an isolated, opt-in adapter build, not approved for distribution. Its pinned archive, source comparison and review limits are recorded in box2d-review.md. Other candidate libraries remain in docs/Build/Dependency-Inventory.md.

CI-only Python packages used by the repository validator are separately locked in requirements-ci.txt and documented in docs/Build/Validation-Toolchain-Provenance.md. They are not Forge runtime dependencies.
