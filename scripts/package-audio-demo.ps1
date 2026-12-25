# Experimental Windows editor with Box2D and explicitly provided native audio backend.
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
cmake -S . -B out/build/windows-msvc -A x64 -DFORGE_ENABLE_BOX2D=ON -DBUILD_TESTING=OFF
cmake --build out/build/windows-msvc --config Release --target forge_abi_shared --parallel 4
./scripts/package-editor.ps1
./scripts/package-physics-demo.ps1
$source = 'out/editor/windows-x64'
$destination = 'out/editor/audio-windows-x64'
if (Test-Path -LiteralPath $destination) { throw 'Audio package destination already exists' }
Copy-Item -LiteralPath $source -Destination $destination -Recurse
Copy-Item -LiteralPath 'third_party/licenses/box2d.txt' -Destination $destination
Copy-Item -LiteralPath 'out/physics-examples/Box2D' -Destination (Join-Path $destination 'Examples') -Recurse
Copy-Item -LiteralPath 'out/physics-examples/Collect' -Destination (Join-Path $destination 'Examples') -Recurse
Copy-Item -LiteralPath 'out/audio/Release/forge_audio.dll' -Destination (Join-Path $destination 'Editor/forge_audio.dll')
Copy-Item -LiteralPath 'third_party/licenses/miniaudio.txt' -Destination (Join-Path $destination 'Editor/miniaudio-license.txt')
# Include the optional backend and its license in the standalone Game.exe runtime.
Add-Content -LiteralPath (Join-Path $destination 'Engine/runtime-files.txt') -Value @('forge_audio.dll', 'miniaudio-license.txt') -Encoding utf8NoBOM
if (!(Test-Path -LiteralPath (Join-Path $destination 'Editor/forge_audio.dll') -PathType Leaf)) { throw 'Audio backend missing' }
