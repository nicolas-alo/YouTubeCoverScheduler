@echo off
setlocal
cd /d "%~dp0"
echo ===============================================
echo   YOUTUBE COVER SCHEDULER V2 - BUILD
 echo ===============================================
if not exist client_secret.json (
  echo.
  echo FALTA client_secret.json junto a este BAT.
  pause
  exit /b 1
)
dotnet restore
if errorlevel 1 goto :error
dotnet publish -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true /p:IncludeNativeLibrariesForSelfExtract=true
if errorlevel 1 goto :error
echo.
echo BUILD COMPLETADO.
echo EXE:
echo %~dp0bin\Release\net8.0-windows\win-x64\publish\YouTubeCoverSchedulerV2.exe
echo.
pause
exit /b 0
:error
echo.
echo ERROR DE COMPILACION.
pause
exit /b 1
