# Один сквозной путь в реальном комплекте, уже собранном текущим заданием CI.
param([Parameter(Mandatory=$true)][string]$TestEditor)
$ErrorActionPreference = 'Stop'
$env:FORGE_TEST_COMBINED_EXPORT_ONLY = '1'
$env:FORGE_TEST_BOX2D = '1'
$env:FORGE_CAPTURE_WINDOWS = '1'
$env:FORGE_TEST_PACKAGED_ROOT = (Resolve-Path out/editor/windows-x64).Path
$env:FORGE_TEST_COMBINED_EXPORT_PARENT = Join-Path (Get-Location) 'out/combined-export'
$p = Start-Process $TestEditor -PassThru -RedirectStandardOutput "$env:RUNNER_TEMP/combined-export.out" -RedirectStandardError "$env:RUNNER_TEMP/combined-export.err"
if (!$p.WaitForExit(120000)) {
  $p.Kill()
  $p.WaitForExit()
  Get-Content "$env:RUNNER_TEMP/combined-export.out" -Tail 60 -ErrorAction SilentlyContinue
  Get-Content "$env:RUNNER_TEMP/combined-export.err" -ErrorAction SilentlyContinue
  throw 'Превышено время проверки связанных систем'
}
Get-Content "$env:RUNNER_TEMP/combined-export.out" -Tail 60
Get-Content "$env:RUNNER_TEMP/combined-export.err"
if ($p.ExitCode -ne 0) { throw "Сбой сквозного экспорта ($($p.ExitCode))" }
$exe = Join-Path $env:FORGE_TEST_COMBINED_EXPORT_PARENT 'Game/Game.exe'
$launcher = Start-Process $exe -PassThru
$window = $null
try {
  foreach ($i in 1..60) {
    Start-Sleep -Milliseconds 500
    $child = Get-CimInstance Win32_Process -Filter "ParentProcessId = $($launcher.Id) AND Name = 'ProjectForge.Editor.exe'"
    if (!$child) { continue }
    $window = Get-Process -Id $child.ProcessId
    if ($window.MainWindowTitle -eq 'Combined systems export' -and $window.Responding) {
      if (!$window.CloseMainWindow() -or !$window.WaitForExit(10000)) { throw 'Не удалось закрыть самостоятельную игру' }
      if (!$launcher.WaitForExit(5000) -or $launcher.ExitCode -ne 0) { throw 'Сбой Game.exe' }
      Write-Host 'Настоящий Game.exe: окно игры отвечает, процесс корректно завершён.'
      return
    }
  }
  throw 'Не запустилась игра со связанными системами'
} finally {
  if ($window -and !$window.HasExited) { $window.Kill() }
  if (!$launcher.HasExited) { $launcher.Kill() }
  Remove-Item Env:FORGE_TEST_COMBINED_EXPORT_ONLY -ErrorAction SilentlyContinue
  Remove-Item Env:FORGE_TEST_COMBINED_EXPORT_PARENT -ErrorAction SilentlyContinue
}
