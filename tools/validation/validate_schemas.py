#!/usr/bin/env python3
"""Validate Project Forge JSON Schemas, fixtures and deterministic semantic invariants."""

from __future__ import annotations

import argparse
import hashlib
import json
import re
import stat
import sys
import unicodedata
from pathlib import Path
from urllib.parse import urljoin

from jsonschema import Draft202012Validator, FormatChecker
from referencing import Registry, Resource
from referencing.exceptions import NoSuchResource

MAX_JSON_BYTES = 20 * 1024 * 1024
MAX_NESTING_DEPTH = 128
MAX_COLLECTION_ITEMS = 100_000
MAX_STRING_LENGTH = 1_000_000
UINT64_MAX = 18_446_744_073_709_551_615
MODULE_ID_PATTERN = re.compile(r"^forge(?:\.[a-z0-9]+)+$")


class ValidationFailure(Exception):
    """Raised when a repository validation contract fails."""


def add_diagnostic(items: list[dict], rule_id: str, path: str, message: str) -> None:
    """Append one stable, machine-readable semantic diagnostic."""
    items.append({
        "rule_id": rule_id,
        "code": rule_id.lower().replace("-", "."),
        "path": path,
        "message": message,
    })


def check_input_bounds(value: object, source: str) -> None:
    """Reject excessive JSON nesting, collection sizes and string lengths."""
    stack = [(value, 0)]
    while stack:
        current, depth = stack.pop()
        if depth > MAX_NESTING_DEPTH:
            raise ValidationFailure(f"{source}: maximum JSON nesting depth exceeded.")
        if isinstance(current, str) and len(current) > MAX_STRING_LENGTH:
            raise ValidationFailure(f"{source}: maximum string length exceeded.")
        if isinstance(current, dict):
            if len(current) > MAX_COLLECTION_ITEMS:
                raise ValidationFailure(f"{source}: object property limit exceeded.")
            stack.extend((item, depth + 1) for item in current.values())
        elif isinstance(current, list):
            if len(current) > MAX_COLLECTION_ITEMS:
                raise ValidationFailure(f"{source}: array item limit exceeded.")
            stack.extend((item, depth + 1) for item in current)



def reject_duplicate_json_keys(pairs: list[tuple[str, object]]) -> dict:
    """Reject duplicate object keys instead of silently accepting the last occurrence."""
    result: dict[str, object] = {}
    for key, value in pairs:
        if key in result:
            raise ValidationFailure(f"duplicate JSON object key: {key}")
        result[key] = value
    return result


def reject_non_json_constant(value: str) -> None:
    """Reject Python JSON decoder extensions such as NaN and Infinity."""
    raise ValidationFailure(f"non-standard JSON numeric constant is not permitted: {value}")

def load_json_file(path: Path, root: Path) -> object:
    """Load bounded UTF-8 JSON only from a path contained in the repository."""
    repository_root = root.resolve()
    resolved = path.resolve(strict=True)
    try:
        resolved.relative_to(repository_root)
    except ValueError as error:
        raise ValidationFailure(f"Refusing to read outside repository root: {path}") from error

    if not resolved.is_file():
        raise ValidationFailure(f"Expected a regular JSON file: {path}")
    if resolved.stat().st_size > MAX_JSON_BYTES:
        raise ValidationFailure(f"JSON file exceeds the {MAX_JSON_BYTES}-byte limit: {path}")

    try:
        value = json.loads(
            resolved.read_text(encoding="utf-8-sig"),
            object_pairs_hook=reject_duplicate_json_keys,
            parse_constant=reject_non_json_constant,
        )
    except (OSError, UnicodeError, json.JSONDecodeError, RecursionError) as error:
        raise ValidationFailure(f"Unable to parse {path}: {error}") from error

    check_input_bounds(value, str(path))
    return value


def safe_repository_path(raw_path: object, root: Path) -> tuple[bool, str]:
    """Resolve a canonical repository-relative path while rejecting symlink and reparse components."""
    if not isinstance(raw_path, str) or not raw_path:
        return False, "path is empty or is not a string"
    if "\\\\" in raw_path or ":" in raw_path or raw_path.startswith("/"):
        return False, "path is not canonical repository-relative POSIX syntax"

    segments = raw_path.split("/")
    if any(segment in ("", ".", "..") for segment in segments):
        return False, "path contains an empty, current-directory or traversal segment"

    try:
        repository_root = root.resolve(strict=True)
        candidate = repository_root
        for segment in segments:
            candidate = candidate / segment
            # Reject aliases even when they resolve back inside the repository.
            if candidate.is_symlink():
                return False, "path contains a symbolic link"
            is_junction = getattr(candidate, "is_junction", lambda: False)
            if is_junction():
                return False, "path contains a Windows junction"
            if not candidate.exists():
                return False, "target file does not exist"
            # Windows reparse points include more than ordinary symbolic links.
            file_attributes = getattr(candidate.lstat(), "st_file_attributes", 0)
            reparse_flag = getattr(stat, "FILE_ATTRIBUTE_REPARSE_POINT", 0x400)
            if file_attributes & reparse_flag:
                return False, "path contains a Windows reparse point"

        resolved = candidate.resolve(strict=True)
        resolved.relative_to(repository_root)
    except FileNotFoundError:
        return False, "target file does not exist"
    except (OSError, RuntimeError, ValueError):
        return False, "path escapes the repository root or cannot be resolved"

    if not resolved.is_file():
        return False, "target is not a regular file"
    return True, ""


def validate_ipc_sequence(sequence: object) -> list[dict]:
    """Validate an IPC sequence as bounded ASCII decimal uint64 without floating-point conversion."""
    diagnostics: list[dict] = []
    if not isinstance(sequence, str) or not re.fullmatch(r"[0-9]{1,20}", sequence):
        add_diagnostic(
            diagnostics,
            "SEM-IPC-001",
            "/sequence",
            "sequence must contain 1 to 20 ASCII decimal digits",
        )
        return diagnostics

    if int(sequence, 10) > UINT64_MAX:
        add_diagnostic(
            diagnostics,
            "SEM-IPC-001",
            "/sequence",
            "sequence exceeds the unsigned 64-bit maximum",
        )
    return diagnostics


def validate_graph(graph: dict) -> list[dict]:
    """Validate graph-local entry-node, function call and exposed-variable references."""
    diagnostics: list[dict] = []
    node_ids = {
        node.get("id")
        for node in graph.get("nodes", [])
        if isinstance(node, dict) and isinstance(node.get("id"), str)
    }
    variable_ids = {
        variable.get("id")
        for variable in graph.get("variables", [])
        if isinstance(variable, dict) and isinstance(variable.get("id"), str)
    }

    for collection_name in ("functions", "events"):
        for index, entry in enumerate(graph.get(collection_name, [])):
            if not isinstance(entry, dict):
                continue
            node_id = entry.get("entry_node_id")
            if node_id not in node_ids:
                add_diagnostic(
                    diagnostics,
                    "SEM-GRAPH-001",
                    f"/{collection_name}/{index}/entry_node_id",
                    f"entry node '{node_id}' does not resolve in this graph",
                )

    function_ids = {
        function.get("id")
        for function in graph.get("functions", [])
        if isinstance(function, dict) and isinstance(function.get("id"), str)
    }
    for index, node in enumerate(graph.get("nodes", [])):
        if not isinstance(node, dict) or node.get("node_type_id") != "forge.function.call":
            continue
        properties = node.get("properties")
        target = properties.get("function_id") if isinstance(properties, dict) else None
        if not isinstance(target, str) or target not in function_ids:
            add_diagnostic(
                diagnostics,
                "SEM-GRAPH-003",
                f"/nodes/{index}/properties/function_id",
                "call target does not resolve to a local function",
            )

    for index, parameter in enumerate(graph.get("exposed_parameters", [])):
        if not isinstance(parameter, dict):
            continue
        variable_id = parameter.get("variable_id")
        if variable_id not in variable_ids:
            add_diagnostic(
                diagnostics,
                "SEM-GRAPH-002",
                f"/exposed_parameters/{index}/variable_id",
                f"variable '{variable_id}' does not resolve in this graph",
            )

    return diagnostics



def find_dependency_cycles(
    graph: dict[str, list[str]],
    rule_id: str,
    diagnostic_path: str,
) -> list[dict]:
    """Find directed dependency cycles iteratively to avoid recursion limits on large manifests."""
    diagnostics: list[dict] = []
    visit_state: dict[str, int] = {}
    active_path: list[str] = []
    active_positions: dict[str, int] = {}
    reported_cycles: set[tuple[str, ...]] = set()

    for root_id in sorted(graph):
        if visit_state.get(root_id, 0) != 0:
            continue

        visit_state[root_id] = 1
        active_positions[root_id] = 0
        active_path.append(root_id)
        frames: list[tuple[str, object]] = [
            (root_id, iter(sorted(set(graph.get(root_id, [])))))
        ]

        while frames:
            current_id, neighbors = frames[-1]
            try:
                dependency_id = next(neighbors)
            except StopIteration:
                frames.pop()
                finished_id = active_path.pop()
                active_positions.pop(finished_id, None)
                visit_state[finished_id] = 2
                continue

            state = visit_state.get(dependency_id, 0)
            if state == 0:
                visit_state[dependency_id] = 1
                active_positions[dependency_id] = len(active_path)
                active_path.append(dependency_id)
                frames.append(
                    (dependency_id, iter(sorted(set(graph.get(dependency_id, [])))))
                )
            elif state == 1:
                cycle_body = active_path[active_positions[dependency_id]:]
                rotations = [
                    tuple(cycle_body[index:] + cycle_body[:index])
                    for index in range(len(cycle_body))
                ]
                canonical_body = min(rotations)
                canonical_cycle = canonical_body + (canonical_body[0],)
                if canonical_cycle in reported_cycles:
                    continue
                reported_cycles.add(canonical_cycle)
                cycle = tuple(cycle_body + [dependency_id])
                add_diagnostic(
                    diagnostics,
                    rule_id,
                    diagnostic_path,
                    "dependency cycle: " + " -> ".join(cycle),
                )

    diagnostics.sort(key=lambda item: (item["rule_id"], item["path"], item["message"]))
    return diagnostics

def validate_module_registry(registry_document: dict, root: Path) -> list[dict]:
    """Validate canonical module identity, dependencies, process roles, safe paths and dependency cycles."""
    diagnostics: list[dict] = []
    modules = registry_document.get("modules", [])
    module_index: dict[str, list[dict]] = {}
    display_names: set[str] = set()
    specification_paths: set[str] = set()

    for index, module in enumerate(modules):
        if not isinstance(module, dict):
            continue
        module_id = module.get("module_id")
        display_name = module.get("display_name")
        specification = module.get("specification")
        if isinstance(display_name, str):
            display_names.add(display_name)
        if isinstance(specification, str):
            specification_paths.add(specification)

        if not isinstance(module_id, str) or not MODULE_ID_PATTERN.fullmatch(module_id):
            add_diagnostic(
                diagnostics,
                "SEM-MOD-001",
                f"/modules/{index}/module_id",
                "module_id is not a canonical lowercase forge.* identifier",
            )
        else:
            module_index.setdefault(module_id, []).append(module)

        if not isinstance(specification, str) or not specification.startswith("docs/") or not specification.endswith(".md"):
            add_diagnostic(
                diagnostics,
                "SEM-MOD-004",
                f"/modules/{index}/specification",
                "module specification must reference a Markdown file under docs/",
            )
        else:
            valid_path, path_error = safe_repository_path(specification, root)
            if not valid_path:
                add_diagnostic(
                    diagnostics,
                    "SEM-MOD-004",
                    f"/modules/{index}/specification",
                    path_error,
                )

    for module_id, entries in sorted(module_index.items()):
        if len(entries) > 1:
            for index, module in enumerate(modules):
                if isinstance(module, dict) and module.get("module_id") == module_id:
                    add_diagnostic(
                        diagnostics,
                        "SEM-MOD-001",
                        f"/modules/{index}/module_id",
                        f"duplicate module_id '{module_id}' appears {len(entries)} times",
                    )

    graph: dict[str, list[str]] = {
        module_id: [] for module_id, entries in module_index.items() if len(entries) == 1
    }

    for consumer_index, consumer in enumerate(modules):
        if not isinstance(consumer, dict):
            continue
        consumer_id = consumer.get("module_id")
        consumer_role = consumer.get("process_role")
        for dependency_index, dependency in enumerate(consumer.get("dependencies", [])):
            if not isinstance(dependency, dict):
                continue
            provider_id = dependency.get("module_id")
            mode = dependency.get("mode")
            providers = module_index.get(provider_id, [])

            if len(providers) != 1:
                add_diagnostic(
                    diagnostics,
                    "SEM-MOD-002",
                    f"/modules/{consumer_index}/dependencies/{dependency_index}/module_id",
                    f"dependency target '{provider_id}' does not resolve to exactly one module",
                )
                if provider_id in display_names or provider_id in specification_paths:
                    add_diagnostic(
                        diagnostics,
                        "SEM-MOD-006",
                        f"/modules/{consumer_index}/dependencies/{dependency_index}/module_id",
                        "dependency reference appears to use a display name or file path instead of stable module_id",
                    )
                continue

            provider = providers[0]
            if provider_id == consumer_id:
                add_diagnostic(
                    diagnostics,
                    "SEM-MOD-002",
                    f"/modules/{consumer_index}/dependencies/{dependency_index}/module_id",
                    "a module may not depend on itself",
                )

            provider_role = provider.get("process_role")
            mode_valid = True
            if mode == "in_process":
                if provider_role is None:
                    mode_valid = consumer_role is None or isinstance(consumer_role, str)
                else:
                    mode_valid = consumer_role is not None and consumer_role == provider_role
            elif mode == "ipc":
                mode_valid = (
                    isinstance(consumer_role, str)
                    and isinstance(provider_role, str)
                    and consumer_role != provider_role
                )

            if not mode_valid:
                add_diagnostic(
                    diagnostics,
                    "SEM-MOD-003",
                    f"/modules/{consumer_index}/dependencies/{dependency_index}/mode",
                    f"dependency mode '{mode}' is incompatible with process roles "
                    f"'{consumer_role}' and '{provider_role}'",
                )

            if consumer_id in graph and provider_id in graph and consumer_id != provider_id:
                graph[consumer_id].append(provider_id)

    diagnostics.extend(find_dependency_cycles(graph, "SEM-MOD-005", "/modules"))
    diagnostics.sort(key=lambda item: (item["rule_id"], item["path"], item["message"]))
    return diagnostics


def validate_dependency_manifest(manifest: dict, root: Path) -> list[dict]:
    """Validate dependency IDs, origin policy, license paths and an acyclic dependency graph."""
    diagnostics: list[dict] = []
    packages = manifest.get("packages", [])
    package_index: dict[str, list[dict]] = {}
    dependency_graph: dict[str, list[str]] = {}

    for index, package in enumerate(packages):
        if not isinstance(package, dict):
            continue
        package_id = package.get("package_id")
        if not isinstance(package_id, str) or not re.fullmatch(
            r"^thirdparty(?:\.[a-z0-9]+)+$", package_id
        ):
            add_diagnostic(
                diagnostics,
                "SEM-DEP-001",
                f"/packages/{index}/package_id",
                "package_id is not a canonical thirdparty.* identifier",
            )
        else:
            package_index.setdefault(package_id, []).append(package)
            dependency_graph.setdefault(package_id, [])

        source_url = package.get("source_url")
        if not isinstance(source_url, str) or not source_url.startswith("https://"):
            add_diagnostic(
                diagnostics,
                "SEM-DEP-001",
                f"/packages/{index}/source_url",
                "third-party source URL must use HTTPS",
            )

        for field in ("license_file_path",):
            valid_path, path_error = safe_repository_path(package.get(field), root)
            if not valid_path:
                add_diagnostic(
                    diagnostics,
                    "SEM-DEP-001",
                    f"/packages/{index}/{field}",
                    path_error,
                )

        for patch_index, patch_path in enumerate(package.get("local_patches", [])):
            valid_path, path_error = safe_repository_path(patch_path, root)
            if not valid_path:
                add_diagnostic(
                    diagnostics,
                    "SEM-DEP-001",
                    f"/packages/{index}/local_patches/{patch_index}",
                    path_error,
                )

    for package_id, entries in sorted(package_index.items()):
        if len(entries) > 1:
            for index, package in enumerate(packages):
                if isinstance(package, dict) and package.get("package_id") == package_id:
                    add_diagnostic(
                        diagnostics,
                        "SEM-DEP-001",
                        f"/packages/{index}/package_id",
                        f"duplicate package_id '{package_id}' appears {len(entries)} times",
                    )

    for consumer_index, package in enumerate(packages):
        if not isinstance(package, dict):
            continue
        consumer_id = package.get("package_id")
        for dependency_index, dependency_id in enumerate(package.get("transitive_dependencies", [])):
            providers = package_index.get(dependency_id, [])
            if len(providers) != 1:
                add_diagnostic(
                    diagnostics,
                    "SEM-DEP-001",
                    f"/packages/{consumer_index}/transitive_dependencies/{dependency_index}",
                    f"dependency '{dependency_id}' does not resolve to exactly one package",
                )
                continue
            if dependency_id == consumer_id:
                add_diagnostic(
                    diagnostics,
                    "SEM-DEP-001",
                    f"/packages/{consumer_index}/transitive_dependencies/{dependency_index}",
                    "a package may not depend on itself",
                )
                continue
            if consumer_id in dependency_graph and dependency_id in dependency_graph:
                dependency_graph[consumer_id].append(dependency_id)

    diagnostics.extend(find_dependency_cycles(dependency_graph, "SEM-DEP-001", "/packages"))
    diagnostics.sort(key=lambda item: (item["rule_id"], item["path"], item["message"]))
    return diagnostics


def validate_prefab_branch(instance: dict) -> list[dict]:
    """Version-two source membership: exactly one root, unique IDs, all chains end at that root."""
    if instance.get("schema_version") != 2:
        return []
    diagnostics: list[dict] = []
    root = instance["root"]
    children = instance["children"]
    if instance["root_index"] > len(children):
        add_diagnostic(diagnostics, "SEM-PREFAB-001", "/root_index", "Root index exceeds the stored branch layer range.")
    entities = [root, *children]
    by_id = {}
    for index, entity in enumerate(entities):
        entity_id = entity["id"].lower()
        path = "/root" if index == 0 else f"/children/{index - 1}"
        if entity_id in by_id:
            add_diagnostic(diagnostics, "SEM-PREFAB-002", path + "/id", "Duplicate prefab entity UUID.")
        else:
            by_id[entity_id] = entity
    if diagnostics:
        return diagnostics
    root_id = root["id"].lower()
    for index, child in enumerate(children):
        path = f"/children/{index}/parent_id"
        seen = {child["id"].lower()}
        cursor = child["parent_id"].lower()
        depth = 1
        while cursor != root_id:
            if cursor in seen:
                add_diagnostic(diagnostics, "SEM-PREFAB-003", path, "Prefab branch has a parent cycle.")
                break
            if cursor not in by_id:
                add_diagnostic(diagnostics, "SEM-PREFAB-004", path, "Prefab parent is outside the branch.")
                break
            seen.add(cursor)
            cursor = by_id[cursor]["parent_id"].lower()
            depth += 1
        else:
            if depth > 128:
                add_diagnostic(diagnostics, "SEM-PREFAB-005", path, "Prefab branch exceeds depth 128.")
    return diagnostics


def validate_semantics(instance: dict, schema_path: str, root: Path) -> list[dict]:
    """Dispatch an already schema-valid document to its format-specific semantic validator."""
    if schema_path.endswith("ipc-envelope.schema.json"):
        return validate_ipc_sequence(instance.get("sequence"))
    if schema_path.endswith("forgeGraph.schema.json"):
        return validate_graph(instance)
    if schema_path.endswith("forgeproj.schema.json"):
        diagnostics: list[dict] = []
        seen: set[str] = set()
        for index, material in enumerate(instance.get("materials", [])):
            material_id = material["id"].lower()
            if material_id in seen:
                add_diagnostic(diagnostics, "SEM-PROJECT-MATERIAL-001", f"/materials/{index}/id",
                               "Duplicate project material UUID.")
            seen.add(material_id)
            sound = material.get("sound")
            if sound is not None:
                stem = sound["asset_path"][len("Assets/Audio/"):-4]
                first = stem.split(".")[0].rstrip().upper()
                reserved = first in {"CON", "PRN", "AUX", "NUL"} or (
                    len(first) == 4 and first[:3] in {"COM", "LPT"} and unicodedata.category(first[3]) == "Nd")
                if (stem.strip() != stem or not stem or stem.endswith(".") or reserved or
                    any(not (unicodedata.category(c).startswith("L") or unicodedata.category(c) == "Nd" or c in "-_ .")
                        for c in stem)):
                    add_diagnostic(diagnostics, "SEM-PROJECT-MATERIAL-002", f"/materials/{index}/sound/asset_path",
                                   "Invalid canonical project WAV path.")
        item_ids: set[str] = set()
        item_keys: set[str] = set()
        for index, item in enumerate(instance.get("items") or []):
            path = f"/items/{index}"
            identity, key, name, icon = item["id"].lower(), item["quantity_key"], item["name"], item["icon"]
            if identity in item_ids or key in item_keys:
                add_diagnostic(diagnostics, "SEM-PROJECT-ITEM-001", path, "Duplicate item UUID or exact quantity key.")
            item_ids.add(identity)
            item_keys.add(key)
            if (key.lower().startswith("forgepickup.") or
                any(not (unicodedata.category(c).startswith("L") or unicodedata.category(c) == "Nd" or c in "_-.") for c in key) or
                any(ord(c) > 0xFFFF for c in key)):
                add_diagnostic(diagnostics, "SEM-PROJECT-ITEM-002", path + "/quantity_key", "Invalid public quantity key.")
            if name.strip() != name or len(name.encode("utf-16-le", errors="surrogatepass")) // 2 > 40 or any(unicodedata.category(c) == "Cc" for c in name):
                add_diagnostic(diagnostics, "SEM-PROJECT-ITEM-003", path + "/name", "Invalid item name.")
            if (not icon.lower().endswith((".png", ".jpg", ".jpeg")) or
                len(icon.encode("utf-16-le", errors="surrogatepass")) // 2 > 240 or
                any(unicodedata.category(c) == "Cc" or c in ':\\*?"<>|' for c in icon) or
                any(part in {"", ".", ".."} or part.endswith((".", " ")) for part in icon.split("/"))):
                add_diagnostic(diagnostics, "SEM-PROJECT-ITEM-004", path + "/icon", "Invalid canonical item icon path.")
            if item["capacity"] is not None and item["capacity"] < item["pickup_amount"]:
                add_diagnostic(diagnostics, "SEM-PROJECT-ITEM-005", path + "/capacity", "Capacity must cover one pickup.")
        return diagnostics
    if schema_path.endswith("forgePrefab.schema.json"):
        return validate_prefab_branch(instance)
    if schema_path.endswith("module-registry.schema.json"):
        return validate_module_registry(instance, root)
    if schema_path == "third_party/manifest.schema.json":
        return validate_dependency_manifest(instance, root)
    return []


def deny_remote_reference(uri: str) -> Resource:
    """Reject every reference that is not present in the checked-in local schema registry."""
    raise NoSuchResource(ref=uri)


def build_schema_registry(schema_documents: dict[str, dict]) -> Registry:
    """Build an offline-only referencing registry from the repository's declared schema IDs."""
    registry = Registry(retrieve=deny_remote_reference)
    seen_ids: set[str] = set()
    for path, schema in sorted(schema_documents.items()):
        schema_id = schema.get("$id")
        if not isinstance(schema_id, str) or not schema_id:
            raise ValidationFailure(f"{path}: schema has no absolute $id")
        if schema_id in seen_ids:
            raise ValidationFailure(f"{path}: duplicate schema $id '{schema_id}'")
        seen_ids.add(schema_id)
        registry = registry.with_resource(schema_id, Resource.from_contents(schema))
    return registry


def validate_all_schema_references(schema_documents: dict[str, dict], registry: Registry) -> int:
    """Resolve every declared $ref against the offline registry and return the checked count."""
    checked = 0

    def walk(node: object, base_uri: str, source: str) -> None:
        """Visit a schema subtree while preserving nested $id base-URI scope."""
        nonlocal checked
        if isinstance(node, dict):
            current_base = base_uri
            nested_id = node.get("$id")
            if isinstance(nested_id, str):
                current_base = urljoin(base_uri, nested_id)
            reference = node.get("$ref")
            if isinstance(reference, str):
                try:
                    registry.resolver(base_uri=current_base).lookup(reference)
                except Exception as error:
                    raise ValidationFailure(
                        f"{source}: unresolved or prohibited $ref '{reference}': {error}"
                    ) from error
                checked += 1
            for value in node.values():
                walk(value, current_base, source)
        elif isinstance(node, list):
            for value in node:
                walk(value, base_uri, source)

    for path, schema in sorted(schema_documents.items()):
        walk(schema, schema.get("$id", ""), path)
    return checked


def validate_instance(
    instance: object,
    schema: dict,
    registry: Registry,
    base_uri: str | None = None,
) -> list:
    """Return Draft 2020-12 errors with offline references and an optional containing-resource scope."""
    validator_options = {
        "registry": registry,
        "format_checker": FormatChecker(),
    }
    if base_uri is not None:
        validator_options["_resolver"] = registry.resolver(base_uri=base_uri)
    validator = Draft202012Validator(schema, **validator_options)
    return sorted(
        validator.iter_errors(instance),
        key=lambda error: (tuple(str(part) for part in error.absolute_path), error.message),
    )



def validate_build_manifest(
    manifest: dict,
    root: Path,
    schema: dict,
    registry: Registry,
    expected_source_commit: str | None = None,
) -> int:
    """Validate the build manifest and verify every declared artifact's path, size and SHA-256."""
    schema_errors = validate_instance(manifest, schema, registry)
    if schema_errors:
        raise ValidationFailure(
            f"Build manifest fails schema validation: {schema_errors[0].message}"
        )

    source_commit = manifest.get("source_commit")
    if expected_source_commit is not None and source_commit != expected_source_commit:
        raise ValidationFailure(
            "Build manifest source_commit does not match the expected source revision."
        )

    expected_paths = {
        "out/artifacts/forge_native_build_smoke.exe",
        "out/artifacts/Forge.BuildProbe.dll",
        "out/artifacts/forge_abi.dll",
    }
    artifact_records = manifest.get("artifacts", [])
    declared_paths = {record.get("path") for record in artifact_records}
    if declared_paths != expected_paths or len(artifact_records) != len(expected_paths):
        raise ValidationFailure("Build manifest must contain exactly the three expected build artifacts.")

    repository_root = root.resolve()
    for artifact in artifact_records:
        relative_path = artifact["path"]
        valid_path, path_error = safe_repository_path(relative_path, repository_root)
        if not valid_path:
            raise ValidationFailure(
                f"Build artifact path '{relative_path}' is unsafe: {path_error}"
            )

        current = repository_root
        for segment in relative_path.split("/"):
            current = current / segment
            is_junction = getattr(current, "is_junction", lambda: False)
            if current.is_symlink() or is_junction():
                raise ValidationFailure(
                    f"Build artifact path contains a symlink or junction: {relative_path}"
                )

        artifact_path = repository_root.joinpath(*relative_path.split("/"))
        stat = artifact_path.stat()
        if stat.st_size != artifact["size_bytes"]:
            raise ValidationFailure(
                f"Build artifact size mismatch for '{relative_path}': "
                f"manifest={artifact['size_bytes']}, actual={stat.st_size}"
            )

        digest = hashlib.sha256()
        with artifact_path.open("rb") as artifact_stream:
            for chunk in iter(lambda: artifact_stream.read(1024 * 1024), b""):
                digest.update(chunk)
        actual_hash = digest.hexdigest()
        if actual_hash != artifact["sha256"]:
            raise ValidationFailure(
                f"Build artifact SHA-256 mismatch for '{relative_path}'."
            )

    return len(artifact_records)

def validate_repository(
    root: Path,
    verify_build_manifest: bool = False,
    expected_source_commit: str | None = None,
) -> dict:
    """Validate all schemas, fixture expectations, semantic rules and the authoritative module registry."""
    schema_paths = sorted(root.rglob("*.schema.json"))
    if not schema_paths:
        raise ValidationFailure("No JSON Schema files were found.")

    schema_documents: dict[str, dict] = {}
    for path in schema_paths:
        relative = path.relative_to(root).as_posix()
        schema = load_json_file(path, root)
        if not isinstance(schema, dict):
            raise ValidationFailure(f"{relative}: schema root must be an object")
        Draft202012Validator.check_schema(schema)
        schema_documents[relative] = schema

    registry = build_schema_registry(schema_documents)
    reference_count = validate_all_schema_references(schema_documents, registry)

    fixture_path = root / "tests/Contract/SchemaFixtures/fixtures.json"
    fixture_set = load_json_file(fixture_path, root)
    if not isinstance(fixture_set, dict) or fixture_set.get("format") != "forge.schema-fixture-set":
        raise ValidationFailure("Fixture manifest has an unsupported format.")
    fixtures = fixture_set.get("fixtures")
    if not isinstance(fixtures, list):
        raise ValidationFailure("Fixture manifest must contain a fixtures array.")

    fixture_ids: set[str] = set()
    schema_pass = 0
    schema_fail = 0
    semantic_fail = 0

    for fixture_index, fixture in enumerate(fixtures):
        if not isinstance(fixture, dict):
            raise ValidationFailure(f"Fixture {fixture_index} is not an object.")
        fixture_id = fixture.get("id")
        if not isinstance(fixture_id, str) or not fixture_id or fixture_id in fixture_ids:
            raise ValidationFailure(f"Fixture {fixture_index} has a missing or duplicate id.")
        fixture_ids.add(fixture_id)

        schema_path = fixture.get("schema")
        if schema_path not in schema_documents:
            raise ValidationFailure(f"{fixture_id}: schema path is not in the checked-in schema registry.")
        schema = schema_documents[schema_path]
        target_schema = schema
        schema_ref = fixture.get("schema_ref")
        if schema_ref is not None:
            try:
                registry.resolver(base_uri=schema["$id"]).lookup(schema_ref)
            except Exception as error:
                raise ValidationFailure(f"{fixture_id}: unresolved schema_ref '{schema_ref}': {error}") from error
            # Keep the original schema resource as the resolver base. Validating a
            # fragment as a standalone schema would incorrectly rebase local #/$defs refs.
            target_schema = registry.resolver(base_uri=schema["$id"]).lookup(schema_ref).contents

        instance = fixture.get("instance")
        schema_errors = validate_instance(
            instance,
            target_schema,
            registry,
            base_uri=schema["$id"] if schema_ref is not None else None,
        )
        layer = fixture.get("layer")
        expected = fixture.get("expected")

        if layer == "schema":
            actual = "pass" if not schema_errors else "fail"
            if expected != actual:
                detail = schema_errors[0].message if schema_errors else "unexpected schema success"
                raise ValidationFailure(
                    f"{fixture_id}: expected schema {expected}, got {actual}: {detail}"
                )
            if actual == "pass":
                schema_pass += 1
            else:
                schema_fail += 1
        elif layer == "semantic":
            if schema_errors:
                raise ValidationFailure(
                    f"{fixture_id}: semantic fixture must pass schema validation: {schema_errors[0].message}"
                )
            semantic_errors = validate_semantics(instance, schema_path, root)
            if expected == "fail":
                if not semantic_errors:
                    raise ValidationFailure(f"{fixture_id}: expected a semantic rejection but no rule fired.")
                expected_rule = fixture.get("semantic_rule_id")
                if expected_rule and not any(item["rule_id"] == expected_rule for item in semantic_errors):
                    raise ValidationFailure(
                        f"{fixture_id}: expected rule {expected_rule}, got "
                        f"{', '.join(item['rule_id'] for item in semantic_errors)}"
                    )
                semantic_fail += 1
            elif expected == "pass":
                if semantic_errors:
                    raise ValidationFailure(
                        f"{fixture_id}: expected semantic pass, got {semantic_errors[0]['rule_id']}"
                    )
            else:
                raise ValidationFailure(f"{fixture_id}: unsupported semantic expectation '{expected}'.")
        else:
            raise ValidationFailure(f"{fixture_id}: unsupported validation layer '{layer}'.")

    module_path = root / "docs/Architecture/module-registry.json"
    module_document = load_json_file(module_path, root)
    module_schema_path = "docs/Architecture/schemas/module-registry.schema.json"
    module_schema = schema_documents[module_schema_path]
    module_schema_errors = validate_instance(module_document, module_schema, registry)
    if module_schema_errors:
        raise ValidationFailure(
            f"Authoritative module registry fails schema validation: {module_schema_errors[0].message}"
        )
    module_semantic_errors = validate_module_registry(module_document, root)
    if module_semantic_errors:
        first = module_semantic_errors[0]
        raise ValidationFailure(
            f"Authoritative module registry fails {first['rule_id']} at {first['path']}: {first['message']}"
        )

    dependency_manifest_path = root / "third_party/manifest.json"
    dependency_manifest = load_json_file(dependency_manifest_path, root)
    dependency_schema_path = "third_party/manifest.schema.json"
    dependency_schema = schema_documents[dependency_schema_path]
    dependency_schema_errors = validate_instance(dependency_manifest, dependency_schema, registry)
    if dependency_schema_errors:
        raise ValidationFailure(
            f"Third-party manifest fails schema validation: {dependency_schema_errors[0].message}"
        )
    dependency_semantic_errors = validate_dependency_manifest(dependency_manifest, root)
    if dependency_semantic_errors:
        first = dependency_semantic_errors[0]
        raise ValidationFailure(
            f"Third-party manifest fails {first['rule_id']} at {first['path']}: {first['message']}"
        )

    build_artifact_count = 0
    if verify_build_manifest:
        build_manifest_path = root / "out/artifacts/build-manifest.json"
        build_manifest = load_json_file(build_manifest_path, root)
        build_manifest_schema = schema_documents["docs/Build/schemas/build-manifest.schema.json"]
        build_artifact_count = validate_build_manifest(
            build_manifest,
            root,
            build_manifest_schema,
            registry,
            expected_source_commit,
        )

    return {
        "schema_count": len(schema_documents),
        "reference_count": reference_count,
        "fixture_count": len(fixtures),
        "schema_pass": schema_pass,
        "schema_fail": schema_fail,
        "semantic_fail": semantic_fail,
        "module_count": len(module_document.get("modules", [])),
        "dependency_count": len(dependency_manifest.get("packages", [])),
        "build_artifact_count": build_artifact_count,
    }


def main() -> int:
    """Run repository validation and return a stable process exit code."""
    parser = argparse.ArgumentParser(description="Validate Project Forge JSON schemas and semantic fixtures.")
    parser.add_argument(
        "--root",
        type=Path,
        default=Path(__file__).resolve().parents[2],
        help="Project Forge repository root (defaults to the parent repository).",
    )
    parser.add_argument(
        "--verify-build-manifest",
        action="store_true",
        help="Also validate the generated build manifest and hash-check its artifacts.",
    )
    parser.add_argument(
        "--expected-source-commit",
        help="Expected Git source commit; requires --verify-build-manifest.",
    )
    arguments = parser.parse_args()
    if arguments.expected_source_commit and not arguments.verify_build_manifest:
        parser.error("--expected-source-commit requires --verify-build-manifest")
    try:
        result = validate_repository(
            arguments.root.resolve(),
            arguments.verify_build_manifest,
            arguments.expected_source_commit,
        )
    except Exception as error:
        print(f"VALIDATION FAILED: {error}", file=sys.stderr)
        return 1

    print(
        "VALIDATION PASSED: "
        f"{result['schema_count']} schemas; "
        f"{result['reference_count']} offline $refs; "
        f"{result['fixture_count']} fixtures "
        f"({result['schema_pass']} schema-pass, "
        f"{result['schema_fail']} schema-fail, "
        f"{result['semantic_fail']} semantic-negative); "
        f"{result['module_count']} authoritative modules; "
        f"{result['dependency_count']} third-party packages in manifest."
    )
    if result["build_artifact_count"]:
        print(
            "BUILD MANIFEST PASSED: "
            f"{result['build_artifact_count']} artifacts match their declared size and SHA-256."
        )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
