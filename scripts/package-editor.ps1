# Собирает автономный пакет Windows и проверяет запуск через корневой EXE.
param([switch]$GpuDiagnostics)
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
