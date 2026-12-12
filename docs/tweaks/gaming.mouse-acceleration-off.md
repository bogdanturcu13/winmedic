# Turn off mouse acceleration

The pointer always moves the same distance; better aim in games.

**Español:** Desactivar la aceleración del ratón. El puntero se mueve siempre lo mismo; mejor puntería en juegos.

- Id: `gaming.mouse-acceleration-off`
- Risk: 1 of 3
- Restart: signout
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-systemparametersinfow>

## What it changes

- `HKCU\Control Panel\Mouse\MouseSpeed` = `0` (string)
- `HKCU\Control Panel\Mouse\MouseThreshold1` = `0` (string)
- `HKCU\Control Panel\Mouse\MouseThreshold2` = `0` (string)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- `HKCU\Control Panel\Mouse\MouseSpeed` = `1` (string)
- `HKCU\Control Panel\Mouse\MouseThreshold1` = `6` (string)
- `HKCU\Control Panel\Mouse\MouseThreshold2` = `10` (string)
