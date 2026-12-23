[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug",

    [switch]$Clean
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"
$repositoryRoot = (Resolve-Path -LiteralPath (Split-Path -Parent $PSScriptRoot)).Path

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
        $rootPrefix = $repositoryRoot.TrimEnd(
            [System.IO.Path]::DirectorySeparatorChar,
            [System.IO.Path]::AltDirectorySeparatorChar
        ) + [System.IO.Path]::DirectorySeparatorChar
        if (-not $fullPath.StartsWith($rootPrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
            throw "Refusing to clean a path outside the repository: $fullPath"
        }
        $relativePath = $fullPath.Substring($rootPrefix.Length)

        $currentPath = $repositoryRoot
        foreach ($segment in $relativePath.Split([System.IO.Path]::DirectorySeparatorChar)) {
            $currentPath = Join-Path $currentPath $segment
            if (Test-Path -LiteralPath $currentPath) {
                $item = Get-Item -LiteralPath $currentPath -Force
                if (($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
                    throw "Refusing to clean through a symbolic link or junction: $currentPath"
                }
            }
        }

        if (Test-Path -LiteralPath $fullPath) {
            $resolvedPath = (Resolve-Path -LiteralPath $fullPath).Path
            if (-not $resolvedPath.StartsWith($rootPrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
                throw "Refusing to clean a resolved path outside the repository: $resolvedPath"
            }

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

        $abiLibraryPathFile = Join-Path $repositoryRoot "out/build/windows-msvc/forge_abi_shared_path.txt"
        if (-not (Test-Path -LiteralPath $abiLibraryPathFile -PathType Leaf)) {
            throw "The native ABI shared-library path manifest was not generated."
        }
        $env:FORGE_ABI_LIBRARY_PATH = (Get-Content -LiteralPath $abiLibraryPathFile -Raw).Trim()
        if (-not (Test-Path -LiteralPath $env:FORGE_ABI_LIBRARY_PATH -PathType Leaf)) {
            throw "The native ABI shared library does not exist at the generated path."
        }

        Invoke-CheckedCommand -Executable "dotnet" -Arguments @("build", "tools/BuildProbe/Forge.BuildProbe.csproj", "--configuration", $Configuration)
        Invoke-CheckedCommand -Executable "dotnet" -Arguments @("run", "--project", "tools/BuildProbe/Forge.BuildProbe.csproj", "--configuration", $Configuration, "--no-build", "--", "--interop-self-test")
        & (Join-Path $PSScriptRoot "write-build-manifest.ps1") -Configuration $Configuration

        Write-Host "Project Forge M1 bootstrap build: PASS" -ForegroundColor Green
    }
    finally {
        Pop-Location
    }
}

Invoke-ForgeBuild
