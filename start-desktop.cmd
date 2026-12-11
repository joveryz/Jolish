@echo off
rem Double-click to build the cross-platform Jolish (Avalonia, Release), stop the running instance,
rem publish into .\publish-desktop and start it.
setlocal
cd /d "%~dp0"
set "OUT=%~dp0publish-desktop"

rem Compile first without touching .\publish-desktop, so a broken build leaves the running app alone.
echo Building Jolish.Desktop...
dotnet build "src\Jolish.Desktop\Jolish.Desktop.csproj" -c Release -r win-x64 --self-contained false --nologo -v q
if errorlevel 1 goto :failed

rem Stop every running Jolish.Desktop (only one instance may run, and its exe would be locked),
rem then wait until it has really exited.
powershell -NoProfile -Command ^
  "$p = @(Get-Process Jolish.Desktop -ErrorAction SilentlyContinue);" ^
  "if ($p.Count -eq 0) { Write-Host 'No running Jolish.Desktop.' } else {" ^
  "  $p | ForEach-Object { Write-Host ('Stopping Jolish.Desktop (PID {0})...' -f $_.Id) };" ^
  "  $p | Stop-Process -Force; $p | Wait-Process -Timeout 10 -ErrorAction SilentlyContinue }"

echo Publishing...
rem -r win-x64 keeps only the Windows x64 native libraries (the Copilot runtime alone is ~320 MB per platform).
dotnet publish "src\Jolish.Desktop\Jolish.Desktop.csproj" -c Release -r win-x64 --self-contained false -o "%OUT%" --nologo -v q
if errorlevel 1 goto :failed

echo.
echo Started: %OUT%\Jolish.Desktop.exe
start "" "%OUT%\Jolish.Desktop.exe"
timeout /t 3 >nul
exit /b 0

:failed
echo.
echo Build failed. See the errors above.
pause
exit /b 1
