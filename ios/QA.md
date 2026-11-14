# Verificación de BAV 1.6.0

Fecha: 2026-11-14. iPhone real con iOS 27.2, USB ya autorizado; Samsung conectado simultáneamente. Sin cambios de confianza, permisos o configuración de seguridad.

- 81 comprobaciones .NET y 4 pruebas Python aprobadas. Incluyen solo lectura en el protocolo, límites de texto/coordenadas/HID, framing HEVC, interpolación de arrastres rápidos, mapeo con bandas y rotación, cancelación y restauración mixta.
- Vídeo HEVC probado desde código y desde el auxiliar PyInstaller, con decodificación PyAV incluida. El auxiliar final recibió 213 imágenes durante aproximadamente 12,5 segundos de observación de una pantalla mayormente estática; no es una garantía de frecuencia para todos los equipos. El límite de renderizado es 30 fps y el estado muestra la frecuencia efectiva.
- Toque en búsqueda, teclado físico, selección Ctrl+A, Inicio y pegado con «BAV prueba áéíóú ñ 123» comprobados visualmente.
- Deslizamiento horizontal desde el EXE final: cambio real de página de Inicio del iPhone. La prueba detectó movimientos de ratón agrupados en solo dos puntos; se corrigieron con interpolación acotada y temporización antes de levantar el contacto. Cabecera compacta verificada al estrechar el mosaico, sin barras nativas blancas.
- Botón Copiar y Ctrl+C: comparación exacta del texto recibido en Windows contra el texto de prueba. Botón Pegar y Ctrl+V: texto Unicode visible en el iPhone.
- Mosaico Android/iPhone, cambio a pestaña iPhone, a Android y vuelta a iPhone. Inicio de Android e Inicio de iPhone operan sobre su dispositivo tras alternar pestañas.
- Restauración de sesiones verificada para lectura e interacción. Una sesión antigua de lectura conserva los botones desactivados; se cerró y abrió explícitamente sin esa opción para probar control.
- Cierre normal del visor y del auxiliar: termina sin quedarse ejecutándose y solicita liberar la observación remota de Apple.

Límites: no se certifican otras versiones/modelos, multitáctil, audio, contenido protegido ni nuevas vinculaciones. La rotación se verifica en el mapeo automatizado; no se giró físicamente el teléfono en esta prueba. No se desconectó físicamente el USB. Las versiones iOS anteriores a 27 mantienen la ruta DVT de solo visualización.

## Histórico: BAV 1.5.0

Fecha: 2026-11-14.

- 73 comprobaciones automatizadas aprobadas, incluyendo identidad y argumentos iOS, separación de ADB, opciones de solo lectura y cancelación de reconexión.
- iPhone real con iOS 27.2 detectado por USB y ya vinculado; no se cambió su confianza ni permisos.
- Captura DVT validada tanto desde Python como desde el auxiliar empaquetado con PyInstaller. Se corrigió la inclusión de la DLL de la dependencia de túnel y los metadatos de paquetes.
- EXE One File: imagen del iPhone y del Samsung simultáneamente en mosaico, cambio a pestaña iPhone y a pestaña Android, vuelta a mosaico y arrastre del separador comprobados visualmente.
- Reinicio de BAV: ambos recuadros se restauran con sus opciones; iPhone se mantiene en modo lectura.
- Interrupción del auxiliar iOS de captura: se retiró la imagen obsoleta y se recuperó automáticamente, manteniendo Android conectado. No se hizo una desconexión física del cable en esta prueba.
- Cierre normal de BAV: se comprobó la terminación de sus procesos auxiliares iOS.

Límites: no se certifican otras versiones/dispositivos iOS. No se probó una vinculación nueva, porque el equipo ya estaba vinculado. No se integra control táctil, teclado, audio, portapapeles ni vídeo continuo iOS; el visor usa capturas periódicas. La integración no se presenta como sustituto completo del control Android.
