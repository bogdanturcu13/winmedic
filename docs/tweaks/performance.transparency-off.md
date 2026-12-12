# Turn off transparency effects

Menus and the taskbar become solid; a little lighter on the GPU.

**Español:** Desactivar las transparencias. Menús y barra de tareas opacos; algo menos de carga para la gráfica.

- Id: `performance.transparency-off`
- Risk: 1 of 3
- Restart: explorer
- Documented by Microsoft: no
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-systemparametersinfow>

## What it changes

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\EnableTransparency` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\EnableTransparency` = `1` (dword)
