# Turn off online speech recognition

Your voice is not sent to Microsoft. Online dictation stops working.

**Español:** Desactivar el reconocimiento de voz en línea. Tu voz no se envía a Microsoft. El dictado en línea deja de funcionar.

- Id: `privacy.online-speech`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services>

## What it changes

- `HKCU\Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy\HasAccepted` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- `HKCU\Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy\HasAccepted` = `1` (dword)
