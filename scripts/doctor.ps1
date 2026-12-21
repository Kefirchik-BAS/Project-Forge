[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

<#
.SYNOPSIS
Locates a required executable and returns its command metadata.
.PARAMETER Name
Executable command name to locate.
#>
function Get-RequiredCommand {
    param([Parameter(Mandatory = $true)][string]$Name)

    $command = Get-Command $Name -ErrorAction SilentlyContinue
    if ($null -eq $command) {
        throw "Required tool '$Name' was not found on PATH."
    }

    return $command
}

<#
.SYNOPSIS
Verifies that CMake meets the repository's minimum supported version.
#>
function Test-CMakeVersion {
    $output = & cmake --version
    if ($LASTEXITCODE -ne 0 -or $output[0] -notmatch 'cmake version ([0-9.]+)') {
        throw "Unable to determine the installed CMake version."
    }

    $version = [version]$Matches[1]
    if ($version -lt [version]"3.28.0") {
        throw "CMake 3.28 or newer is required; found $version."
    }

    Write-Host "CMake $version : OK"
}

<#
.SYNOPSIS
Verifies that the repository-selected .NET SDK resolves to the .NET 10 line.
#>
function Test-DotNetSdk {
    $output = & dotnet --version
    if ($LASTEXITCODE -ne 0 -or $output -notmatch '^10\.') {
        throw "The repository requires a .NET 10 SDK. Resolved version: $output"
    }

    Write-Host ".NET SDK $output : OK"
}

<#
.SYNOPSIS
Checks the Visual Studio installation for the MSVC x64 C++ toolset required by the preset.
#>
function Test-MsvcToolchain {
    $installerRoot = ${env:ProgramFiles(x86)}
    $vswhere = Join-Path $installerRoot "Microsoft Visual Studio\Installer\vswhere.exe"
    if (-not (Test-Path $vswhere)) {
        throw "Visual Studio Installer / vswhere was not found. Install Visual Studio 2022 with the Desktop development with C++ workload."
    }

    $installation = & $vswhere -latest -products "*" -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace(($installation | Select-Object -First 1))) {
        throw "MSVC x64 tools are missing. Install the Visual Studio 2022 Desktop development with C++ workload."
    }

    Write-Host "MSVC x64 toolset : OK"
}

<#
.SYNOPSIS
Runs all local prerequisites checks for the Windows build workflow.
#>
function Invoke-Doctor {
    if ($env:OS -ne "Windows_NT") {
        throw "The M1 local build preset currently targets Windows x64."
    }

    Get-RequiredCommand -Name "git" | Out-Null
    Get-RequiredCommand -Name "cmake" | Out-Null
    Get-RequiredCommand -Name "dotnet" | Out-Null
    Test-CMakeVersion
    Test-DotNetSdk
    Test-MsvcToolchain

    Write-Host "Project Forge build prerequisites: PASS" -ForegroundColor Green
}

Invoke-Doctor
