## EchoDesk 1.5.0 — Centro de control de escritorio y Battery Hub

- **Aplicación de Windows independiente** con WebView2 integrado: ya no abre el configurador en Chrome/Edge por defecto. El SDK oficial redistribuible está incluido, con licencia y hashes. Requiere WebView2 Runtime; si falta, la ventana muestra instrucciones y un panel alternativo.
- **Conexión inteligente:** detecta IP privada, Wi-Fi o Ethernet, ordena interfaces con puerta de enlace, refresca cada 4 segundos y permite copiar la dirección. QR local sin PIN para móviles. Silk sigue usando la dirección local y PIN; tras un cambio de red hay que usar la dirección nueva.
- **Battery Hub:** panel General/Inicio con detección de laptop/escritorio por información del sistema, batería y carga de Windows cuando existe, periféricos Bluetooth conectados y mandos compatibles. No inventa niveles: guion cuando Windows no los informa.
- Conserva Spotify, perfiles, segunda pantalla, resolución y entrada táctil de 1.4.0. El monitor virtual sigue requiriendo su controlador independiente.
- Windows 10/11 x64 o x86; ARM64 nativo no incluido. Extrae el ZIP y ejecuta Instalar.cmd. No se requiere navegador externo para configurar el PC.
- Verificado en Windows por GitHub Actions: compilación del ZIP, igualdad de archivos con el código fuente, regresiones C#/JS y sesión/API local real (batería/red). Escaneo personalizado de Defender sin detecciones; motor activo, protección en tiempo real inactiva. No certifica seguridad. Falta probar la ventana WebView2, batería de periféricos reales y Silk en el hardware del usuario. [Resultados](https://github.com/Miguel0708/EchoDesk/actions/runs/52239368645). SHA-256: 15abbea6309676608df8d5c042b8b4a5999bd479f2dad0f38fe2e834d37f2e4f.
- [Descargar ZIP de Windows](https://github.com/Miguel0708/EchoDesk/releases/tag/v1.5.0).

# EchoDesk

Panel de control táctil para controlar un PC con Windows desde un Amazon Echo Show 5, otro dispositivo con navegador o una pantalla de la red local. No necesita un APK en Alexa.

## Versiones

| Versión | Contenido | Código fuente | Descarga |
|---|---|---|---|
| 1.4.0 (actual) | Monitor virtual mediante controlador firmado externo, modos de Windows, 15–60 FPS objetivo, streaming continuo y ratón táctil autorizado. | [v1.4.0](versions/v1.4.0) | [Release 1.4.0](https://github.com/Miguel0708/EchoDesk/releases/tag/v1.4.0) |
| 1.3.0 | Visor local de escritorio extendido, calidad JPEG adaptable, un fotograma en vuelo, consentimiento explícito y métricas de fluidez. | [v1.3.0](versions/v1.3.0) | [Release 1.3.0](https://github.com/Miguel0708/EchoDesk/releases/tag/v1.3.0) |
| 1.2.4 | Búsqueda automática opcional con API oficial autorizada de Musixmatch, enlace a Letras.com y LRC local. | [v1.2.4](versions/v1.2.4) | [Release 1.2.4](https://github.com/Miguel0708/EchoDesk/releases/tag/v1.2.4) |
| 1.2.3 | Letras LRC sincronizadas, reloj automático cuando está disponible y ajuste manual. | [v1.2.3](versions/v1.2.3) | [Release 1.2.3](https://github.com/Miguel0708/EchoDesk/releases/tag/v1.2.3) |
| 1.2.2 | Búsqueda alternativa Deezer, coincidencias de títulos y créditos mejoradas, pausas independientes. | [v1.2.2](versions/v1.2.2) | [Release 1.2.2](https://github.com/Miguel0708/EchoDesk/releases/tag/v1.2.2) |
| 1.2.1 | Paquete de usuario separado de las pruebas de desarrollo. | [v1.2.1](versions/v1.2.1) | [Release 1.2.1](https://github.com/Miguel0708/EchoDesk/releases/tag/v1.2.1) |
| 1.2.0 (alerta de Defender, pendiente de revisión) | Biblioteca local de portadas, enlaces Spotify y pausa ante HTTP 503. | [v1.2.0](versions/v1.2.0) | Conservado como histórico; no instalar si Defender lo bloquea. |
| 1.1.9 | Corrección de identificación del artista, búsqueda por edición y diagnóstico de portadas. | [v1.1.9](versions/v1.1.9) | [ZIP para Windows](downloads/EchoDesk_1.1.9_Windows.zip) |
| 1.1.8 | Portada alternativa de catálogo y fondo difuminado dinámico, sin verde fijo. | [v1.1.8](versions/v1.1.8) | [ZIP para Windows](downloads/EchoDesk_1.1.8_Windows.zip) |
| 1.1.7 | Panel de reproducción de Spotify con portada, canción y artista; controles simplificados. | [v1.1.7](versions/v1.1.7) | [ZIP para Windows](downloads/EchoDesk_1.1.7_Windows.zip) |
| 1.1.6 | Atajos del teclado numérico para Voicemod, captura de teclas y códigos diferenciados de Windows. | [v1.1.6](versions/v1.1.6) | [ZIP para Windows](downloads/EchoDesk_1.1.6_Windows.zip) |
| 1.1.5 | Control alternativo de Spotify de escritorio mediante accesibilidad cuando no se publica una sesión multimedia. | [v1.1.5](versions/v1.1.5) | [ZIP para Windows](downloads/EchoDesk_1.1.5_Windows.zip) |
| 1.1.4 | Identidad visual e iconos nuevos, detección ampliada de sesiones de Spotify y diagnóstico mejorado. | [v1.1.4](versions/v1.1.4) | [ZIP para Windows](downloads/EchoDesk_1.1.4_Windows.zip) |
| 1.1.3 | Navegación sin robar foco y controles aislados de Spotify mediante sesiones de Windows. | [v1.1.3](versions/v1.1.3) | [ZIP para Windows](downloads/EchoDesk_1.1.3_Windows.zip) |
| 1.1.2 | Correcciones de compilación CS0051 y CS0136; incluye todas las funciones de 1.1. | [v1.1.2](versions/v1.1.2) | [ZIP para Windows](downloads/EchoDesk_1.1.2_Windows.zip) |
| 1.1.1 (histórica) | Corrección de compilación CS0051; incluye todas las funciones de 1.1. | [v1.1.1](versions/v1.1.1) | [ZIP para Windows](downloads/EchoDesk_1.1.1_Windows.zip) |
| 1.1 (histórica) | Detección de aplicaciones, iconos de Windows, submenús para Spotify, Discord y OBS, y menús personalizados. | [v1.1](versions/v1.1) | [ZIP para Windows](downloads/EchoDesk_1.1_Windows.zip) |
| 1.0 (histórica) | Panel inicial, perfiles, botones personalizados, audio, aplicaciones, control del sistema, métricas y vinculación por PIN. | [v1.0](versions/v1.0) | [ZIP para Windows](downloads/EchoDesk_1.0_Windows.zip) |

**Importante:** las versiones originales 1.0 y 1.1 tenían un error de compilación CS0051; la 1.1.1 todavía tenía un conflicto de nombres CS0136. La 1.1.4 conserva las correcciones anteriores y pasó la compilación en Windows.

Descarga la versión actual desde [GitHub Releases](https://github.com/Miguel0708/EchoDesk/releases) o desde el ZIP en `downloads/`.

**Aviso de seguridad:** el ZIP 1.2.0 contenía un archivo de pruebas señalado como `Trojan:Script/Wacatac.H!ml` por Microsoft Defender en un equipo. No ejecutes ese ZIP si fue bloqueado; no desactives el antivirus ni crees exclusiones. Las pruebas permanecen en el repositorio para revisión. El paquete 1.2.1 separa las pruebas de la distribución. El [examen personalizado de Defender y las pruebas de Windows](https://github.com/Miguel0708/EchoDesk/actions/runs/51286032191) no reportaron detecciones en el paquete 1.2.1 o su ejecutable, con el motor activo y la protección en tiempo real inactiva en el runner. Esto no certifica la seguridad ni confirma un falso positivo en 1.2.0. El ejecutable no está firmado digitalmente.

## Instalación

1. Descarga el ZIP de la versión deseada en tu PC con Windows 10/11.
2. Extrae todos los archivos y ejecuta `Instalar.cmd`.
3. El instalador compila `EchoDesk.exe` mediante .NET Framework incluido en Windows; no se incluye un ejecutable precompilado.
4. Conecta el PC y Alexa a la misma red Wi-Fi privada. Abre Silk, introduce la dirección local del configurador y vincula con el PIN.

Si actualizas desde 1.0, el instalador de 1.4.0 está diseñado para conservar tu configuración.

- [Guía de la versión 1.4.0](versions/v1.4.0/LEEME.txt)
- [Guía de la versión 1.3.0](versions/v1.3.0/LEEME.txt)
- [Guía de la versión 1.2.4](versions/v1.2.4/LEEME.txt)
- [Guía de la versión 1.2.3](versions/v1.2.3/LEEME.txt)
- [Guía de la versión 1.2.2](versions/v1.2.2/LEEME.txt)
- [Guía de la versión 1.2.1](versions/v1.2.1/LEEME.txt)
- [Guía de la versión 1.2.0](versions/v1.2.0/LEEME.txt)
- [Guía de la versión 1.1.9](versions/v1.1.9/LEEME.txt)
- [Guía de la versión 1.1.8](versions/v1.1.8/LEEME.txt)
- [Guía de la versión 1.1.7](versions/v1.1.7/LEEME.txt)
- [Guía de la versión 1.1.6](versions/v1.1.6/LEEME.txt)
- [Guía de la versión 1.1.5](versions/v1.1.5/LEEME.txt)
- [Guía de la versión 1.1.4](versions/v1.1.4/LEEME.txt)
- [Guía de la versión 1.1.3](versions/v1.1.3/LEEME.txt)
- [Guía de la versión 1.1.2](versions/v1.1.2/LEEME.txt)
- [Guía de la versión 1.1.1](versions/v1.1.1/LEEME.txt)
- [Guía de la versión 1.1](versions/v1.1/LEEME.txt)
- [Guía de la versión 1.0](versions/v1.0/LEEME.txt)

## Monitor virtual y táctil (1.4.0)

1. En el configurador **Pantalla → Instalar driver firmado**, descarga la utilidad oficial [Virtual Driver Control](https://github.com/VirtualDrivers/Virtual-Display-Driver/releases/latest). En su Dashboard instala el controlador firmado con autorización de Windows. EchoDesk no incluye ni instala un driver propio.
2. En EchoDesk pulsa **Crear monitor virtual**, luego **Extender Windows**. Si el controlador no responde, agrega un monitor en Virtual Driver Control y pulsa Actualizar. Comprueba que Windows muestre la pantalla adicional.
3. Selecciona el monitor virtual y un modo admitido por Windows (resolución y Hz). Aplicar un modo detiene la sesión; confirma y comparte de nuevo. Puedes configurar modos personalizados desde Virtual Driver Control.
4. Activa opcionalmente **Permitir control táctil** y pulsa Compartir. En Alexa, Pantalla → Conectar. Toque/clic, pulsación larga/clic derecho, arrastre y botones de rueda. Se emula el ratón, no multitáctil nativo ni ventanas elevadas.
5. Usa **Continuo**, 30 FPS y 640×400/800×480 para empezar. Ahora se puede seleccionar 15, 30, 45 o 60 FPS objetivo y seis resoluciones máximas de imagen; la resolución de transmisión no altera el escritorio real. El modo Compatible conserva la transmisión por petición. Los números de FPS indican dibujo, no latencia extremo a extremo.

La transmisión continua evita una solicitud HTTP por imagen; utiliza JPEG con prefijo de longitud, decodifica una imagen a la vez y conserva solo la más reciente pendiente. No se garantiza alcanzar 60 FPS. La captura, instalación del controlador, tacto y velocidad reales quedan por probar en el Echo Show físico. No desactives el antivirus ni Secure Boot. Solo red privada de confianza (HTTP local sin cifrar).

**Verificación 1.4.0:** compilación Windows, integridad del paquete y regresiones C#/JS aprobadas. Examen personalizado Microsoft Defender sin detecciones (motor activo, protección en tiempo real inactiva). [Resultados](https://github.com/Miguel0708/EchoDesk/actions/runs/52233081370). SHA-256: `519300752bbf3f58e35ac29480399cb7c46daefa771bfdb32423bf4cfcb7c625`. Prueba en PC/Echo Show físicos pendiente.

## Segunda pantalla (1.3.0, histórica)

En el configurador de Windows, pulsa **Pantalla**, selecciona un monitor y confirma **Compartir**. Abre EchoDesk en el Echo Show y pulsa **Pantalla → Conectar**. Windows debe detectar una segunda pantalla para extender el escritorio (Win + P → Extender); sin ella puedes visualizar la principal. Puedes usar un monitor, un adaptador HDMI que simule uno o un [controlador virtual firmado de terceros](https://github.com/VirtualDrivers/Virtual-Display-Driver). EchoDesk no instala el controlador automáticamente.

El visor usa captura GDI reducida directamente al tamaño de destino, JPEG binario sin cola de imágenes y conexión HTTP local reutilizable. Tiene cuatro niveles de calidad (automático adapta los tres más ligeros), tope de 30 capturas/s y métricas de FPS y tiempo por fotograma; el último no equivale a la latencia real pantalla a pantalla. Es de solo visualización, sin audio ni entrada táctil de Windows. No garantiza latencia cero, juegos en pantalla completa exclusiva, captura de vídeo protegido o compatibilidad con todos los monitores virtuales. Recomendada red privada con Ethernet en el PC y Wi-Fi de 5 GHz en el Echo Show si está disponible.

El permiso se habilita desde el PC, caduca a las dos horas y se revoca al bloquear Windows, cambiar la disposición de monitores/PIN o detener el uso compartido. Solo un dispositivo vinculado a la vez. No se almacenan fotogramas en el disco. HTTP local **sin cifrado**; no exponer el servicio a Internet.

**Verificación 1.3.0:** compilación real con el compilador de Windows del instalador, integridad del ZIP, regresiones C#/JS (captura simulada, límites, permisos, coordenadas negativas, caducidad y gestión del visor) y examen personalizado Microsoft Defender sin detecciones; motor activo, protección en tiempo real inactiva en el runner. [Resultados](https://github.com/Miguel0708/EchoDesk/actions/runs/52219393304). Falta comprobar la captura GDI, el navegador Silk y las métricas de rendimiento en el equipo y Echo Show físicos. SHA-256 del ZIP: `acf95e4885d07a805cc255e81ba8758a15dc8dea6c373b9d5e3c9fe3aab21b87`.

**Estado:** la 1.2.4 pasó compilación, integridad del ZIP, regresiones C#/JS con respuestas sintéticas del proveedor de letras, consultas reales de portadas y escaneo personalizado Defender sin detecciones (motor activo, protección en tiempo real inactiva). [Resultados](https://github.com/Miguel0708/EchoDesk/actions/runs/52050342142). La nueva búsqueda requiere una clave y licencia de Musixmatch adecuadas, sin acceso real de letras probado. El enlace a Letras.com realiza una búsqueda web, no extracción. La 1.2.3 pasó compilación de Windows, integridad, regresiones de letras y portadas, y escaneo personalizado Defender sin detecciones (motor activo, protección en tiempo real inactiva en el runner). [Resultados](https://github.com/Miguel0708/EchoDesk/actions/runs/52047550719). Las letras se importan localmente como LRC; la sincronización automática depende del reloj publicado en Windows/Spotify y no se ha probado en un Echo Show físico. Versiones iniciales de desarrollo. La 1.2.2 pasó compilación, regresión, integridad y examen personalizado Defender sin detecciones (motor activo, protección en tiempo real inactiva en el runner). Deezer devolvió portadas reales de Blinding Lights, Bichiyal y De Lejitos - Remix; Spotify devolvió las tres portadas conocidas. [Resultados](https://github.com/Miguel0708/EchoDesk/actions/runs/51376280872). Deezer utiliza título y artista para buscar, y comprueba el álbum si se conoce. La disponibilidad del catálogo externo puede cambiar; falta verificar el equipo real. La 1.2.0 pasó compilación, regresión, biblioteca local y descarga real de las tres portadas Bichiyal, SUERTE y De Lejitos - Remix de Spotify ([resultados](https://github.com/Miguel0708/EchoDesk/actions/runs/51284029156)). Los enlaces oficiales de Spotify constituyen un catálogo inicial limitado a esas tres canciones; puede ampliarse desde el configurador pegando enlaces o imágenes locales. Ante 503/429 se pausa MusicBrainz; no se automatiza Ben Dodson. Falta validar el PC y Echo Show reales. La 1.1.9 pasó la compilación y las pruebas de regresión de Windows; la consulta real obtuvo y decodificó una portada de Dua Lipa después de aumentar el tiempo de espera y añadir reintentos ([resultado](https://github.com/Miguel0708/EchoDesk/actions/runs/51280865336)). Falta verificar con Spotify y Echo Show reales en el equipo del usuario. La 1.1.8 pasó compilación y pruebas de regresión de Windows, incluyendo selección de portada de catálogo con datos simulados y actualización del fondo. Falta comprobar el catálogo en vivo y el renderizado en Echo Show. La búsqueda alternativa envía título, artista y álbum (si se conoce) a MusicBrainz y obtiene imágenes de Cover Art Archive. La 1.1.7 pasó la compilación y pruebas de regresión de Windows; falta verificar Voicemod, Spotify real y la pantalla del Echo Show. La portada depende de la sesión multimedia publicada por Spotify. La 1.1.5 pasó compilación de Windows y pruebas automatizadas de regresión, incluyendo selección de controles de Spotify. Falta validar el nuevo control por accesibilidad en una instalación real de Spotify. La 1.1.4 pasó la compilación en Windows, las pruebas de regresión y las pruebas JavaScript mediante GitHub Actions. La versión 1.1.3 pasó compilación y pruebas de regresión en Windows mediante GitHub Actions. Se probaron casos simulados de sesiones de Spotify y navegador; todavía falta verificar el funcionamiento con Spotify y Echo Show 5 reales y la clasificación de antivirus. Usa EchoDesk solamente en una red local privada de confianza: HTTP no cifrado. No abras puertos del router ni desactives el firewall. Algunas acciones requieren atajos configurados en los programas instalados.

EchoDesk es un proyecto independiente, no afiliado a Amazon, Elgato ni a los demás proveedores mencionados.
