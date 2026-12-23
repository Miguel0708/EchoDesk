# EchoDesk — instrucciones del proyecto

- Cada actualización de EchoDesk que solicite el usuario debe subirse al repositorio `Miguel0708/EchoDesk` en GitHub y publicarse como una nueva versión en GitHub Releases.
- Asigna una versión y etiqueta únicas; conserva el código fuente y paquete ZIP instalable para Windows en `versions/v<versión>/` y `downloads/EchoDesk_<versión>_Windows.zip`, respectivamente. Actualiza el README sin eliminar versiones anteriores ni sobrescribir sus releases.
- Verifica el ZIP y las pruebas de compilación y regresión de Windows antes de publicar. Agrega la nueva versión al flujo `.github/workflows/publish-releases.yml`, referenciando el commit que contiene los archivos verificados; confirma que el Release existe y que se adjuntó el ZIP. Si alguna prueba o publicación falla, informa al usuario.
