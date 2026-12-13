# Turn on hardware-accelerated GPU scheduling

The graphics card manages its own memory, which lowers latency in games. Needs a recent GPU driver.

**Español:** Activar la programación de GPU acelerada por hardware. La gráfica gestiona su propia memoria y baja la latencia en juegos. Necesita un driver de gráfica reciente.

- Id: `gaming.gpu-scheduling`
- Risk: 1 of 3
- Restart: reboot
- Documented by Microsoft: yes
- Minimum Windows build: 19041
- Source: <https://devblogs.microsoft.com/directx/hardware-accelerated-gpu-scheduling/>

## What it changes

- `HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers\HwSchMode` = `2` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers\HwSchMode`
