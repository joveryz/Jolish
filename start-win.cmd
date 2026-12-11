@echo off
rem Double-click: stops the running Jolish, rebuilds it into .\publish-win (build-win.cmd) and starts it.
setlocal
cd /d "%~dp0"

rem Stop every running Jolish (its files in .\publish-win would be locked), then wait until it has really exited.
powershell -NoProfile -Command ^
  "$p = @(Get-Process Jolish.Desktop -ErrorAction SilentlyContinue);" ^
  "if ($p.Count -eq 0) { Write-Host 'No running Jolish.' } else {" ^
  "  $p | ForEach-Object { Write-Host ('Stopping Jolish (PID {0})...' -f $_.Id) };" ^
  "  $p | Stop-Process -Force; $p | Wait-Process -Timeout 10 -ErrorAction SilentlyContinue }"

call "%~dp0build-win.cmd" nopause
if errorlevel 1 goto :failed

echo Starting Jolish...
start "" "%~dp0publish-win\Jolish.Desktop.exe"
timeout /t 3 >nul
exit /b 0

:failed
pause
exit /b 1