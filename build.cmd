@echo off
rem Double-click to build Jolish (Release) into .\publish and start it.
setlocal
cd /d "%~dp0"
set "OUT=%~dp0publish"

rem Stop any running Jolish: the exe in .\publish would be locked, and only one instance may run.
powershell -NoProfile -Command "Get-Process Jolish -ErrorAction SilentlyContinue | Stop-Process; Start-Sleep -Milliseconds 500"

echo Building Jolish...
dotnet publish "src\Jolish\Jolish.csproj" -c Release -o "%OUT%" --nologo
if errorlevel 1 (
    echo.
    echo Build failed. See the errors above.
    pause
    exit /b 1
)

echo.
echo Build succeeded: %OUT%\Jolish.exe
start "" "%OUT%\Jolish.exe"
timeout /t 3 >nul
