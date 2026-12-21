"""Unit tests for deterministic Project Forge semantic validation rules."""

from __future__ import annotations

import tempfile
import unittest
from pathlib import Path

from tools.validation.validate_schemas import (
    validate_graph,
    validate_ipc_sequence,
    validate_module_registry,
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


class SemanticValidationTests(unittest.TestCase):
    """Exercise semantic invariants independently of JSON Schema fixture validation."""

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
                    {"module_id": "forge.b-alias", "version_range": "^1.0.0", "mode": "ipc"},
                    {"module_id": "forge.missing", "version_range": "^1.0.0", "mode": "ipc"},
                ],
            )
            module_b = make_module("forge.b", "forge.b-alias", process_role="engine_host")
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
