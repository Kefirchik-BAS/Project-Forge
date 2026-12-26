# Собирает отдельный полный экспериментальный Windows-пакет из уже проверенных ABI и аудиобэкенда.
# Обычный релиз и механизм автообновления не изменяются.
param(
    [Parameter(Mandatory)][string]$Abi,
    [Parameter(Mandatory)][string]$Audio
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$abiPath = (Resolve-Path -LiteralPath $Abi).Path
$audioPath = (Resolve-Path -LiteralPath $Audio).Path
$root = 'out/editor/windows-x64'
$destination = 'out/editor/full-preview-windows-x64'
foreach ($path in @($root, $destination)) {
    if (Test-Path -LiteralPath $path) { throw "Для полной экспериментальной сборки требуется чистая папка: $path" }
}
$abiHash = (Get-FileHash -LiteralPath $abiPath -Algorithm SHA256).Hash
$audioHash = (Get-FileHash -LiteralPath $audioPath -Algorithm SHA256).Hash
New-Item -ItemType Directory -Force 'out/build/windows-msvc/bin' | Out-Null
Copy-Item -LiteralPath $abiPath -Destination 'out/build/windows-msvc/bin/forge_abi.dll' -Force
./scripts/package-editor.ps1 -GpuDiagnostics -IncludeExamples
./scripts/package-physics-demo.ps1
Copy-Item -LiteralPath $root -Destination $destination -Recurse
Copy-Item -LiteralPath 'third_party/licenses/box2d.txt', 'third_party/licenses/jolt.txt' -Destination $destination
Copy-Item -LiteralPath 'out/physics-examples/Box2D', 'out/physics-examples/Collect' -Destination (Join-Path $destination 'Examples') -Recurse
Copy-Item -LiteralPath $audioPath -Destination (Join-Path $destination 'Editor/forge_audio.dll')
Copy-Item -LiteralPath 'third_party/licenses/miniaudio.txt' -Destination (Join-Path $destination 'Editor/miniaudio-license.txt')
$runtime = Join-Path $destination 'Engine/runtime-files.txt'
Add-Content -LiteralPath $runtime -Value @('forge_audio.dll', 'miniaudio-license.txt') -Encoding utf8NoBOM
$entries = @(Get-Content -LiteralPath $runtime)
$uniqueEntries = @($entries | Sort-Object -Unique)
if ($entries.Count -ne $uniqueEntries.Count) { throw 'Дублирующиеся файлы экспортируемого runtime' }
foreach ($entry in $entries) {
    $file = Join-Path (Join-Path $destination 'Editor') $entry
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Отсутствует файл экспортируемого runtime: $entry" }
}
foreach ($file in @('forge_audio.dll','miniaudio-license.txt','ThirdPartyNotices/index.json')) {
    if ($entries -notcontains $file -and $entries -notcontains $file.Replace('/','\')) { throw "Не включён в экспорт: $file" }
}
foreach ($file in @('Project Forge.exe','Engine/forge_abi.dll','box2d.txt','jolt.txt','Editor/forge_audio.dll','Editor/miniaudio-license.txt',
    'Examples/2D-Demo/Project.forgeproj','Examples/Adventure/Project.forgeproj','Examples/Box2D/Project.forgeproj','Examples/Collect/Project.forgeproj')) {
    $item = Get-Item -LiteralPath (Join-Path $destination $file)
    if ($item.PSIsContainer -or $item.Length -eq 0) { throw "Нет файла полного пакета: $file" }
}
if ((Get-FileHash -LiteralPath (Join-Path $destination 'Engine/forge_abi.dll') -Algorithm SHA256).Hash -ne $abiHash -or
    (Get-FileHash -LiteralPath (Join-Path $destination 'Editor/forge_audio.dll') -Algorithm SHA256).Hash -ne $audioHash) {
    throw 'В пакет попали не проверенные нативные библиотеки'
}
$notices = Join-Path $destination 'Editor/ThirdPartyNotices'
$index = Get-Content -LiteralPath (Join-Path $notices 'index.json') -Raw | ConvertFrom-Json
if ($index.RendererNotices.Count -ne 14) { throw 'Неполный комплект уведомлений рендерера' }
foreach ($notice in $index.RendererNotices) {
    $file = Join-Path $notices $notice.File
    if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant() -ne $notice.Sha256) {
        throw "Нарушена целостность уведомления рендерера: $($notice.File)"
    }
}

# Не устанавливаем forge-build.txt: нельзя автоматически заменить экспериментальный GPU-пакет обычным релизом.
if (Test-Path -LiteralPath (Join-Path $destination 'forge-build.txt')) { throw 'Экспериментальная сборка не должна включать маркер автообновления' }
$revision = (git rev-parse HEAD).Trim()
@("Preview: bgfx/Box2D/Jolt/miniaudio", "Commit: $revision", "ABI SHA256: $abiHash", "Audio SHA256: $audioHash") |
    Set-Content -LiteralPath (Join-Path $destination 'preview-build.txt') -Encoding utf8NoBOM

# Проверяем запуск именно конечного комплекта (уже с аудио, физикой и уведомлениями).
$test = Join-Path $env:RUNNER_TEMP ('Полный Project Forge ' + [guid]::NewGuid().ToString('N'))
Copy-Item -LiteralPath $destination -Destination $test -Recurse
$launcher = Start-Process (Join-Path $test 'Project Forge.exe') -PassThru
$child = $null
try {
    foreach ($attempt in 1..90) {
        Start-Sleep -Milliseconds 500
        if (!$child) {
            $info = Get-CimInstance Win32_Process -Filter "ParentProcessId = $($launcher.Id) AND Name = 'ProjectForge.Editor.exe'"
            if ($info) { $child = Get-Process -Id $info.ProcessId }
        }
        if ($child) {
            $child.Refresh()
            if ($child.HasExited) { throw "Редактор завершился с кодом $($child.ExitCode)" }
            if ($child.MainWindowHandle -ne 0 -and $child.MainWindowTitle -like '*Project Forge*' -and $child.Responding) {
                Start-Sleep -Seconds 3
                $child.Refresh()
                if (!$child.HasExited -and $child.Responding -and $child.MainWindowHandle -ne 0) {
                    Write-Host "Полный экспериментальный пакет запущен: $($child.MainWindowTitle)"
                    return
                }
            }
        }
    }
    throw 'Главное окно полного пакета не появилось'
} finally {
    if ($child -and !$child.HasExited) { $child.Kill() }
    if (!$launcher.HasExited) { $launcher.Kill() }
}
