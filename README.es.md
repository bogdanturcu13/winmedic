<img src="docs/logo.png" alt="" width="96" align="left" />

# WinMedic

**Un técnico de Windows, no un panel de interruptores.** WinMedic diagnostica primero tu PC y tu red, explica lo que encuentra, ordena los pocos cambios que importan y aplica los ajustes de Windows que elijas con punto de restauración y un deshacer probado.

> Estado: **0.7.** Todo lo que cambia el PC enseña antes qué va a hacer, pide confirmación y se puede deshacer. Pendiente para la 1.0: la firma de código y la publicación en winget y Microsoft Store.

[English](README.md)

## Descargar

En [Releases](https://github.com/bogdanturcu13/winmedic/releases/latest):

- **`WinMedic-Setup-x64.exe`**: el instalador. Doble clic y aparece en el menú Inicio; se desinstala desde Configuración > Aplicaciones. No pide permisos de administrador para instalarse.
- **`WinMedic-portable-x64.exe`**: la app en un solo archivo, sin instalar nada.

No hace falta tener .NET instalado. Hasta que las versiones estén firmadas, Windows puede mostrar «Windows protegió su PC» la primera vez: pulsa «Más información» y «Ejecutar de todas formas». Puedes comprobar el archivo con `SHA256SUMS.txt`.

Firma de código: free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org) (solicitud en curso; ver la [política de firma](CODE_SIGNING.md)). WinMedic no recoge ningún dato: ver la [política de privacidad](PRIVACY.md).

## Uso rápido

Necesitas el [SDK de .NET 10](https://dotnet.microsoft.com/download) en Windows 10/11.

```powershell
cd WinMedic
dotnet run --project src/WinMedic.App          # aplicación de escritorio
dotnet run --project src/WinMedic.Cli -- diagnose --plan-mbps 600 --md informe.md   # línea de comandos
```

La aplicación sigue el modo claro u oscuro y el color de acento de tu Windows, y se amplía con Ctrl + y Ctrl −. Sus páginas:

| Página | Qué hace |
| --- | --- |
| **Inicio** | El estado del PC en cinco líneas, primeros pasos con perfiles y la comparación antes/después de tus cambios |
| **Diagnóstico** | Hardware, disco, drivers, red y wifi, con las recomendaciones ordenadas por impacto |
| **Optimización** | 99 ajustes de privacidad, anuncios, IA, Edge, Explorador, rendimiento y juegos, apps preinstaladas y seis perfiles. Avisa si Windows deshace alguno tras una actualización y lo repone con un clic |
| **Programas** | Instala y actualiza con WinGet, desinstala buscando restos en modo seguro y decide qué se abre al iniciar Windows |
| **Limpieza** | Vista previa archivo por archivo, borra solo lo marcado y limpieza semanal opcional |
| **Disco** | Mapa de bloques, lista de carpetas, archivos grandes repetidos y exportación a CSV |
| **Mantenimiento** | Diez reparaciones de Windows explicadas (red, Windows Update, SFC, DISM…), retrasos y pausa de Windows Update y cambio de DNS con cifrado |
| **Seguridad** | Antivirus, firewall, arranque seguro, integridad de memoria, cifrado y actualizaciones, con enlace a cada ajuste |
| **Cambios** | Todo lo que ha cambiado WinMedic con el valor de antes y el de después, y deshacer cambio a cambio |

Para leer la temperatura del SSD y cambiar ajustes del sistema, usa **Reiniciar como administrador** dentro de la app.

### Línea de comandos

| Comando | Qué hace |
| --- | --- |
| `winmedic-cli diagnose [--plan-mbps N] [--quick] [--no-network] [--md archivo] [--json archivo]` | Diagnóstico completo de solo lectura con recomendaciones ordenadas |
| `winmedic-cli disk [RUTA] [--depth 3] [--top 20]` | Qué llena una unidad, por carpetas, con archivos grandes y cachés conocidas |
| `winmedic-cli cleaners` | Tamaño de cachés, temporales y cachés de paquetes, y qué se puede borrar sin riesgo |
| `winmedic-cli tweaks list \| status \| plan [ids…]` | Tweaks del catálogo, su estado actual y una simulación del cambio |
| `winmedic-cli tweaks apply <ids… \| recommended>` · `revert <ids…>` · `undo` | Aplica o revierte con punto de restauración antes (terminal de administrador); `undo` deshace el último lote |
| `winmedic-cli clean [--yes]` | Enseña qué se borraría; con `--yes` lo borra |
| `winmedic-cli catalog validate [carpeta]` · `catalog docs [salida]` | Valida el catálogo (lo usa la CI) y genera la ficha pública de cada ajuste ([docs/tweaks](docs/tweaks/README.md)) |
| `winmedic-cli selftest --ci` | Aplica y revierte cada ajuste de registro en una máquina de pruebas desechable |

`--lang es` o `--lang en` fuerzan el idioma (por defecto, el de Windows).

## Rendimiento

- **Análisis de disco.** Como administrador y en una unidad NTFS, WinMedic lee directamente la tabla maestra de archivos del volumen en vez de abrir carpeta por carpeta: segundos en lugar de minutos en un disco de sistema lleno. Si no, recorre las carpetas en paralelo sin reservar memoria por archivo. Los dos motores dan los mismos totales, y los tests los comparan con el escáner secuencial original y con una imagen NTFS real. `winmedic-cli disk --engine walk|mft` fuerza uno de los dos.
- **Diagnóstico.** Las comprobaciones de hardware se hacen en paralelo entre sí y con las de red, y los servidores DNS se miden a la vez que los pings. Las pruebas de red duran lo mismo que antes (30 pings por destino, 12 s de descarga), porque acortarlas cambiaría los resultados.
- **Limpiadores.** Todas las ubicaciones se miden en paralelo.

## Principios

- **Cero dependencias** en el núcleo y **cero telemetría**.
- **Solo lectura por defecto**, simulación antes de cualquier cambio, punto de restauración antes de cada lote y deshacer por cambio.
- **Solo acciones del catálogo:** cada tweak es un JSON revisado con su fuente, detección, cambio y deshacer.
- **Sin drivers de kernel** y versiones con suma SHA-256 y procedencia verificable (firma de código en cuanto la apruebe SignPath).
- **Lo que no hace, a propósito:** limpiar el registro, desactivar Defender o Windows Update, desactivar servicios sin medir, «acelerar» la memoria, puntuaciones alarmistas o funciones de pago.

## Contribuir

Lee [CONTRIBUTING.md](CONTRIBUTING.md) y [docs/catalog.md](docs/catalog.md). Licencia [MIT](LICENSE).
