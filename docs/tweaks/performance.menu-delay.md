# Faster menus

Submenus open after 0.1 s instead of 0.4 s.

**Español:** Menús más rápidos. Los submenús se abren a los 0,1 s en vez de a los 0,4 s.

- Id: `performance.menu-delay`
- Risk: 1 of 3
- Restart: signout
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-systemparametersinfow>

## What it changes

- `HKCU\Control Panel\Desktop\MenuShowDelay` = `100` (string)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- `HKCU\Control Panel\Desktop\MenuShowDelay` = `400` (string)
