@echo off
REM Dvojklik = sestavi DEMOVERZI (Unity, Windows x64) do dist\unity\win64-demo.
REM Veskerou praci dela build.ps1 (docs\unity\05-build.md).
REM Bez diakritiky schvalne: cmd.exe nebezi v UTF-8.
setlocal
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1" -Edition demo %*
set "KOD=%ERRORLEVEL%"
echo %cmdcmdline% | find /i "%~nx0" >nul
if not errorlevel 1 pause
endlocal & exit /b %KOD%
