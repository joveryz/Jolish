@echo off
rem Builds Jolish (Release, win-x64) into .\publish-win. Doesn't stop or start it: start-win.cmd does that and calls this.
rem Fails if Jolish is running from .\publish-win (its files are locked); exit it first or use start-win.cmd.
setlocal
cd /d "%~dp0"
set "OUT=%~dp0publish-win"

echo Building Jolish into %OUT%...
rem -r win-x64 keeps only the Windows x64 native libraries (the Copilot runtime alone is ~320 MB per platform).
dotnet publish "src\Jolish.Desktop\Jolish.Desktop.csproj" -c Release -r win-x64 --self-contained false -o "%OUT%" --nologo -v q
if errorlevel 1 (
  echo.
  echo Build failed. See the errors above.
  if /i not "%~1"=="nopause" pause
  exit /b 1
)

echo Built: %OUT%\Jolish.Desktop.exe
exit /b 0
