"""Unit tests for deterministic Project Forge semantic validation rules."""

from __future__ import annotations

import tempfile
import unittest
from pathlib import Path

from tools.validation.validate_schemas import (
    ValidationFailure,
    find_dependency_cycles,
    load_json_file,
    safe_repository_path,
    validate_dependency_manifest,
    validate_graph,
    validate_ipc_sequence,
    validate_module_registry,
    validate_semantics,
)


def make_module(
    module_id: str,
    display_name: str,
    process_role: str | None = None,
    dependencies: list[dict] | None = None,
    specification: str = "docs/spec.md",
) -> dict:
    """Create the smallest valid module-registry record used by semantic unit tests."""
    return {
        "module_id": module_id,
        "display_name": display_name,
        "contract_version": "1.0.0",
        "status": "draft",
        "kind": "runtime_service",
        "execution_boundary": "library" if process_role is None else "engine_host",
        "dependencies": dependencies or [],
        "external_contracts": [],
        "specification": specification,
        "process_role": process_role,
    }




def make_package(package_id: str, dependencies: list[str] | None = None) -> dict:
    """Create a valid third-party manifest record for dependency-graph unit tests."""
    return {
        "package_id": package_id,
        "name": package_id,
        "version_or_commit": "1.0.0",
        "source_kind": "release_archive",
        "source_url": "https://example.invalid/archive.zip",
        "retrieval_date_utc": "2026-12-21T00:00:00Z",
        "archive_sha256": "a" * 64,
        "license_expression": "MIT",
        "license_file_path": "LICENSES.md",
        "transitive_dependencies": dependencies or [],
        "local_patches": [],
        "supported_platforms": ["windows-x64"],
        "build_options": {},
        "validation_status": "candidate",
        "review_reference": "unit-test-only",
    }

class SemanticValidationTests(unittest.TestCase):
    """Exercise semantic invariants independently of JSON Schema fixture validation."""

    def test_json_loader_rejects_duplicate_keys_and_nonstandard_constants(self) -> None:
        """Reject ambiguous duplicate object keys and non-JSON NaN/Infinity values."""
        with tempfile.TemporaryDirectory() as temporary_directory:
            root = Path(temporary_directory)
            duplicate_path = root / "duplicate.json"
            duplicate_path.write_text('{"value": 1, "value": 2}', encoding="utf-8")
            with self.assertRaises(ValidationFailure):
                load_json_file(duplicate_path, root)

            constant_path = root / "constant.json"
            constant_path.write_text('{"value": NaN}', encoding="utf-8")
            with self.assertRaises(ValidationFailure):
                load_json_file(constant_path, root)

    def test_item_catalogue_identity_and_capacity(self) -> None:
        """Old project manifests need no item list; item keys stay exact and public."""
        schema = "forgeproj.schema.json"
        root = Path(".")
        item = {"id": "810c03f7-62a8-4efb-8606-90e37084cb5a", "name": "Аптечка",
                "quantity_key": "Inventory.Medkits", "icon": "Assets/Sprites/medkit.png",
                "pickup_amount": 2, "capacity": 10, "use_mode": "heal", "cost": 1, "healing": 25}
        self.assertEqual([], validate_semantics({}, schema, root))
        self.assertEqual([], validate_semantics({"items": [item]}, schema, root))
        bad = dict(item, quantity_key="ForgePickup.hidden", icon="Assets/Sprites/../medkit.png", capacity=1)
        self.assertEqual({"SEM-PROJECT-ITEM-001", "SEM-PROJECT-ITEM-002", "SEM-PROJECT-ITEM-004", "SEM-PROJECT-ITEM-005"},
                         {d["rule_id"] for d in validate_semantics({"items": [item, bad]}, schema, root)})
 
    def test_ipc_uint64_boundaries(self) -> None:
        """Accept zero and uint64 max; reject overflow, signs, whitespace and Unicode digits."""
        self.assertEqual([], validate_ipc_sequence("0"))
        self.assertEqual([], validate_ipc_sequence("18446744073709551615"))
        self.assertEqual("SEM-IPC-001", validate_ipc_sequence("18446744073709551616")[0]["rule_id"])
        self.assertEqual("SEM-IPC-001", validate_ipc_sequence("-1")[0]["rule_id"])
        self.assertEqual("SEM-IPC-001", validate_ipc_sequence(" 1")[0]["rule_id"])
        self.assertEqual("SEM-IPC-001", validate_ipc_sequence("١")[0]["rule_id"])

    def test_graph_local_references(self) -> None:
        """Reject dangling function/event entry nodes and exposed variable references."""
        graph = {
            "variables": [],
            "functions": [{"entry_node_id": "missing-function-node"}],
            "events": [{"entry_node_id": "missing-event-node"}],
            "nodes": [],
            "exposed_parameters": [{"variable_id": "missing-variable"}],
        }
        diagnostics = validate_graph(graph)
        rule_ids = {item["rule_id"] for item in diagnostics}
        self.assertIn("SEM-GRAPH-001", rule_ids)
        self.assertIn("SEM-GRAPH-002", rule_ids)
        self.assertEqual(3, len(diagnostics))

    def test_graph_function_call_references(self) -> None:
        """Resolve local function calls, rejecting absent or non-string targets."""
        graph = {
            "functions": [{"id": "function", "entry_node_id": "entry"}],
            "nodes": [
                {"id": "entry", "node_type_id": "forge.function.entry"},
                {"id": "call", "node_type_id": "forge.function.call",
                 "properties": {"function_id": "function"}},
            ],
        }
        self.assertEqual([], validate_graph(graph))
        for target in ("missing", None, [], 42):
            graph["nodes"][1]["properties"]["function_id"] = target
            self.assertEqual("SEM-GRAPH-003", validate_graph(graph)[0]["rule_id"])

    def test_module_registry_semantic_invariants(self) -> None:
        """Detect duplicate IDs, missing/name-based dependencies, role mismatch, unsafe paths and cycles."""
        with tempfile.TemporaryDirectory() as temporary_directory:
            root = Path(temporary_directory)
            (root / "docs").mkdir()
            (root / "docs/spec.md").write_text("specification fixture", encoding="utf-8")

            module_a = make_module(
                "forge.a",
                "Module A",
                process_role="editor",
                dependencies=[
                    {"module_id": "forge.b", "version_range": "^1.0.0", "mode": "in_process"},
                    {"module_id": "forge.balias", "version_range": "^1.0.0", "mode": "ipc"},
                    {"module_id": "forge.missing", "version_range": "^1.0.0", "mode": "ipc"},
                ],
            )
            module_b = make_module("forge.b", "forge.balias", process_role="engine_host")
            module_c = make_module(
                "forge.c",
                "Module C",
                dependencies=[{"module_id": "forge.d", "version_range": "^1.0.0", "mode": "in_process"}],
            )
            module_d = make_module(
                "forge.d",
                "Module D",
                dependencies=[{"module_id": "forge.c", "version_range": "^1.0.0", "mode": "in_process"}],
            )
            duplicate_a = make_module("forge.a", "Duplicate A")
            unsafe_path = make_module("forge.path", "Unsafe Path", specification="../README.md")

            registry = {
                "format": "forge.module-registry",
                "schema_version": 1,
                "registry_version": "1.0.0",
                "modules": [module_a, module_b, module_c, module_d, duplicate_a, unsafe_path],
            }

            diagnostics = validate_module_registry(registry, root)
            rule_ids = {item["rule_id"] for item in diagnostics}
            self.assertTrue(
                {
                    "SEM-MOD-001",
                    "SEM-MOD-002",
                    "SEM-MOD-003",
                    "SEM-MOD-004",
                    "SEM-MOD-005",
                    "SEM-MOD-006",
                }.issubset(rule_ids),
                rule_ids,
            )


    def test_empty_dependency_manifest_passes(self) -> None:
        """Accept an empty manifest before any engine dependency has passed admission review."""
        with tempfile.TemporaryDirectory() as temporary_directory:
            root = Path(temporary_directory)
            manifest = {"format": "forge.third-party-manifest", "schema_version": 1, "packages": []}
            self.assertEqual([], validate_dependency_manifest(manifest, root))

    def test_dependency_manifest_rejects_missing_targets_and_cycles(self) -> None:
        """Reject unresolved dependency IDs and cyclic third-party dependency graphs."""
        with tempfile.TemporaryDirectory() as temporary_directory:
            root = Path(temporary_directory)
            (root / "LICENSES.md").write_text("fixture license reference", encoding="utf-8")
            manifest = {
                "format": "forge.third-party-manifest",
                "schema_version": 1,
                "packages": [
                    make_package("thirdparty.alpha", ["thirdparty.beta"]),
                    make_package("thirdparty.beta", ["thirdparty.alpha"]),
                    make_package("thirdparty.gamma", ["thirdparty.missing"]),
                    make_package("thirdparty.gamma"),
                ],
            }
            diagnostics = validate_dependency_manifest(manifest, root)
            self.assertIn("SEM-DEP-001", {item["rule_id"] for item in diagnostics})
            self.assertTrue(any("cycle" in item["message"] for item in diagnostics))
            self.assertTrue(any("does not resolve" in item["message"] for item in diagnostics))

    def test_iterative_cycle_detection_handles_deep_graphs(self) -> None:
        """Handle long dependency chains without relying on Python's recursion limit."""
        graph = {
            f"node.{index}": [f"node.{index + 1}"]
            for index in range(3000)
        }
        graph["node.3000"] = []
        self.assertEqual([], find_dependency_cycles(graph, "TEST-CYCLE", "/graph"))

        graph["node.3000"] = ["node.0"]
        diagnostics = find_dependency_cycles(graph, "TEST-CYCLE", "/graph")
        self.assertEqual(1, len(diagnostics))
        self.assertEqual("TEST-CYCLE", diagnostics[0]["rule_id"])

    def test_iterative_cycle_detection_reports_distinct_cycles_once(self) -> None:
        """Report separate directed cycles deterministically without duplicate diagnostics."""
        graph = {
            "node.a": ["node.b", "node.c"],
            "node.b": ["node.a"],
            "node.c": ["node.d"],
            "node.d": ["node.c"],
        }
        diagnostics = find_dependency_cycles(graph, "TEST-CYCLE", "/graph")
        self.assertEqual(2, len(diagnostics))
        self.assertEqual(diagnostics, find_dependency_cycles(graph, "TEST-CYCLE", "/graph"))

    def test_dependency_manifest_rejects_unsafe_paths_and_non_https_origins(self) -> None:
        """Reject path traversal in license/patch paths and non-HTTPS package origins."""
        with tempfile.TemporaryDirectory() as temporary_directory:
            root = Path(temporary_directory)
            package = make_package("thirdparty.unsafe")
            package["source_url"] = "http://example.invalid/archive.zip"
            package["license_file_path"] = "../LICENSES.md"
            package["local_patches"] = ["../patches/fix.patch"]
            manifest = {
                "format": "forge.third-party-manifest",
                "schema_version": 1,
                "packages": [package],
            }
            diagnostics = validate_dependency_manifest(manifest, root)
            self.assertEqual(3, len(diagnostics))
            self.assertEqual({"SEM-DEP-001"}, {item["rule_id"] for item in diagnostics})

    def test_repository_path_rejects_symlink_components(self) -> None:
        """Reject symbolic links even when their targets remain inside the repository root."""
        with tempfile.TemporaryDirectory() as temporary_directory:
            temporary_root = Path(temporary_directory)
            root = temporary_root / "repository"
            root.mkdir()
            (root / "docs").mkdir()
            (root / "docs/spec.md").write_text("specification", encoding="utf-8")
            self.assertEqual((True, ""), safe_repository_path("docs/spec.md", root))
            self.assertFalse(safe_repository_path("../outside.md", root)[0])

            link = root / "linked-docs"
            try:
                link.symlink_to(root / "docs", target_is_directory=True)
            except (OSError, NotImplementedError):
                self.skipTest("The current Windows runner does not permit symbolic-link creation.")

            self.assertFalse(safe_repository_path("linked-docs/spec.md", root)[0])

    def test_valid_module_registry(self) -> None:
        """Accept a valid reusable-library registry with an existing repository-relative specification."""
        with tempfile.TemporaryDirectory() as temporary_directory:
            root = Path(temporary_directory)
            (root / "docs").mkdir()
            (root / "docs/spec.md").write_text("valid specification", encoding="utf-8")
            registry = {
                "format": "forge.module-registry",
                "schema_version": 1,
                "registry_version": "1.0.0",
                "modules": [make_module("forge.core", "Core")],
            }
            self.assertEqual([], validate_module_registry(registry, root))


if __name__ == "__main__":
    unittest.main()
