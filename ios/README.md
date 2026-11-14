# iPhone / iPad en BAV 1.5

Integración USB mediante **pymobiledevice3 11.55.0**, distribuida como proceso auxiliar dentro del One File. No requiere un Python instalado en el PC de destino. Windows sí necesita el servicio/controlador oficial Apple Mobile Device, instalado por el usuario.

## Alcance de esta versión

- Detección USB, nombre del equipo y estado de confianza. Los equipos sin confianza también se muestran.
- Botón Vincular: solicita el emparejamiento, que debe aceptarse físicamente en iOS. El sondeo nunca acepta ni solicita confianza automáticamente.
- Captura periódica de pantalla por DVT, redimensionada a un máximo de 1600 px; intervalo mínimo de 750 ms entre capturas. **No equivale a vídeo fluido**.
- Pestañas y mosaicos mixtos, proporciones por dispositivo, sesión restaurada y reconexión automática.
- **Solo visualización en iPhone**: no se envían toques, teclado, audio ni portapapeles. Android mantiene scrcpy y sus controles. Las opciones Android de calidad, sincronización y ventana externa no se aplican a iOS.

pymobiledevice3 documenta vídeo y control en iOS 27+, pero ese servidor web/HID **no forma parte de esta integración**. No se promete equivalencia con el control de Android.

## Requisitos de captura

El iPhone debe estar vinculado y disponer de sus servicios de desarrollo: modo desarrollador cuando corresponda y Developer Disk Image compatible montada. BAV no habilita ese modo, no descarga/monta DDI ni modifica permisos automáticamente.

- iOS anterior a 17: servicios DVT sobre lockdown USB, si están disponibles.
- iOS 17.4+: túnel USB en el proceso, sin servicio privilegiado adicional.
- iOS 17.0–17.3: el túnel integrado de Windows no los soporta; se muestra el motivo. No se inicia `tunneld` ni se instala un controlador alternativo automáticamente.
- Bloqueo, contenido protegido, servicios de desarrollo ausentes o cambios de iOS pueden impedir capturas.

## Construcción

1. Ejecutar `scripts/Setup.ps1` para SDK y motor Android.
2. Con Python 3.13 x64 disponible, ejecutar `scripts/Setup-Ios.ps1`. Instala las versiones de `ios/requirements.lock` en un entorno local ignorado por Git, genera avisos de licencia y empaqueta el worker con PyInstaller.
3. Ejecutar `scripts/Build.ps1`. El worker y sus avisos se incluyen en el paquete verificado por SHA-256 del EXE.

No se descargan dependencias al arrancar. La primera ejecución del auxiliar puede tardar por la extracción y comprobación de Windows; el descubrimiento permanece en un proceso para no repetir esa extracción en cada sondeo. Android no espera al sondeo Apple.

## Seguridad

Comunicación privada por stdin/stdout, sin servidor HTTP/VNC ni puertos expuestos a la LAN. Se permite únicamente listar, observar, vincular y capturar un UDID validado. No hay interfaz de shell ni ejecución arbitraria. No se leen copias de seguridad, fotos, mensajes ni archivos del dispositivo. Las capturas se mantienen en memoria; no se registran en diagnósticos ni se guardan. Al perder conexión se retira la última imagen para no mostrar una pantalla antigua como actual. Al cerrar se termina únicamente el proceso auxiliar de BAV y sus descendientes.

## Fuentes y licencias

- [pymobiledevice3 11.55.0 (PyPI y código fuente)](https://pypi.org/project/pymobiledevice3/11.55.0/), GPL-3.0; puente `bav_ios.py` bajo GPL-3.0-or-later. Licencias incorporadas en `THIRD-PARTY-NOTICES.txt` y en el runtime distribuido.
- [API y túneles](https://github.com/doronz88/pymobiledevice3/blob/master/docs/guides/python-api.md).
- [Vídeo/control iOS 27+ del proyecto, aún no integrado](https://github.com/doronz88/pymobiledevice3/blob/master/docs/guides/screen-mirroring.md).
- [libimobiledevice / idevicescreenshot](https://github.com/libimobiledevice/libimobiledevice/blob/master/tools/idevicescreenshot.c), revisado como alternativa. También necesita servicios de desarrollo para capturas. No se incorpora una segunda implementación nativa redundante ni DLL de procedencia no oficial.

Las pruebas automatizadas verifican selección por UDID, separación de identidades Android/iOS, modo lectura y restauración mixta. La validación de hardware se registra aparte y no implica compatibilidad con todas las versiones de iOS.
