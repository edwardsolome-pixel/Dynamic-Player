@echo off
setlocal
set "SRC=%~dp0..\prototype"
set "DST=%~dp0..\..\DynamicPlayerRuntime"

if not exist "%SRC%\DynamicPlayer.exe" (
  echo Build first: prototype\build-app.cmd
  pause
  exit /b 1
)

if not exist "%DST%" mkdir "%DST%"
copy /y "%SRC%\DynamicPlayer.exe" "%DST%\" >nul
copy /y "%SRC%\Windows.dll" "%DST%\" >nul
echo Deployed to "%DST%"
echo Run: "%DST%\DynamicPlayer.exe"  (or the Dynamic Player.lnk in the project root)
pause
