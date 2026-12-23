# CI Validation Toolchain — Provenance and Lock Record

**Purpose:** pin the Python packages used only by the repository's Draft 2020-12 schema and semantic validator. These packages are development/CI tools, not runtime engine dependencies.

## Acquisition policy

- Canonical package source: PyPI project pages and wheel files.
- CI target: CPython 3.13 x64 on Windows.
- Installation requires exact versions, SHA-256 hashes and binary wheels only.
- CI uses pip with require-hashes and only-binary flags; an sdist or an unlisted hash is rejected.
- PyPI Trusted Publishing provenance was present for the selected release files at review time. This is provenance evidence, not a claim that PyPI audits package behavior.
- Licenses reported by PyPI for the selected distributions are MIT.

## Locked packages

| Package | Version | Role | Selected wheel SHA-256 |
|---|---:|---|---|
| attrs | 26.1.0 | jsonschema dependency | c647aa4a12dfbad9333ca4e71fe62ddc36f4e63b2d260a37a8b83d2f043ac309 |
| jsonschema | 4.26.0 | Draft 2020-12 validator | d489f15263b8d200f8387e64b4c3a75f06629559fb73deb8fdfb525f2dab50ce |
| jsonschema-specifications | 2025.9.1 | Official schema vocabulary resources | 98802fee3a11ee76ecaca44429fda8a41bff98b00a0f2838151b113f210cc6fe |
| referencing | 0.37.0 | Offline reference resolution | 381329a9f99628c9069361716891d34ad94af76e461dcb0335825aecc7692231 |
| rpds-py | 2026.9.1 | Immutable data structures used by referencing | 3e93b2cd69a9830be33e03945cd7cda940a0a8bfcfbff41d6144f0cb0d3d8bd9 |

Exact versions and hashes are enforced by the requirements-ci.txt file.

## Upstream review references

- jsonschema 4.26.0 on PyPI — MIT; wheel has PyPI Trusted Publishing provenance: https://pypi.org/project/jsonschema/4.26.0/
- attrs 26.1.0 on PyPI — MIT; wheel has PyPI Trusted Publishing provenance: https://pypi.org/project/attrs/26.1.0/
- jsonschema-specifications 2025.9.1 on PyPI — MIT; wheel has PyPI Trusted Publishing provenance: https://pypi.org/project/jsonschema-specifications/2025.9.1/
- referencing 0.37.0 on PyPI — MIT; wheel has PyPI Trusted Publishing provenance: https://pypi.org/project/referencing/0.37.0/
- rpds-py 2026.9.1 on PyPI — MIT; selected CPython 3.13 Windows x64 wheel has PyPI Trusted Publishing provenance: https://pypi.org/project/rpds-py/2026.9.1/

## Security boundary

- No package code is bundled into Forge runtime or end-user project output.
- CI installs wheels only; it does not build arbitrary package source distributions.
- The validator uses a closed local schema registry and refuses unresolved remote references.
- Hash pinning verifies downloaded artifact bytes against the reviewed PyPI release-file hash. It does not replace dependency updates, vulnerability review or license review.
- Updating this lock requires reviewing upstream release provenance, wheel hash, license, transitive dependency changes and CI results.
