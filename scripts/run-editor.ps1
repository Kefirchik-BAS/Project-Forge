$ErrorActionPreference = "Stop"

# Resolve the repository root so the script can be launched from any working directory.
$repositoryRoot = Split-Path -Parent $PSScriptRoot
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
