# Turn on Storage Sense

Windows deletes temporary files automatically when space runs low.

**Español:** Activar el Sensor de almacenamiento. Windows borra archivos temporales solo cuando falta espacio.

- Id: `storage.storage-sense`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: no
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/client-management/mdm/policy-csp-storage>

## What it changes

- `HKCU\Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy\01` = `1` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKCU\Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy\01`
