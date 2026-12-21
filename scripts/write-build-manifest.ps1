[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"
$repositoryRoot = Split-Path -Parent $PSScriptRoot

Push-Location $repositoryRoot
try {
    $sourceCommit = & git rev-parse HEAD
    if ($LASTEXITCODE -ne 0) {
        throw "Unable to identify the source commit."
    }

    $cmakeOutput = & cmake --version
    if ($LASTEXITCODE -ne 0) {
        throw "Unable to read the CMake version."
    }

    $dotnetVersion = & dotnet --version
    if ($LASTEXITCODE -ne 0) {
        throw "Unable to read the selected .NET SDK version."
    }

    $artifactSources = @(
        @{
            Source = (Join-Path $repositoryRoot "out/build/windows-msvc/bin/$Configuration/Forge.Native.dll")
            Name = "Forge.Native.dll"
        },
        @{
            Source = (Join-Path $repositoryRoot "out/build/windows-msvc/bin/$Configuration/forge_native_core_tests.exe")
            Name = "forge_native_core_tests.exe"
        },
        @{
            Source = (Join-Path $repositoryRoot "out/build/windows-msvc/bin/$Configuration/forge_native_abi_tests.exe")
            Name = "forge_native_abi_tests.exe"
        },
        @{
            Source = (Join-Path $repositoryRoot "out/build/windows-msvc/tests/BuildSmoke/native/$Configuration/forge_native_build_smoke.exe")
            Name = "forge_native_build_smoke.exe"
        },
        @{
            Source = (Join-Path $repositoryRoot "tools/BuildProbe/bin/$Configuration/net10.0/Forge.BuildProbe.dll")
            Name = "Forge.BuildProbe.dll"
        },
        @{
            Source = (Join-Path $repositoryRoot "tools/NativeAbiProbe/bin/$Configuration/net10.0/Forge.NativeAbiProbe.dll")
            Name = "Forge.NativeAbiProbe.dll"
        }
    )

    $outputDirectory = Join-Path $repositoryRoot "out/artifacts"
    New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null
    $artifactRecords = @()

    foreach ($artifact in $artifactSources) {
        if (-not (Test-Path -LiteralPath $artifact.Source -PathType Leaf)) {
            throw "Expected build artifact is missing: $($artifact.Source)"
        }

        $destination = Join-Path $outputDirectory $artifact.Name
        Copy-Item -LiteralPath $artifact.Source -Destination $destination -Force
        $file = Get-Item -LiteralPath $destination
        $hash = Get-FileHash -LiteralPath $destination -Algorithm SHA256

        $artifactRecords += [ordered]@{
            path = "out/artifacts/$($artifact.Name)"
            size_bytes = $file.Length
            sha256 = $hash.Hash.ToLowerInvariant()
        }
    }

    $cmakeVersion = "unknown"
    if ($cmakeOutput[0] -match 'cmake version ([0-9.]+)') {
        $cmakeVersion = $Matches[1]
    }

    $manifest = [ordered]@{
        schema_version = 1
        generated_at_utc = (Get-Date).ToUniversalTime().ToString("o")
        source_commit = $sourceCommit.Trim()
        target = "windows-x64"
        configuration = $Configuration
        toolchain = [ordered]@{
            cmake = $cmakeVersion
            dotnet_sdk = $dotnetVersion.Trim()
        }
        artifacts = $artifactRecords
    }

    $json = $manifest | ConvertTo-Json -Depth 6
    $manifestPath = Join-Path $outputDirectory "build-manifest.json"
    $utf8WithoutBom = [System.Text.UTF8Encoding]::new($false)
    [System.IO.File]::WriteAllText($manifestPath, $json, $utf8WithoutBom)

    Write-Host "Build manifest written: $manifestPath" -ForegroundColor Green
}
finally {
    Pop-Location
}
