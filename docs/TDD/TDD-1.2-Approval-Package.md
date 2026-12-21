# Project Forge — TDD 1.2 Owner Review Package

**Status:** Documentation baseline approved by owner on 21 December 2026  
**Owner decisions:** Documentation baseline approved (OD-009) and implementation start separately authorized (OD-010), both on 21 December 2026.  
**Implementation status:** M1 build-infrastructure work has started on `implementation/m1-build-infrastructure`. This package records the approvals; it does not replace dependency provenance or release gates.

## 1. Purpose

This document is the compact review entry point for the TDD 1.2 architecture baseline and its supporting specifications. The full technical detail remains in TDD 1.2 and the linked module/API/data/security/testing documents.

The review asks the project owner to confirm that the documented product direction and architecture are the intended basis for implementation. It does not ask the owner to approve every future implementation detail or to decide deferred release/commercial questions prematurely.

## 2. Product direction captured in the baseline

Project Forge is intended to be a universal 2D, 2.5D and 3D game engine with a separate visual editor, beginner-friendly workflows, visual programming, C# scripting, AI-assisted creation and a local-first extension ecosystem.

The first delivery strategy is a working Windows desktop 2D vertical slice. The architecture preserves the path to 2.5D/3D and later Web export without making those later milestones prerequisites for the first working game-creation workflow.

Required product capabilities include:
- Scene, entity, asset, animation, audio, input and in-game UI workflows.
- Visual Logic alongside C# as a first-class game creation path.
- Project Intelligence for code/graph/structure analysis, previews, safe modularization and transactional fixes.
- AI Studio with local and cloud providers, agents, text/voice requests and host-authorized tools.
- Separate Editor and Engine Host processes, isolated plugins and a local library of templates/extensions.
- Automatic validation, diagnostics, undo/redo, backups, migration and recovery.
- Beginner and professional workspaces without maintaining separate incompatible project models.

## 3. Architecture baseline

| Area | Documented decision |
|---|---|
| Core | Hybrid Native C++20+ and Managed .NET; C ABI is the Native/Managed boundary. |
| Editor | Avalonia desktop application, separate from Engine Host. |
| Game scripting | C# is the only primary user-facing game scripting language. |
| Rendering | bgfx backend behind the Forge Renderer API. |
| Physics | Box2D for 2D and Jolt Physics for 3D behind Forge Physics API. |
| ECS | Custom archetype/chunk ECS with stable identity and generation-checked runtime handles. |
| Processes | Editor, Engine Host and workers use versioned local IPC; plugins are isolated processes. |
| AI | Local and cloud providers are equal provider classes; permissions and project writes remain host-side. |
| Extensions | Local-first template/plugin/package library; no mandatory online catalog. |
| Data | Versioned JSON for editable project data, binary runtime resources, SQLite for local asset index/cache. |
| First delivery | Windows desktop, 2D vertical slice; 2.5D/3D and Web export are later milestones. |

Detailed decisions and contracts are in TDD 1.2, ADR Register, Architecture Specification, Module System Specification, Module Registry and Module API Contract Matrix.

## 4. Documentation and validation evidence

The documentation baseline currently contains 22 registered modules and 22 matching Module API Contract Matrix rows, backed by 21 unique module specification documents (Platform Contracts and Platform Host intentionally share one specification).

| Check | Result | Evidence boundary |
|---|---:|---|
| Module registry ↔ API matrix | 22/22 exact ID match | Static repository comparison |
| Native ABI Function Catalog ↔ overview | 24/24 function names match | Documentation inventory comparison; no compiled ABI |
| IPC policy ↔ argument schemas ↔ result schemas | 31/31 commands match in all three inventories | Documentation/schema mapping; no IPC runtime |
| JSON Schema Draft 2020-12 | 10/10 schemas pass metaschema checks | Authoritative validation with jsonschema 4.26.0 |
| Local/relative JSON Schema references | 101/101 resolve | Validator registry resolution |
| Fixture schema-stage outcomes | 152/152 match expectations | 95 positive accepted, 52 negative rejected, 5 semantic-negative fixtures accepted at schema layer |
| Semantic smoke-check | 5/5 existing semantic-negative cases detected | Temporary audit script only; not a maintained validator |
| Documentation links | 50/50 relative links resolve | 50 Markdown documents checked (48 under docs/ plus root README and CHANGELOG) |
| Duplicate headings | 0 found | 48 docs Markdown files scanned |

Full details are in Documentation Audit Report AUD-064 through AUD-075. These checks do not claim a compiled engine, runtime behavior, platform sandbox enforcement, migration execution or CI.

## 5. Remaining implementation and release gates

These items are documented and intentionally deferred to implementation/prototype milestones. They are not represented as already tested.

### Before the corresponding stable releases

- Implement and maintain the semantic validator described in Semantic Validation Catalog; add fixtures for semantic rules not yet covered by the current five negative fixtures.
- Integrate schema, semantic, module manifest and dependency-graph checks into CI.
- Implement migration handlers and execute the 17 scenario classes in Migration Test Matrix when real schema-version transitions exist.
- Run ABI layout, native/managed ownership, IPC runtime, cancellation, crash-recovery and concurrency contract tests.
- Validate per-platform peer authentication, process isolation and plugin sandbox enforcement.
- Freeze exact public source signatures and generated headers per stable API package.

### After implementation authorization and before dependent milestones

- .NET hostfxr lifecycle and Native/Managed callback/ownership proof.
- Avalonia native viewport embedding and input/focus/DPI behavior.
- bgfx initialization, shader compiler/toolchain and packaging.
- Box2D/Jolt integration with the Forge job/scheduling model.
- OS-level process containment and sandbox guarantees.
- Dependency retrieval, license/provenance inspection, immutable version/hash lock and clean integration build.

The exact dependency lock is deliberately not fabricated before source retrieval and clean-build validation.

## 6. Owner decisions

| Decision | Current status | When a choice is required |
|---|---|---|
| OD-001 — source license | Deferred; no license is inferred or added | Before first public release or external contribution |
| OD-002 — product/revenue model | Deferred; local-first AI proposal is not an approved business model | Before public product/commercial announcement |
| OD-003 — official support matrix | Windows 11 x64 official baseline; Windows 10 22H2 legacy compatibility | Before each platform release candidate |
| OD-004 — documentation language | Russian user guidance; English API/code identifiers | Before publishing the user manual |
| OD-005 — telemetry | Off by default; crash upload only with explicit consent | Revisit before installer/release |
| OD-006 — extension distribution | Local-first; online catalog optional | Revisit before plugin library release |
| OD-007 — asset/template licensing | Explicit provenance/license required; unverified content excluded | Before bundling content |
| OD-008 — primary C# Game SDK style | Approved: Entity/Behaviour primary; advanced ECS professional layer | Product direction approved; exact signatures freeze before first stable SDK |

OD-001 and OD-002 do not block internal implementation under the documented current constraints. No third-party asset/code may be bundled without verified rights.

## 7. Approval boundary

Two separate owner decisions are required:

1. **Documentation approval:** confirm that TDD 1.2 and its supporting specifications accurately describe the intended product and architecture baseline.
2. **Implementation authorization:** explicitly permit the team to begin the implementation roadmap, starting with M1 build infrastructure and the approved 2D-first vertical-slice plan. **Approved 21 December 2026 (OD-010).**

Approval of the documentation alone does not authorize implementation. Implementation authorization does not authorize public release, commercial distribution, or use of third-party materials without their separate required reviews.

Both decisions were explicitly received on 21 December 2026. M1 implementation is authorized. This does not authorize public release, unreviewed third-party dependencies or commercial distribution.

## 8. Review references

- [TDD 1.2](TDD-1.2.md)
- [Project Status](../PROJECT-STATUS.md)
- [Documentation Index](../README.md)
- [Architecture Decision Register](../ADR/README.md)
- [Owner Decisions Register](../Decisions/Owner-Decisions.md)
- [Documentation Audit Report](../Architecture/Documentation-Audit-Report.md)
- [Module Registry](../Architecture/module-registry.json)
- [Module API Contract Matrix](../Architecture/Module-API-Contract-Matrix.md)
- [Semantic Validation Catalog](../Testing/Semantic-Validation-Catalog.md)
- [Migration Test Matrix](../DataFormats/Migration-Test-Matrix.md)



## 9. Owner approval record

**Documentation baseline: APPROVED — 21 December 2026 (OD-009).** The project owner approved TDD 1.2 and its supporting specifications. The separate implementation authorization was subsequently granted under OD-010 on the same date; M1 is authorized and underway.


## 10. Implementation authorization record

**M1 implementation: AUTHORIZED — 21 December 2026 (OD-010).** Work has begun on branch `implementation/m1-build-infrastructure`. The first slice establishes build automation and toolchain smoke tests only; it does not claim that engine modules are implemented or verified.


## 11. Post-approval M1 evidence

Windows CI run #82 passed on 21 December 2026. It validated 11 Draft 2020-12 schemas, 102 offline references, 161 fixtures (96 schema-pass, 53 schema-fail, 12 semantic-negative), all ten semantic rule IDs, six validator unit tests, the 22-module registry, the empty third-party dependency manifest, native C++20 build/CTest and managed .NET 10 build/self-test. The uploaded build manifest and artifact hashes were independently checked. The uploaded build manifest and artifact hashes were independently checked. This evidence verifies M1 infrastructure only; no Engine Core, Editor, Engine Host or playable game functionality is claimed.
