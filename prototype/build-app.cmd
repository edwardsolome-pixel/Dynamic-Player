@echo off
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
set WINMD=%WINDIR%\System32\WinMetadata
set DIR=%~dp0

if not exist "%DIR%Windows.dll" (
  echo Building Windows.dll facade...
  "%CSC%" /nologo /target:library /out:"%DIR%Windows.dll" ^
    /reference:"%FW%\System.Runtime.dll" ^
    /reference:"%WINMD%\Windows.Foundation.winmd" ^
    /reference:"%WINMD%\Windows.Storage.winmd" ^
    "%DIR%WindowsFacade.cs"
  if errorlevel 1 goto fail
)

echo Building DynamicPlayer.exe...
"%CSC%" /nologo /target:winexe /out:"%DIR%DynamicPlayer.exe" ^
  /reference:"%FW%\System.dll" ^
  /reference:"%FW%\System.Core.dll" ^
  /reference:"%FW%\System.Drawing.dll" ^
  /reference:"%FW%\System.Windows.Forms.dll" ^
  /reference:"%FW%\System.Runtime.dll" ^
  /reference:"%FW%\System.Runtime.WindowsRuntime.dll" ^
  /reference:"%DIR%Windows.dll" ^
  /reference:"%WINMD%\Windows.Foundation.winmd" ^
  /reference:"%WINMD%\Windows.Media.winmd" ^
  /reference:"%WINMD%\Windows.Storage.winmd" ^
  /resource:"%DIR%..\assets\cover-placeholder.png",DynamicPlayer.CoverPlaceholder.png ^
  /win32icon:"%DIR%..\assets\app.ico" ^
  "%DIR%DynamicPlayerWinForms.cs"
if errorlevel 1 goto fail

echo Done: %DIR%DynamicPlayer.exe
pause
exit /b 0

:fail
echo Build failed.
pause
exit /b 1
