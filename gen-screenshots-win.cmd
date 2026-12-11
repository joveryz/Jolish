@echo off
rem Renders every Jolish window (Light + Dark) off screen into .\screenshots-win.
rem The Popup and Ask windows call Copilot (about 1-3 AI credits); pass --no-ai to skip them.
setlocal
cd /d "%~dp0"
set "OUT=%~dp0screenshots-win"

dotnet run --project "src\Jolish.Screenshots\Jolish.Screenshots.csproj" -c Release -- --out "%OUT%" %*
if errorlevel 1 (
  echo.
  echo Screenshots failed. See the errors above.
  pause
  exit /b 1
)
exit /b 0