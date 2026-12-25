# Experimental Windows editor with explicitly provided native audio backend.
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
cmake -S . -B out/build/windows-msvc -A x64 -DBUILD_TESTING=OFF
cmake --build out/build/windows-msvc --config Release --target forge_abi_shared --parallel 4
./scripts/package-editor.ps1
$source = 'out/editor/windows-x64'
$destination = 'out/editor/audio-windows-x64'
if (Test-Path -LiteralPath $destination) { throw 'Audio package destination already exists' }
Copy-Item -LiteralPath $source -Destination $destination -Recurse
Copy-Item -LiteralPath 'out/audio/Release/forge_audio.dll' -Destination (Join-Path $destination 'Editor/forge_audio.dll')
Copy-Item -LiteralPath 'third_party/licenses/miniaudio.txt' -Destination (Join-Path $destination 'Editor/miniaudio-license.txt')
# The authoring-only backend is intentionally not exported to games at this stage.
if (!(Test-Path -LiteralPath (Join-Path $destination 'Editor/forge_audio.dll') -PathType Leaf)) { throw 'Audio backend missing' }
