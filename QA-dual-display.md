# Verificación de Android con varias pantallas — BAV 1.7.0

Equipo real: Anbernic RG DS por ADB, Android 14 / SDK 34. Android publica dos pantallas físicas de 640 × 480, IDs lógicos 0 y 2. No se incluye el número de serie en este informe.

## Comprobado

- Detección y apertura de las dos pantallas del mismo dispositivo como visores diferentes.
- Vídeo simultáneo en mosaico horizontal y vertical, integrado dentro de BAV; sin ventana flotante visible en las capturas de apertura y estado estable.
- Toque en pantalla 2: abrir el cajón de aplicaciones. Atrás del panel 2 lo cierra y deja intacta la pantalla 0.
- Toque en pantalla 0 después de cambiar de pestaña: alternar la presentación de archivos entre lista y cuadrícula; se devuelve a su presentación original.
- Cambio entre pestañas 0 y 2 sin duplicar ni intercambiar sus imágenes.
- Arrastre del separador vertical, vuelta desde pestañas y conservación de la proporción elegida.
- Cierre de BAV y apertura del EXE One File final: restauración automática de ambos visores y del reparto de altura.
- Compilación final con 93 comprobaciones automáticas satisfactorias: IDs no consecutivos, independencia de identidad y tamaños, argumentos de captura y navegación, JSON antiguo, duplicados y navegación heredada segura.

## Alcance

No se midió una tasa sostenida de fotogramas ni se probó un emulador de doble pantalla durante una partida. No se comprobó una desconexión física del cable en esta sesión. Las pantallas virtuales que publique Android también pueden aparecer y desaparecer; BAV no las crea. Encendido, bloqueo y portapapeles pueden ser globales al dispositivo. La identificación sigue el ID lógico publicado por Android, sin inferir la posición física superior/inferior.

Binario entregado: `F:\Beat Docs\Proyectos-EXE-APK\BAV.exe` (One File).
SHA-256: `3937AD0D89839D5CC99C738970E6C1417C73AC4474CFEEF01148575356A39423`.
