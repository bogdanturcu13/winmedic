# Turn off shopping in Edge

No price comparisons, coupons or cashback pop-ups while you browse. Edge then says it is managed by your organization.

**Español:** Desactivar las compras en Edge. Sin comparadores de precios, cupones ni avisos de reembolso mientras navegas. Edge indicará que lo administra tu organización.

- Id: `edge.shopping-off`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/deployedge/microsoft-edge-policies>

## What it changes

- `HKLM\Software\Policies\Microsoft\Edge\EdgeShoppingAssistantEnabled` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKLM\Software\Policies\Microsoft\Edge\EdgeShoppingAssistantEnabled`
