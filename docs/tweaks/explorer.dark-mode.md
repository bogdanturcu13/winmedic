# Dark mode

Windows and the apps that follow it use dark colours.

**Español:** Modo oscuro. Windows y las apps que lo siguen usan colores oscuros.

- Id: `explorer.dark-mode`
- Risk: 1 of 3
- Restart: explorer
- Documented by Microsoft: no
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/apps/desktop/modernize/ui/apply-windows-themes>

## What it changes

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\AppsUseLightTheme` = `0` (dword)
- `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\SystemUsesLightTheme` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\AppsUseLightTheme` = `1` (dword)
- `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\SystemUsesLightTheme` = `1` (dword)
