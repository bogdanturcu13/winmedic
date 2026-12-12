# Show file extensions

See .exe or .pdf at the end of names; helps spot disguised files.

**Español:** Mostrar las extensiones de archivo. Ves .exe o .pdf al final del nombre; ayuda a detectar archivos disfrazados.

- Id: `explorer.show-file-extensions`
- Risk: 1 of 3
- Restart: explorer
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/client-management/mdm/policy-csp-fileexplorer>

## What it changes

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\HideFileExt` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\HideFileExt` = `1` (dword)
