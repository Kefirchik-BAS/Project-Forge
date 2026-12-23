param(
    [switch]$EnableNativeRenderer
)

$ErrorActionPreference = "Stop"

# Resolve the repository root so the script can be launched from any working directory.
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$nativeManifest = Join-Path $repositoryRoot "out\build\windows-msvc\forge_abi_shared_path.txt"
$configureNative = $EnableNativeRenderer -or -not (Test-Path $nativeManifest)

if ($configureNative) {
    if ($EnableNativeRenderer) {
        Write-Warning "Enabling the optional bgfx renderer and shader compiler downloads and builds pinned third-party sources. The CMake wrapper is unsigned and the full supply-chain audit is not complete; use this for development builds only."
        & cmake --preset windows-msvc -DFORGE_ENABLE_BGFX_RENDERER=ON -DFORGE_ENABLE_BGFX_SHADER_COMPILER=ON
    }
    else {
        Write-Host "Building the native Forge ABI library (no test suite run)..."
        & cmake --preset windows-msvc -DFORGE_ENABLE_BGFX_RENDERER=OFF
    }
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    & cmake --build --preset windows-msvc --config Release --target forge_abi_shared
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
if (-not (Test-Path $nativeManifest)) {
    throw "Native Forge ABI library was not produced. Install CMake and the Visual Studio C++ build tools."
}

$editorProject = Join-Path $repositoryRoot "editor\ProjectForge.Editor\ProjectForge.Editor.csproj"

# Stop early with an actionable message when the .NET SDK is unavailable.
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Error "The .NET 10 SDK is required. Install it from https://dotnet.microsoft.com/download/dotnet/10.0 and run this script again."
    exit 1
}

# Launch the editor in Release configuration.
dotnet run --project $editorProject --configuration Release
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}
