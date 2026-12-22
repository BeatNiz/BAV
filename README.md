# BAV

## Mando de TV en Windows (1.8.0)

En un visor Android interactivo, pulsa **TV** para mostrar u ocultar las cuatro direcciones y **OK**. Usa Atrás e Inicio en la barra habitual. El mando se activa por panel y permanece oculto en solo lectura. Las ventanas independientes dejan que scrcpy calcule su tamaño inicial según la imagen.

Para TV Box o Fire TV con Android, el equipo debe aparecer previamente autorizado en ADB. BAV no establece conexiones de red nuevas. El firmware debe admitir captura y control. Las aplicaciones pueden limitar la navegación o proteger el vídeo. Los equipos sin ADB compatible quedan fuera de este flujo.

## Android con varias pantallas (1.7.0)

En **Dispositivos**, cada pantalla publicada por Android aparece como `Modelo · Pantalla ID`. Marca las que quieras y pulsa **Abrir**. Puedes verlas juntas en **Mosaico**, apilarlas en **Mosaico vertical** o alternarlas en **Pestañas**. Cada pantalla conserva su recuadro, proporciones, opciones y restauración de sesión por separado; la pantalla principal conserva la configuración de versiones anteriores.

Probado con **Anbernic RG DS, Android 14**, con las dos pantallas de 640 × 480 identificadas como **0 y 2**. Los IDs los asigna Android: no equivalen necesariamente a superior/inferior y también pueden aparecer pantallas virtuales de aplicaciones. BAV no crea pantallas adicionales. Actualizar USB fuerza una nueva consulta; normalmente se actualizan cada 15 segundos.

Vídeo, ratón, teclado y navegación se dirigen a la pantalla seleccionada. El control de pantallas secundarias requiere Android 10 o posterior y que el firmware permita inyectar eventos. El portapapeles, el encendido y el bloqueo pertenecen al dispositivo y pueden ser compartidos entre pantallas. Si una pantalla desaparece, su panel espera a que vuelva ese mismo ID; no sustituye silenciosamente otra pantalla. La captura de contenido protegido sigue limitada por Android. Máximo ocho visores en total.

## Compatibilidad iPhone / iPad (1.6.0)

En **iOS 27+**, vídeo HEVC continuo, clics y arrastres táctiles, teclado y texto con **Copiar/Pegar** o **Ctrl+C/V**, integrados en pestañas y mosaicos con Android. Conserva solo lectura si se eligió para la sesión. En versiones anteriores ofrece capturas periódicas sin control. Requiere controlador/servicio Apple y servicios de desarrollo compatibles. Mientras se transmite, el servicio Apple puede impedir usar cámara/micrófono; cierra el visor para liberarlos. Consulta [alcance, requisitos y compilación](ios/README.md).

Visor y controlador de dispositivos Android conectados por ADB, con interfaz Windows en español. C# / WinForms sobre .NET 10; scrcpy 5.0.1 para video e interacción. No requiere Android Studio.

## Ejecutar

El repositorio contiene el código fuente, sin compilados ni dependencias descargadas. Sigue la sección **Compilar** para generar **`dist/OneFile/BAV.exe`**. Este es el único archivo necesario para ejecutar BAV: contiene .NET, ADB, scrcpy y el auxiliar pymobiledevice3 con sus bibliotecas. No requiere instalación ni permisos de administrador.

1. Conecta tus Android y activa Depuración USB. Acepta la clave RSA del PC en cada teléfono.
2. La lista se obtiene de `adb devices -l` cada tres segundos. Marca uno o varios dispositivos en estado `device`.
3. Pulsa **Abrir**. Cambia entre **Pestañas** y **Mosaico** para interactuar con dos o más pantallas.
4. Haz clic en una imagen antes de escribir. Atrás, Inicio y Recientes se dirigen al número de serie del panel correspondiente.
5. Usa **Cerrar** en cada panel para liberar su sesión. Las pestañas ocultas mantienen el streaming; máximo ocho sesiones.

Las conexiones por red ya establecidas mediante `adb pair` / `adb connect` aparecen en la misma lista. La aplicación usa el servidor ADB **local en localhost:5037**. No habilita TCP/IP, no abre puertos de escucha externos y no guarda credenciales de red. Un servidor ADB configurado en otro puerto no está soportado en esta versión.

## Interfaz compacta y temas

- Oscuro es el tema predeterminado. El selector superior permite cambiar a Claro al instante; se aplica a controles, pestañas y diagnóstico. La imagen del Android conserva sus colores.
- Dispositivos muestra u oculta el panel lateral; este se oculta automáticamente al abrir sesiones para maximizar el área de video.
- En **Mosaico**, arrastra la separación entre pantallas para repartir sus anchos; con más de dos dispositivos también puedes ajustar la altura de las filas. **Mosaico vertical** apila las pantallas y permite repartir su altura, incluso con solo dos dispositivos. Un doble clic en el separador iguala sus dos lados. Las proporciones se conservan al redimensionar la ventana o cambiar a pestañas durante la sesión (para la misma cantidad de visores y distribución).
- En mosaico se oculta la barra de pestañas redundante. Los controles de cada pantalla usan símbolos con ayudas al pasar el cursor: ← Atrás, ⌂ Inicio, ▣ Recientes, ↗ Separar, × Cerrar.
- El tema elegido se guarda y se recupera al reiniciar. Oscuro es el predeterminado.

## One File y caché

BAV extrae su motor incorporado a `%LOCALAPPDATA%/BAV/runtime/<SHA256>`. La primera ejecución puede tardar más; las siguientes reutilizan la caché. El nombre de la carpeta depende del hash del paquete incorporado. El manifiesto local debe coincidir con el que está dentro del EXE, y todos los archivos se verifican antes de ejecutarse. La extracción se coordina entre instancias y se completa antes de publicar la carpeta definitiva. No se descargan dependencias al ejecutar.

.NET también puede extraer sus bibliotecas nativas a su caché habitual. One File significa **un archivo para distribuir**, no ejecución totalmente en memoria. Los archivos extraídos pueden permanecer al cerrar, pues el servidor ADB se comparte con otras herramientas. Para liberar la caché, cierra BAV y las herramientas ADB antes de eliminar únicamente su carpeta de caché.

## Compilar

Desde PowerShell, en este directorio:

```powershell
.\scripts\Setup.ps1
.\scripts\Setup-Ios.ps1  # Python 3.13 x64, entorno local de compilación
.\scripts\Build.ps1
```

Setup descarga el SDK .NET 10.0.403 y scrcpy 5.0.1 desde Microsoft/GitHub oficiales, verifica SHA-512 / SHA-256 fijados en el script y los extrae dentro del proyecto. No modifica PATH ni instala componentes a nivel de sistema. Requiere Internet y varios GB libres. Si tienes el SDK indicado, puedes usar `Setup.ps1 -SkipSdk`.

Build ejecuta pruebas y publica un EXE autónomo para **Windows x64** en `dist/OneFile`. Objetivo: Windows 10/11 de 64 bits en versiones compatibles con .NET 10. Windows 7/8, x86 y ARM64 nativo no están incluidos en esta compilación. El motor scrcpy requiere Android 5.0 o superior; algunos fabricantes exigen una opción adicional de depuración para permitir interacción. No se requiere root.

## Compatibilidad y recuperación

- Perfil Equilibrado: H.264, lado máximo 1600 px y 30 fps. Ligero: 1024/20. Detalle: 2400/60. La resolución real y la frecuencia dependen del dispositivo.
- El audio se desactiva para reducir requisitos y evitar mezclar varias fuentes.
- La integración usa ventanas Win32 de scrcpy. No es una API de integración garantizada por scrcpy; la compatibilidad depende de SDL, DPI y controlador gráfico. **Separar** mantiene la misma sesión en una ventana independiente; también puedes seleccionar ese modo antes de abrir.
- Los cambios de perfil, solo lectura y ventana independiente aplican a sesiones nuevas.
- Cuando el dispositivo desaparece de una consulta válida de ADB o Apple, BAV cierra sus visores y redistribuye el espacio. Al volver el equipo, recupera sus visores automáticamente.
- `unauthorized`: desbloquea el teléfono y acepta la clave RSA. `offline`: revisa cable, controlador USB y estado de ADB.
- No se instala un controlador USB automáticamente. Usa el del fabricante si Windows no reconoce el dispositivo.
- **Diagnóstico** muestra una instantánea de las últimas líneas en memoria. Ciérralo y ábrelo para actualizar; puedes seleccionar y copiar texto.
- La aplicación no ejecuta `adb kill-server`. No obstante, ADB puede reiniciar su servidor si el cliente y servidor instalados son incompatibles; conviene usar versiones consistentes con tus otras herramientas.
- Si el proceso de la aplicación se termina forzosamente desde el Administrador de tareas, podrían quedar procesos scrcpy. Ciérralos manualmente; el cierre normal sí los termina.

## Seguridad y privacidad

- Ejecutables de ubicación explícita; argumentos mediante `ProcessStartInfo.ArgumentList`, sin shell ni concatenación de comandos. Cada visor usa `--serial`; cada acción ADB usa `-s`.
- Cada sesión reserva un puerto efímero distinto y usa `--force-adb-forward`, evitando competir por el puerto predeterminado cuando arrancan varios dispositivos a la vez.
- Verificación SHA de las dependencias antes de habilitar los visores; no se usa un scrcpy encontrado arbitrariamente en PATH. Mantén el directorio protegido frente a escrituras de terceros.
- El manifiesto de caché se contrasta con una copia dentro del EXE. Un atacante capaz de reemplazar el propio EXE o ejecutar código bajo tu cuenta queda fuera de esta protección.
- Modo **Solo lectura** mediante `--no-control`, con botones de interacción deshabilitados.
- Portapapeles de texto sincronizado en sesiones interactivas; se puede desactivar con **Copiar y pegar texto (PC ↔ Android)** antes de abrir una sesión. En solo lectura permanece desactivado. **El pegado manual todavía puede enviar texto al Android**. No pegues secretos en equipos que no controles.
- Se desactiva la aceptación nativa de archivos arrastrados al detectar la ventana. No uses este mecanismo como frontera de seguridad: solo lectura es el modo apropiado para impedir interacción.
- No se graba video, no se instala un APK permanente, no se almacena diagnóstico en disco y no hay telemetría de esta aplicación. scrcpy transfiere temporalmente su servidor al dispositivo; ADB administra su clave habitual en el perfil de usuario.
- ADB otorga amplios permisos al PC autorizado. Usa dispositivos propios/autorizados, redes de confianza y revoca la autorización al terminar cuando sea necesario.
- El EXE generado no tiene firma Authenticode; para distribución pública, añade tu proceso de firma y revisión de dependencias.

## Código y pruebas

- `src/BAndroidVisor/Core.cs`: dispositivos, argumentos, integridad y ejecución con cancelación.
- `NativeWindow.cs`: integración y tamaño de ventanas Win32.
- `DeviceView.cs`: ciclo de vida de una sesión.
- `MainForm.cs`: lista ADB, pestañas, mosaico y diagnóstico.
- `tests/BAndroidVisor.Tests`: pruebas locales sin paquetes de terceros; analizador ADB, selección explícita, opciones de privacidad, integridad, timeout y cancelación.

Antes de distribuir, prueba con dos Android reales: teclado/touch en cada panel, cambio de pestañas, mosaico, rotación, monitores con DPI distinto, desconexión, cierre durante conexión y modo solo lectura. Las pruebas automatizadas de lógica no certifican hardware ni controladores.

## Fuentes

- Motor y requisitos: https://github.com/Genymobile/scrcpy
- Binarios y hashes de la versión: https://github.com/Genymobile/scrcpy/releases/tag/v5.0.1
- ADB: https://developer.android.com/tools/adb
- .NET: https://dotnet.microsoft.com/platform/support/policy/dotnet-core

### Tamaños por dispositivo (1.3.1)

El mosaico guarda las proporciones de ancho y alto por número de serie ADB en `%LOCALAPPDATA%\BAV\layout.json`. Se recuperan al reabrir sesiones, cambiar pestañas y reiniciar BAV, aunque cambie el orden de los dispositivos. Los tamaños se adaptan al espacio disponible; en una misma fila, los paneles comparten altura. Doble clic en el separador restablece el reparto por mitades. Las preferencias dañadas se ignoran.

Se corrigió el arranque de sesiones ocultas en pestañas: conservan su vínculo con la ventana principal durante la integración del motor.

### Despertar pantalla (1.3.2)

Cada visor incluye **☀ Despertar**: envía WAKEUP al dispositivo seleccionado y solicita a Android retirar el bloqueo sin credenciales. No apaga una pantalla ya encendida ni evita PIN o contraseña. Está deshabilitado en solo lectura. El clic izquierdo sobre el video sigue siendo un toque normal; scrcpy permite despertar con clic derecho cuando la pantalla está apagada.

El separador del mosaico mantiene una zona de arrastre de 8 píxeles y muestra una línea gris fina, sin resaltar en azul por el foco de los controles interiores.

Verificado con suspensión mediante KEYCODE_SLEEP: Samsung SM-A165M recupera la imagen con un clic en Despertar en pestañas. Lenovo TB336FU pasa a Awake desde el botón en mosaico, pero Android informa keyguard secure=true y mantiene la imagen protegida: requiere desbloqueo en el dispositivo. No se alteran las opciones de seguridad.

### Copiar y pegar texto (1.3.3)

Copia texto en Windows, haz clic en un campo editable del dispositivo y pulsa Ctrl+V. La opción **Copiar y pegar texto (PC ↔ Android)** viene activada para sesiones nuevas y sincroniza también el texto copiado desde Android hacia Windows. Para evitarlo, desmarca la opción antes de abrir la sesión y usa Alt+V para pegar manualmente. Solo se sincroniza texto; esto no transfiere archivos o imágenes.

### Sesiones y reconexión (1.4.0)

- BAV recuerda los visores abiertos, su orden, pestaña activa, modo de vista, tema, tamaño de ventana, calidad y opciones de cada dispositivo. La sesión se guarda localmente en `%LOCALAPPDATA%/BAV/session.json`; las proporciones de mosaico siguen en `layout.json`. No se guarda texto del portapapeles.
- Al iniciar, solo se abren recuadros de equipos detectados. Las sesiones ausentes esperan en segundo plano sin ocupar espacio. Una consulta fallida no confirma una desconexión. Si el equipo sigue en la lista y falla la imagen, BAV conserva el recuadro y reintenta. Los fallos de arranque usan esperas de 3, 6, 12, 24 y hasta 30 segundos. Cerrar un recuadro con × cancela los reintentos y lo elimina de la sesión guardada; cerrar BAV conserva los recuadros para el próximo inicio.
- Cada visor muestra conexión, falta de autorización, ADB offline, pantalla apagada o bloqueo. El estado de pantalla se consulta aproximadamente cada 9 segundos; si Android no lo informa, BAV lo indica sin deducirlo por una imagen negra. Un bloqueo protegido puede impedir ver el video y requiere desbloquear Android.
- **Pegar** envía el texto del portapapeles al campo que seleccionaste en ese Android. Funciona también con sincronización automática desactivada, usando el pegado Unicode de scrcpy. Está deshabilitado en solo lectura y sin conexión. No transmite texto por comandos ADB ni lo registra en diagnósticos. Si Windows no permite enfocar el visor, se muestra el error y no se envía el atajo.
- El destino de un pegado sigue dependiendo del campo activo en Android; BAV no puede confirmar que cualquier aplicación lo acepte. Los visores separados siguen siendo independientes después de reconectar.
