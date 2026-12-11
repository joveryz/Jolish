@echo off
rem Double-click to build Jolish (Release), stop the running instance, publish into .\publish and start it.
setlocal
cd /d "%~dp0"
set "OUT=%~dp0publish"

rem Compile first without touching .\publish, so a broken build leaves the running Jolish alone.
echo Building Jolish...
dotnet build "src\Jolish\Jolish.csproj" -c Release --nologo -v q
if errorlevel 1 goto :failed

rem Stop every running Jolish (only one instance may run, and its exe in .\publish would be locked),
rem then wait until it has really exited.
powershell -NoProfile -Command ^
  "$p = @(Get-Process Jolish -ErrorAction SilentlyContinue);" ^
  "if ($p.Count -eq 0) { Write-Host 'No running Jolish.' } else {" ^
  "  $p | ForEach-Object { Write-Host ('Stopping Jolish (PID {0})...' -f $_.Id) };" ^
  "  $p | Stop-Process -Force; $p | Wait-Process -Timeout 10 -ErrorAction SilentlyContinue }"

echo Publishing...
dotnet publish "src\Jolish\Jolish.csproj" -c Release -o "%OUT%" --nologo -v q
if errorlevel 1 goto :failed

echo.
echo Started: %OUT%\Jolish.exe
start "" "%OUT%\Jolish.exe"
timeout /t 3 >nul
exit /b 0

:failed
echo.
echo Build failed. See the errors above.
pause
exit /b 1
