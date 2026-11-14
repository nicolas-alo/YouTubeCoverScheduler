YOUTUBE COVER SCHEDULER V1

Objetivo:
Cambiar automáticamente la miniatura del directo general 24h de YouTube.

DIRECTO FIJO:
kOZ9w9H6SAE

Requisitos:
- Windows 10/11 x64
- .NET 8 SDK para compilar (Visual Studio 2022 también sirve)
- YouTube Data API v3 habilitada en el proyecto de Google Cloud

Credencial:
Copiar el archivo OAuth descargado de Google Cloud como:
client_secret.json
al lado del .exe durante la primera ejecución.
No compartir ese archivo públicamente.

Compilar:
dotnet restore
dotnet publish -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true /p:IncludeNativeLibrariesForSelfExtract=true

El ejecutable quedará en:
bin\Release\net8.0-windows\win-x64\publish\

Primera ejecución:
1. Abrir el .exe.
2. Cargar las dos imágenes.
3. Definir los horarios.
4. Guardar.
5. Pulsar CONECTAR YOUTUBE.
6. Google abrirá el navegador para autorizar la cuenta.
7. Dejar el programa abierto para que ejecute los cambios.

La configuración y el token OAuth se guardan en AppData del usuario.
