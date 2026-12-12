# High performance power plan

Steadier performance, more power use and heat. Undo returns to Balanced. May not exist on some laptops.

**Español:** Plan de energía Alto rendimiento. Rendimiento más constante, con más consumo y calor. Deshacer vuelve a Equilibrado. Puede no existir en algunos portátiles.

- Id: `power.high-performance`
- Risk: 2 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows-hardware/design/device-experiences/powercfg-command-line-options>

## What it changes

- Run `powercfg /setactive 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c`

## How to undo it

- Run `powercfg /setactive 381b4222-f694-41f0-9685-ff5bb260df2e`
