# Remove Microsoft Teams (personal)

The free Teams. Teams for work or school is a separate app.

**Español:** Quitar Microsoft Teams (personal). El Teams gratuito. Teams del trabajo o clase es otra app.

- Id: `debloat.teams-personal`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/powershell/module/appx/remove-appxpackage>

## What it changes

- Uninstall the app `MSTeams` for the current user
- Uninstall the app `MicrosoftTeams` for the current user

## How to undo it

Reinstall it from the Microsoft Store (search for "Microsoft Teams").
