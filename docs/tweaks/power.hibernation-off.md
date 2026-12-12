# Turn off hibernation

Deletes hiberfil.sys and frees about as much space as your RAM. Also turns off Fast Startup.

**Español:** Desactivar la hibernación. Borra hiberfil.sys y libera tanto espacio como RAM tienes, más o menos. También desactiva el inicio rápido.

- Id: `power.hibernation-off`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows-hardware/design/device-experiences/powercfg-command-line-options>

## What it changes

- Run `powercfg /hibernate off`

## How to undo it

- Run `powercfg /hibernate on`
