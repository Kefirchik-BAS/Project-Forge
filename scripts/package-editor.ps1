# Собирает автономный пакет Windows и проверяет запуск через корневой EXE.
param([switch]$GpuDiagnostics, [switch]$IncludeExamples)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$root = Join-Path $PWD 'out/editor/windows-x64'
$app = Join-Path $root 'Editor'
$launcher = Join-Path $root 'Project Forge.exe'
dotnet publish editor/ProjectForge.Editor/ProjectForge.Editor.csproj -c Release -r win-x64 --self-contained true -o $app "-p:ForgeGpuDiagnostics=$($GpuDiagnostics.IsPresent)"
cmake -S editor/Launcher -B out/launcher -A x64
cmake --build out/launcher --config Release
Copy-Item 'out/launcher/Release/Project Forge.exe' $launcher
$symbols = New-Item -ItemType Directory -Force -Path (Join-Path $root 'Symbols')
Get-ChildItem $app -Filter '*.pdb' -File | Move-Item -Destination $symbols.FullName -Force
$native = New-Item -ItemType Directory -Force -Path (Join-Path $root 'Engine')
Move-Item (Join-Path $app 'forge_abi.dll') $native.FullName -Force
# Сохраняем исходные уведомления именно опубликованных managed/native NuGet-пакетов.
$noticeArgs = @($app, 'editor/ProjectForge.Editor/obj/project.assets.json', 'third_party/licenses/managed')
if ($GpuDiagnostics.IsPresent) { $noticeArgs += 'third_party/licenses/renderer' }
dotnet run --project tools/DistributionNotices/DistributionNotices.csproj -c Release -- @noticeArgs
if ($LASTEXITCODE -ne 0) { throw 'Не удалось собрать уведомления лицензий runtime' }
# В экспорт попадают только файлы, созданные при публикации приложения.
Get-ChildItem $app -File -Recurse | ForEach-Object {
    [IO.Path]::GetRelativePath($app, $_.FullName)
} | Set-Content (Join-Path $native.FullName 'runtime-files.txt') -Encoding utf8NoBOM
# В обычном пакете и явно выбранном полном GPU-preview есть проверенные открываемые примеры.
if (!$GpuDiagnostics.IsPresent -or $IncludeExamples.IsPresent) {
    $examples = New-Item -ItemType Directory -Force -Path (Join-Path $root 'Examples')
    # The robot and camera templates share these assets. Comparing only the files that exist
    # in the source directory would silently accept a removed frame or missing scene.
    foreach ($relative in @('Project.forgeproj', 'Scenes/Main.forgeScene', 'Assets/Sprites/robot-01.png',
                             'Assets/Sprites/robot-02.png', 'Assets/Sprites/beacon.png', 'Assets/Sprites/crystal.png')) {
        $required = Join-Path 'samples/2D-Demo' $relative
        if (!(Test-Path -LiteralPath $required -PathType Leaf)) {
            throw "В шаблонах робота и камеры отсутствует файл $relative"
        }
    }
    foreach ($name in @('2D-Demo', 'Adventure')) {
        Copy-Item -LiteralPath "samples/$name" -Destination $examples.FullName -Recurse -Force
        $sourceExample = (Resolve-Path -LiteralPath "samples/$name").Path
        $packedExample = Join-Path $examples.FullName $name
        foreach ($file in Get-ChildItem -LiteralPath $sourceExample -File -Recurse) {
            $relative = [IO.Path]::GetRelativePath($sourceExample, $file.FullName)
            $packedFile = Join-Path $packedExample $relative
            if (!(Test-Path -LiteralPath $packedFile -PathType Leaf) -or
                (Get-FileHash -LiteralPath $file.FullName).Hash -ne (Get-FileHash -LiteralPath $packedFile).Hash) {
                throw "Файл примера $name отсутствует или повреждён: $relative"
            }
        }
    }
}
if (@(Get-ChildItem $root -File).Count -ne 1) { throw 'В корне пакета есть лишние файлы' }

# Запускаем именно распакованный комплект из пути с пробелами и кириллицей.
$test = Join-Path $env:RUNNER_TEMP 'Проверка Project Forge'
Copy-Item -LiteralPath $root -Destination $test -Recurse
$process = Start-Process (Join-Path $test 'Project Forge.exe') -PassThru
$child = $null
try {
    foreach ($i in 1..90) {
        Start-Sleep -Milliseconds 500
        if (!$child) {
            $info = Get-CimInstance Win32_Process -Filter "ParentProcessId = $($process.Id) AND Name = 'ProjectForge.Editor.exe'"
            if ($info) { $child = Get-Process -Id $info.ProcessId }
        }
        if ($child) {
            $child.Refresh()
            if ($child.HasExited) { throw "Редактор завершился с кодом $($child.ExitCode)" }
            if ($child.MainWindowHandle -ne 0 -and $child.MainWindowTitle -like '*Project Forge*' -and $child.Responding) {
                Start-Sleep -Seconds 3
                $child.Refresh()
                if (!$child.HasExited -and $child.MainWindowHandle -ne 0 -and $child.Responding) {
                    Write-Host "Главное окно отвечает: $($child.MainWindowTitle)"
                    return
                }
            }
        }
    }
    throw 'Главное окно не появилось'
} catch {
    Get-Content "$env:LOCALAPPDATA/ProjectForge/Logs/editor.log" -ErrorAction SilentlyContinue
    throw
} finally {
    if ($child -and !$child.HasExited) { $child.Kill() }
    if (!$process.HasExited) { $process.Kill() }
}
