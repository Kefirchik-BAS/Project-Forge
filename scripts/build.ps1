[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug",

    [switch]$Clean
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"
$repositoryRoot = Split-Path -Parent $PSScriptRoot

<#
.SYNOPSIS
Executes an external build tool and converts a non-zero exit code into a terminating error.
.PARAMETER Executable
Executable name resolved through PATH.
.PARAMETER Arguments
Argument array passed directly without shell command-string construction.
#>
function Invoke-CheckedCommand {
    param(
        [Parameter(Mandatory = $true)][string]$Executable,
        [Parameter(Mandatory = $true)][string[]]$Arguments
    )

    Write-Host "> $Executable $($Arguments -join ' ')"
    & $Executable @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "'$Executable' failed with exit code $LASTEXITCODE."
    }
}

<#
.SYNOPSIS
Removes only the generated build and intermediate directories owned by this bootstrap.
#>
function Clear-GeneratedBuildOutput {
    $generatedPaths = @(
        (Join-Path $repositoryRoot "out/build/windows-msvc"),
        (Join-Path $repositoryRoot "out/artifacts"),
        (Join-Path $repositoryRoot "tools/BuildProbe/bin"),
        (Join-Path $repositoryRoot "tools/BuildProbe/obj")
    )

    foreach ($path in $generatedPaths) {
        $fullPath = [System.IO.Path]::GetFullPath($path)
        if (-not $fullPath.StartsWith($repositoryRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
            throw "Refusing to clean a path outside the repository: $fullPath"
        }

        if (Test-Path $fullPath) {
            Remove-Item -LiteralPath $fullPath -Recurse -Force
            Write-Host "Removed generated output: $fullPath"
        }
    }
}

<#
.SYNOPSIS
Runs the native configure/build/test flow and the managed build/smoke-test flow.
#>
function Invoke-ForgeBuild {
    Push-Location $repositoryRoot
    try {
        & (Join-Path $PSScriptRoot "doctor.ps1")

        if ($Clean) {
            Clear-GeneratedBuildOutput
        }

        Invoke-CheckedCommand -Executable "cmake" -Arguments @("--preset", "windows-msvc")
        Invoke-CheckedCommand -Executable "cmake" -Arguments @("--build", "--preset", "windows-msvc", "--config", $Configuration)
        Invoke-CheckedCommand -Executable "ctest" -Arguments @("--test-dir", "out/build/windows-msvc", "-C", $Configuration, "--output-on-failure")
        Invoke-CheckedCommand -Executable "dotnet" -Arguments @("build", "tools/BuildProbe/Forge.BuildProbe.csproj", "--configuration", $Configuration)
        Invoke-CheckedCommand -Executable "dotnet" -Arguments @("run", "--project", "tools/BuildProbe/Forge.BuildProbe.csproj", "--configuration", $Configuration, "--no-build", "--", "--self-test")
        Invoke-CheckedCommand -Executable "dotnet" -Arguments @("build", "tools/NativeAbiProbe/Forge.NativeAbiProbe.csproj", "--configuration", $Configuration)

        $nativeLibraryPath = Join-Path $repositoryRoot "out/build/windows-msvc/bin/$Configuration/Forge.Native.dll"
        if (-not (Test-Path -LiteralPath $nativeLibraryPath -PathType Leaf)) {
            throw "Built Forge.Native library was not found: $nativeLibraryPath"
        }

        $previousNativeLibrary = $env:FORGE_NATIVE_LIBRARY
        try {
            $env:FORGE_NATIVE_LIBRARY = $nativeLibraryPath
            Invoke-CheckedCommand -Executable "dotnet" -Arguments @("run", "--project", "tools/NativeAbiProbe/Forge.NativeAbiProbe.csproj", "--configuration", $Configuration, "--no-build")
        }
        finally {
            if ($null -eq $previousNativeLibrary) {
                Remove-Item Env:FORGE_NATIVE_LIBRARY -ErrorAction SilentlyContinue
            }
            else {
                $env:FORGE_NATIVE_LIBRARY = $previousNativeLibrary
            }
        }

        & (Join-Path $PSScriptRoot "write-build-manifest.ps1") -Configuration $Configuration

        Write-Host "Project Forge M1 bootstrap build: PASS" -ForegroundColor Green
    }
    finally {
        Pop-Location
    }
}

Invoke-ForgeBuild
