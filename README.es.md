<img src="docs/logo.png" alt="" width="96" align="left" />

# WinMedic

WinMedic diagnostica primero tu PC y tu red, explica lo que encuentra, ordena los pocos cambios que importan y aplica los ajustes de Windows que elijas con punto de restauración y un deshacer probado.

> Estado: **1.0.** Todo lo que cambia el PC enseña antes qué va a hacer y pide confirmación. Cada ajuste de Windows que aplica se puede deshacer, también al desinstalarla. Los cambios de cada versión están en el [registro de cambios](CHANGELOG.md) (en inglés), y lo que tiene que hacer la app, en la [especificación](SPEC.md).

[English](README.md)

## Descargar

En [Releases](https://github.com/bogdanturcu13/winmedic/releases/latest):

- **`WinMedic-Setup-x64.exe`**: el instalador. Doble clic y aparece en el menú Inicio; se desinstala desde Configuración > Aplicaciones, y ahí pregunta si quieres recuperar los ajustes de antes. Pide permisos de administrador porque se instala en Archivos de programa, donde otros programas no pueden modificarla.
- **`WinMedic-portable-x64.exe`**: la app en un solo archivo, sin instalar nada.

No hace falta tener .NET instalado. Las versiones no están firmadas, así que Windows puede mostrar «Windows protegió su PC» la primera vez: pulsa «Más información» y «Ejecutar de todas formas». Puedes comprobar el archivo con `SHA256SUMS.txt`.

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
| **Diagnóstico** | Revisa el PC solo al abrir la app y muestra únicamente lo que conviene arreglar, cada cosa con su botón, más «Arreglar todo». También el estado de las protecciones de Windows |
| **Optimización** | 100 ajustes de privacidad, anuncios, IA, Edge, Explorador, rendimiento, juegos y personalización, y seis perfiles. Avisa si Windows deshace alguno tras una actualización y lo repone con un clic |
| **Juegos** | Encuentra los juegos de Steam y Epic, pone cada uno en la gráfica dedicada y prepara Windows para jugar con un clic |
| **Programas** | Desinstala varios programas en cola, actualiza e instala con WinGet y decide qué se abre al iniciar Windows |
| **Almacenamiento** | Análisis de disco con mapa de bloques y limpieza con vista previa archivo por archivo; vacía la papelera |
| **Mantenimiento** | Reparaciones de Windows explicadas (red, Windows Update, SFC, DISM, TRIM…) y cambio de DNS con cifrado |
| **Cambios** | Todo lo que ha cambiado WinMedic con el valor de antes y el de después, y deshacer cambio a cambio |

Para leer la temperatura del SSD y cambiar ajustes del sistema, usa **Reiniciar como administrador** dentro de la app.

### Línea de comandos

| Comando | Qué hace |
| --- | --- |
| `winmedic-cli diagnose [--plan-mbps N] [--quick] [--no-network] [--md archivo] [--json archivo]` | Diagnóstico completo de solo lectura con recomendaciones ordenadas |
| `winmedic-cli disk [RUTA] [--depth 3] [--top 20]` | Qué llena una unidad, por carpetas, con archivos grandes y cachés conocidas |
| `winmedic-cli cleaners` | Tamaño de cachés, temporales y cachés de paquetes, y qué se puede borrar sin riesgo |
| `winmedic-cli tweaks list \| status \| plan [ids…]` | Tweaks del catálogo, su estado actual y una simulación del cambio |
| `winmedic-cli tweaks apply <ids… \| recommended>`, `revert <ids…>`, `undo`, `undo-all` | Aplica o revierte con punto de restauración antes (terminal de administrador); `undo` deshace el último lote y `undo-all` todo lo que ha cambiado WinMedic |
| `winmedic-cli clean [--yes]` | Enseña qué se borraría; con `--yes` lo borra |
| `winmedic-cli catalog validate [carpeta]`, `catalog docs [salida]` | Valida el catálogo (lo usa la CI) y genera la ficha pública de cada ajuste ([docs/tweaks](docs/tweaks/README.md)) |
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

Los logos de los programas del catálogo son marcas de sus dueños y solo sirven para identificarlos ([procedencia](src/WinMedic.App/Assets/apps/README.md)).
