# Privacy policy

WinMedic collects no personal data and sends no telemetry. It has no accounts, no analytics and no crash reporting.

## What stays on your PC

WinMedic keeps its own files in `%LocalAppData%\WinMedic`: your settings, the history of changes it made (to undo them), the before/after measurements and `errors.log`, where errors are written without your user name in the paths. They never leave your PC. Delete that folder to remove them.

## Network connections

WinMedic only connects to the internet when you start something that needs it:

- **Network tests** in the diagnosis: ping, DNS lookups and a download test against `speed.cloudflare.com`.
- **DNS page**, when you press "Measure speed": a few lookups against the listed DNS services.
- **Programs page**: WinGet (Microsoft's package manager) contacts its sources to list, install and update programs.
- **Updates**: when WinMedic opens (you can turn this off in Settings) and when you press "Check for updates", one request to the GitHub releases API of this repository. If you press "Update", it downloads the installer from that release and checks its SHA-256 before running it.

None of these requests include information about you or your PC beyond what any connection reveals (your IP address).

## Contact

Questions: open an issue at https://github.com/bogdanturcu13/winmedic/issues.
