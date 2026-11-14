@echo off
setlocal
cd /d "%~dp0"
where dotnet >nul 2>nul
if errorlevel 1 (
  echo No se encontro dotnet. Instala .NET 8 SDK o abre este proyecto desde Visual Studio 2022.
  pause
  exit /b 1
)
dotnet restore
if errorlevel 1 pause & exit /b 1
dotnet publish -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true /p:IncludeNativeLibrariesForSelfExtract=true
if errorlevel 1 pause & exit /b 1
copy /Y client_secret.json "bin\Release\net8.0-windows\win-x64\publish\client_secret.json" >nul
if errorlevel 1 echo ADVERTENCIA: No se encontro client_secret.json en la carpeta del proyecto.
echo.
echo BUILD TERMINADO.
echo EXE: bin\Release\net8.0-windows\win-x64\publish\YouTubeCoverSchedulerV1.exe
echo.
pause
