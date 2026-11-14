YOUTUBE COVER SCHEDULER V1

DIRECTO GENERAL FIJO
kOZ9w9H6SAE

QUE HACE
- Mantiene dos portadas configurables.
- Mantiene dos horarios configurables.
- Al llegar a cada horario, sube la miniatura correspondiente al directo general.
- Tiene ACTUALIZAR AHORA para probar manualmente.
- La PC debe permanecer encendida y el programa abierto.
- No interpreta feriados ni fines de semana: si queres otra configuracion, cambias imagenes/horarios y guardas.

PRIMER USO
1. Ejecuta BUILD_V1.bat en una PC Windows con .NET 8 SDK o Visual Studio 2022.
2. El EXE queda en:
   bin\Release\net8.0-windows\win-x64\publish\YouTubeCoverSchedulerV1.exe
3. El client_secret.json queda junto al EXE.
4. Abri el EXE.
5. Presiona CONECTAR YOUTUBE.
6. Se abrira el navegador para autorizar la cuenta.
7. Google guardara el token localmente en AppData.
8. Proba ACTUALIZAR AHORA con una imagen.

IMPORTANTE
- No compartas client_secret.json.
- No compartas la carpeta AppData\YouTubeCoverSchedulerV1\token.
- El archivo client_secret.json subido para esta prueba contiene un secreto que fue compartido en esta conversacion. Despues de comprobar que todo funciona, conviene rotar/eliminar ese secreto en Google Cloud y generar uno nuevo para la version definitiva.

REQUISITOS
- Windows 10/11 x64.
- .NET 8 SDK para compilar.
- Internet.


V1 SCOPE: se usa el scope OAuth https://www.googleapis.com/auth/youtube. Esta version guarda su autorizacion en %APPDATA%\YouTubeCoverSchedulerV1\token_youtube para no reutilizar tokens de versiones anteriores.
