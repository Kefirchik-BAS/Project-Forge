[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug",

    [Parameter(Mandatory = $true)]
    [ValidatePattern("^(?:[0-9a-f]{40}|[0-9a-f]{64})$")]
    [string]$ExpectedSourceCommit
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"
$repositoryRoot = (Resolve-Path -LiteralPath (Split-Path -Parent $PSScriptRoot)).Path

<#
.SYNOPSIS
Verifies that a generated build manifest matches the current source revision and expected toolchain.
#>
function Test-BuildManifest {
    $manifestPath = Join-Path $repositoryRoot "out/artifacts/build-manifest.json"
    if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) {
        throw "Build manifest is missing: $manifestPath"
    }

    $manifestJson = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8
    $manifest = $manifestJson | ConvertFrom-Json
    if ($manifest.schema_version -ne 1) {
        throw "Unsupported build manifest schema_version."
    }
    if ($manifest.source_commit -cne $ExpectedSourceCommit) {
        throw "Build manifest source_commit does not match the current source revision."
    }
    if ($manifest.target -cne "windows-x64" -or $manifest.configuration -cne $Configuration) {
        throw "Build manifest target/configuration does not match this build."
    }

    # ConvertFrom-Json may coerce ISO date strings into DateTime objects, so read the
    # original JSON token to preserve and verify its explicit UTC "Z" suffix.
    $timestampMatch = [regex]::Match(
        $manifestJson,
        '"generated_at_utc"\s*:\s*"([^"]+)"'
    )
    $timestamp = [DateTimeOffset]::MinValue
    if (-not $timestampMatch.Success -or
        -not $timestampMatch.Groups[1].Value.EndsWith("Z") -or
        -not [DateTimeOffset]::TryParse(
            $timestampMatch.Groups[1].Value,
            [Globalization.CultureInfo]::InvariantCulture,
            [Globalization.DateTimeStyles]::None,
            [ref]$timestamp
        ) -or $timestamp.Offset -ne [TimeSpan]::Zero) {
        throw "Build manifest generated_at_utc must be a valid UTC timestamp."
    }

    if ([string]::IsNullOrWhiteSpace([string]$manifest.toolchain.cmake) -or
        [string]::IsNullOrWhiteSpace([string]$manifest.toolchain.dotnet_sdk)) {
        throw "Build manifest toolchain versions are missing."
    }

    $expectedArtifacts = @{
        "out/artifacts/forge_native_build_smoke.exe" = $true
        "out/artifacts/Forge.BuildProbe.dll" = $true
        "out/artifacts/forge_abi.dll" = $true
    }
    if ($manifest.artifacts.Count -ne $expectedArtifacts.Count) {
        throw "Build manifest must contain exactly three build artifacts."
    }

    $rootPrefix = $repositoryRoot.TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar) +
        [IO.Path]::DirectorySeparatorChar
    foreach ($artifact in $manifest.artifacts) {
        $relativePath = [string]$artifact.path
        if (-not $expectedArtifacts.ContainsKey($relativePath)) {
            throw "Unexpected or duplicate build artifact path: $relativePath"
        }
        $expectedArtifacts.Remove($relativePath)

        $segments = $relativePath.Split("/")
        if ($segments.Count -lt 3 -or $segments -contains ".." -or $segments -contains "." -or
            [IO.Path]::IsPathRooted($relativePath)) {
            throw "Unsafe build artifact path: $relativePath"
        }

        $candidate = $repositoryRoot
        foreach ($segment in $segments) {
            $candidate = Join-Path $candidate $segment
            if (Test-Path -LiteralPath $candidate) {
                $item = Get-Item -LiteralPath $candidate -Force
                if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
                    throw "Build artifact path contains a reparse point: $relativePath"
                }
            }
        }

        $fullPath = [IO.Path]::GetFullPath($candidate)
        if (-not $fullPath.StartsWith($rootPrefix, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Build artifact resolves outside the repository: $relativePath"
        }
        if (-not (Test-Path -LiteralPath $fullPath -PathType Leaf)) {
            throw "Build artifact is missing: $relativePath"
        }

        $file = Get-Item -LiteralPath $fullPath -Force
        if ($file.Length -ne [long]$artifact.size_bytes) {
            throw "Build artifact size mismatch: $relativePath"
        }

        $actualHash = (Get-FileHash -LiteralPath $fullPath -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actualHash -cne [string]$artifact.sha256) {
            throw "Build artifact SHA-256 mismatch: $relativePath"
        }
    }

    if ($expectedArtifacts.Count -ne 0) {
        throw "Build manifest is missing one or more required artifact records."
    }

    Write-Host "Build manifest verification: PASS (3 artifacts, size and SHA-256 checked)." -ForegroundColor Green
}

Test-BuildManifest
