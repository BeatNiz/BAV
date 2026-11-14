# Verificación de BAV 1.5.0

Fecha: 2026-11-14.

- 73 comprobaciones automatizadas aprobadas, incluyendo identidad y argumentos iOS, separación de ADB, opciones de solo lectura y cancelación de reconexión.
- iPhone real con iOS 27.2 detectado por USB y ya vinculado; no se cambió su confianza ni permisos.
- Captura DVT validada tanto desde Python como desde el auxiliar empaquetado con PyInstaller. Se corrigió la inclusión de la DLL de la dependencia de túnel y los metadatos de paquetes.
- EXE One File: imagen del iPhone y del Samsung simultáneamente en mosaico, cambio a pestaña iPhone y a pestaña Android, vuelta a mosaico y arrastre del separador comprobados visualmente.
- Reinicio de BAV: ambos recuadros se restauran con sus opciones; iPhone se mantiene en modo lectura.
- Interrupción del auxiliar iOS de captura: se retiró la imagen obsoleta y se recuperó automáticamente, manteniendo Android conectado. No se hizo una desconexión física del cable en esta prueba.
- Cierre normal de BAV: se comprobó la terminación de sus procesos auxiliares iOS.

Límites: no se certifican otras versiones/dispositivos iOS. No se probó una vinculación nueva, porque el equipo ya estaba vinculado. No se integra control táctil, teclado, audio, portapapeles ni vídeo continuo iOS; el visor usa capturas periódicas. La integración no se presenta como sustituto completo del control Android.
