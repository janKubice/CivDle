@echo off
REM Prelozi simulacni jadro do unity\Assets\CivDle\Plugins\Core a otevre
REM projekt ve verzi Unity z unity\ProjectSettings\ProjectVersion.txt.
REM Po cerstvem klonu je to nutne: DLL jadra nejsou v gitu a bez nich by
REM Unity otevrel projekt v Safe Mode (docs\unity\02-architektura.md 3.3).
setlocal
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0sync-unity-plugins.ps1"
if errorlevel 1 (
    echo.
    echo Preklad jadra selhal - duvod je ve vypisu vyse.
    pause
    exit /b 1
)

for /f "tokens=2" %%v in ('findstr /b "m_EditorVersion:" "%~dp0..\..\unity\ProjectSettings\ProjectVersion.txt"') do set "VERZE=%%v"
set "UNITY=C:\Program Files\Unity\Hub\Editor\%VERZE%\Editor\Unity.exe"
if not "%CIVDLE_UNITY%"=="" set "UNITY=%CIVDLE_UNITY%"
if not exist "%UNITY%" (
    echo Nenasel jsem Unity %VERZE%: %UNITY%
    echo Nainstaluj ji pres Unity Hub nebo nastav promennou CIVDLE_UNITY.
    pause
    exit /b 1
)

start "" "%UNITY%" -projectPath "%~dp0..\..\unity"
endlocal
