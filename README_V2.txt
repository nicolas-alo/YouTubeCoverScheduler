YOUTUBE COVER SCHEDULER V2

Incluye:
- V1: programación de 2 portadas para el directo general kOZ9w9H6SAE.
- V1: arrastrar y soltar, PROGRAMAR y CAMBIAR AHORA.
- V2: tablero general con todos los programas.
- Cada programa tiene portada, playlist y clave de transmisión propias.
- Playlist general "streaming" se detecta automáticamente al conectar YouTube.
- Al seleccionar un programa: cambia título/portada del 24 HS, crea directo no listado con formato NOMBRE - YYYY-MM-DD, vincula la clave, aplica portada y agrega a playlist del programa + streaming.
- V2: recuadro único de TRANSMISIÓN ACTIVA debajo de los programas, con una sola portada, título del 24 HS, título/URL del no listado y botón FINALIZAR.
- FINALIZAR: coloca primero el 24 HS en la  configurada y luego finaliza el directo no listado.
- Configuración: imagen y título de .
- Configuración de cada programa: playlist y clave de transmisión.

IMPORTANTE:
- No incluye client_secret.json. Copialo junto al EXE después de compilar.
- No copies la carpeta de token entre PCs.
- La primera autorización se guarda localmente en %APPDATA%\\YouTubeCoverSchedulerV2\\token_youtube.
- Esta versión debe probarse antes de usarla en producción. No se pudo compilar aquí porque el entorno de generación no incluye .NET SDK.


MEJORA V2: recuperación del programa activo consultando broadcasts reales de YouTube al conectar; el 24 HS queda excluido.


RECUPERACION: al conectar YouTube se hace una unica consulta de recuperacion de broadcasts de programas activos; luego continua el funcionamiento normal.
