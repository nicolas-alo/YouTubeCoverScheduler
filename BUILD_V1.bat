@echo off
setlocal
cd /d "%~dp0"

echo ================================================
echo   YOUTUBE COVER SCHEDULER V1 - BUILD
echo ================================================
echo.

where dotnet >nul 2>nul
if errorlevel 1 (
  echo ERROR: No se encontro .NET SDK.
  echo Instala .NET 8 SDK o abre el proyecto desde Visual Studio 2022.
  pause
  exit /b 1
)

if not exist "client_secret.json" (
  echo ERROR: Falta client_secret.json en esta carpeta.
  pause
  exit /b 1
)

echo Restaurando paquetes...
dotnet restore
if errorlevel 1 (
  echo.
  echo ERROR durante dotnet restore.
  pause
  exit /b 1
)

echo.
if not exist "client_secret.json" (
  echo ERROR: client_secret.json no encontrado. Copialo en esta carpeta antes de compilar.
  pause
  exit /b 1
)

echo Compilando EXE autocontenido x64...
dotnet publish -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true /p:IncludeNativeLibrariesForSelfExtract=true
if errorlevel 1 (
  echo.
  echo ERROR durante la compilacion.
  pause
  exit /b 1
)

copy /Y "client_secret.json" "bin\Release\net8.0-windows\win-x64\publish\client_secret.json" >nul
if errorlevel 1 (
  echo ERROR copiando client_secret.json.
  pause
  exit /b 1
)

echo.
echo ================================================
echo   BUILD TERMINADO CORRECTAMENTE
 echo ================================================
echo.
echo Carpeta final:
echo %CD%\bin\Release\net8.0-windows\win-x64\publish\
echo.
echo EXE:
echo %CD%\bin\Release\net8.0-windows\win-x64\publish\YouTubeCoverSchedulerV1.exe
echo.
pause
