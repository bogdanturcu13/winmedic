# No Sticky Keys prompt when pressing Shift five times

The Sticky Keys window stops appearing in the middle of a game. Sticky Keys still work from Settings.

**Español:** Sin aviso de teclas especiales al pulsar Mayús cinco veces. La ventana de teclas especiales deja de aparecer en mitad de una partida. Siguen disponibles desde Configuración.

- Id: `gaming.sticky-keys-off`
- Risk: 1 of 3
- Restart: signout
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/win32/api/winuser/ns-winuser-stickykeys>

## What it changes

- `HKCU\Control Panel\Accessibility\StickyKeys\Flags` = `506` (string)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- `HKCU\Control Panel\Accessibility\StickyKeys\Flags` = `510` (string)
