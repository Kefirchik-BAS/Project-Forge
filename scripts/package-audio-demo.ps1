# Experimental Windows editor with Box2D, Jolt and explicitly provided native audio backend.
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
cmake -S . -B out/build/windows-msvc -A x64 -DFORGE_ENABLE_BOX2D=ON -DFORGE_ENABLE_JOLT=ON -DBUILD_TESTING=OFF
cmake --build out/build/windows-msvc --config Release --target forge_abi_shared --parallel 4
./scripts/package-editor.ps1
./scripts/package-physics-demo.ps1
$source = 'out/editor/windows-x64'
$destination = 'out/editor/audio-windows-x64'
if (Test-Path -LiteralPath $destination) { throw 'Audio package destination already exists' }
Copy-Item -LiteralPath $source -Destination $destination -Recurse
Copy-Item -LiteralPath 'third_party/licenses/box2d.txt' -Destination $destination
Copy-Item -LiteralPath 'third_party/licenses/jolt.txt' -Destination $destination
Copy-Item -LiteralPath 'out/physics-examples/Box2D' -Destination (Join-Path $destination 'Examples') -Recurse
Copy-Item -LiteralPath 'out/physics-examples/Collect' -Destination (Join-Path $destination 'Examples') -Recurse
Copy-Item -LiteralPath 'out/audio/Release/forge_audio.dll' -Destination (Join-Path $destination 'Editor/forge_audio.dll')
Copy-Item -LiteralPath 'third_party/licenses/miniaudio.txt' -Destination (Join-Path $destination 'Editor/miniaudio-license.txt')
# Include the optional backend and its license in the standalone Game.exe runtime.
Add-Content -LiteralPath (Join-Path $destination 'Engine/runtime-files.txt') -Value @('forge_audio.dll', 'miniaudio-license.txt') -Encoding utf8NoBOM
# Проверяем файлы запуска автономной версии до публикации.
foreach ($file in @('ProjectForge.Editor.runtimeconfig.json','ProjectForge.Editor.deps.json','coreclr.dll','hostfxr.dll','hostpolicy.dll','forge_audio.dll')) {
    $item = Get-Item -LiteralPath (Join-Path $destination "Editor/$file")
    if ($item.PSIsContainer -or $item.Length -eq 0) { throw "Повреждён файл редактора: $file" }
}

# Номер пакета сохраняется вне экспортируемой игры.
if ($env:GITHUB_RUN_NUMBER) {
    Set-Content -LiteralPath (Join-Path $destination 'forge-build.txt') -Value $env:GITHUB_RUN_NUMBER -Encoding ascii
    $testRoot = Join-Path $env:RUNNER_TEMP ('Обновление ' + [guid]::NewGuid().ToString('N'))
    $id = [guid]::NewGuid().ToString('N')
    $updates = New-Item -ItemType Directory -Force (Join-Path $testRoot 'Updates')
    Copy-Item -LiteralPath "$destination/Project Forge.exe" -Destination $testRoot
    Copy-Item -LiteralPath $destination -Destination (Join-Path $updates.FullName $id) -Recurse
    Set-Content -LiteralPath (Join-Path $updates.FullName 'active.txt') -Value $id -Encoding ascii
    $launcher = Start-Process (Join-Path $testRoot 'Project Forge.exe') -PassThru
    $child = $null
    try {
        foreach ($attempt in 1..60) {
            Start-Sleep -Milliseconds 500
            if (!$child) {
                $info = Get-CimInstance Win32_Process -Filter "ParentProcessId = $($launcher.Id) AND Name = 'ProjectForge.Editor.exe'"
                if ($info) { $child = Get-Process -Id $info.ProcessId }
            }
            if ($child) {
                $child.Refresh()
                if ($child.MainWindowHandle -ne 0 -and $child.Responding -and $child.Path.Contains($id)) { return }
            }
        }
        throw 'Не удалось запустить установленное обновление'
    } finally {
        if ($child -and !$child.HasExited) { $child.Kill() }
        if (!$launcher.HasExited) { $launcher.Kill() }
    }
}
