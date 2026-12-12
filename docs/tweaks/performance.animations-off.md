# Turn off window animations

Windows open and minimise instantly.

**Español:** Desactivar las animaciones de ventanas. Las ventanas se abren y minimizan al instante.

- Id: `performance.animations-off`
- Risk: 1 of 3
- Restart: signout
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-systemparametersinfow>

## What it changes

- `HKCU\Control Panel\Desktop\WindowMetrics\MinAnimate` = `0` (string)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- `HKCU\Control Panel\Desktop\WindowMetrics\MinAnimate` = `1` (string)
