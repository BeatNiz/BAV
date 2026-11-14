# iPhone / iPad en BAV 1.6

Integración USB mediante **pymobiledevice3 11.55.0**, distribuida como proceso auxiliar dentro del One File. No requiere un Python instalado en el PC de destino. Windows sí necesita el servicio/controlador oficial Apple Mobile Device, instalado por el usuario.

## Alcance de esta versión

- Detección USB, nombre del equipo y estado de confianza. Los equipos sin confianza también se muestran.
- Botón Vincular: solicita el emparejamiento, que debe aceptarse físicamente en iOS. El sondeo nunca acepta ni solicita confianza automáticamente.
- iOS 27+: vídeo HEVC continuo por USB, decodificado por PyAV/FFmpeg, máximo 1600 px y hasta 30 imágenes renderizadas por segundo. La frecuencia efectiva depende del contenido, dispositivo y PC. Colas limitadas y sustitución de imágenes pendientes para evitar retraso acumulado.
- Clic/arrastre como un dedo; teclado físico HID al enfocar el visor, Inicio, Copiar y Pegar. Ctrl+C solicita copiar la selección y trae el portapapeles del iPhone; Ctrl+V envía texto de Windows al campo activo. Texto Unicode, máximo 64 KiB. No se lee automáticamente ninguno de los portapapeles. La disposición del teclado físico depende de iOS; para texto Unicode exacto usa Pegar.
- Solo lectura se respeta tanto en la interfaz como en el auxiliar. Las sesiones antiguas restauradas siguen en solo lectura: cierra el recuadro y ábrelo desmarcando esa opción para activar control.
- iOS anterior a 27: captura periódica DVT de solo visualización, máximo 1600 px e intervalo mínimo de 750 ms. No ofrece vídeo fluido ni entrada.
- Pestañas y mosaicos mixtos, proporciones por dispositivo, sesión restaurada y reconexión automática.
- Android mantiene scrcpy y sus controles. Calidad, sincronización automática de portapapeles y ventana externa siguen siendo opciones Android. No incluye audio ni gestos multitáctiles iOS.

El adaptador utiliza el transporte RTP/HEVC y los servicios HID/portapapeles de pymobiledevice3 **sin iniciar su servidor HTTP**. Las API internas están fijadas a 11.55.0; revisar `live_view.py` y probar hardware al actualizar la dependencia. Mientras se transmite, el servicio Apple puede bloquear cámara/micrófono. Cierra el visor para liberar la sesión. No abras otro cliente de mirroring externo sobre el mismo iPhone: el cierre del servicio Apple detiene sus streams de observación.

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

Comunicación privada por stdin/stdout, sin servidor HTTP/VNC ni puertos de control expuestos a la LAN. El auxiliar recibe un UDID validado y una lista cerrada de comandos, con límites de coordenadas, teclas, texto y colas. No hay shell ni ejecución arbitraria. No se leen copias de seguridad, fotos, mensajes ni archivos del dispositivo. Imágenes y texto permanecen en memoria, sin diagnósticos de contenido. El resultado de Copiar solo se acepta si el visor solicitante conserva el foco. Al ocultar/cambiar de visor se liberan contactos y teclas. Al desconectar se retira la imagen antigua. El cierre normal solicita liberar HID y la observación remota de Apple antes de terminar; si el auxiliar no responde se termina su árbol de procesos tras un plazo limitado.

## Fuentes y licencias

- [pymobiledevice3 11.55.0 (PyPI y código fuente)](https://pypi.org/project/pymobiledevice3/11.55.0/), GPL-3.0; puente `bav_ios.py` bajo GPL-3.0-or-later. Licencias incorporadas en `THIRD-PARTY-NOTICES.txt` y en el runtime distribuido.
- [API y túneles](https://github.com/doronz88/pymobiledevice3/blob/master/docs/guides/python-api.md).
- [Vídeo/control iOS 27+ del proyecto](https://github.com/doronz88/pymobiledevice3/blob/master/docs/guides/screen-mirroring.md).
- [libimobiledevice / idevicescreenshot](https://github.com/libimobiledevice/libimobiledevice/blob/master/tools/idevicescreenshot.c), revisado como alternativa. También necesita servicios de desarrollo para capturas. No se incorpora una segunda implementación nativa redundante ni DLL de procedencia no oficial.

Las pruebas automatizadas verifican selección por UDID, separación de identidades Android/iOS, modo lectura y restauración mixta. La validación de hardware se registra aparte y no implica compatibilidad con todas las versiones de iOS.
