<img src="docs/logo.png" alt="" width="96" align="left" />

# WinMedic

WinMedic diagnoses your PC and network first, explains what it finds, ranks the few changes that matter, and applies the Windows settings you choose with a restore point and a tested undo.

> Status: **1.0.** Everything that changes the PC shows what it will do first and asks before it does it. Every Windows setting it applies can be undone, also when you uninstall it. What changed in each version is in the [changelog](CHANGELOG.md), and what the app must do is in the [specification](SPEC.md) (in Spanish).

[Español](README.es.md)

## Why another tool?

Popular debloaters flip dozens of switches. Independent tests in 2026 found that debloating saves some idle RAM but barely changes FPS or boot time, and that some aggressive tweaks break things (updates that can no longer be uninstalled, Smart App Control blocking developer tools, sign-in failures). WinMedic takes the opposite approach:

1. **Diagnose first.** Hardware, storage, drivers, startup programs, Wi-Fi, latency, DNS and bufferbloat.
2. **Separate facts from guesses.** Every finding is *confirmed* or *suspected*.
3. **Rank recommendations.** The top 5, each with impact, risk, reversibility and how to measure the result.
4. **Only catalog actions.** Every tweak is a reviewed JSON file with its source, detection, change and undo. No free-form commands, ever.

## Download

From [Releases](https://github.com/bogdanturcu13/winmedic/releases/latest):

- **`WinMedic-Setup-x64.exe`**: the installer. Double-click and it appears in the Start menu; uninstall it from Settings > Apps, where it asks whether to put your settings back. It asks for administrator rights, because it installs in Program Files, where other programs cannot change it.
- **`WinMedic-portable-x64.exe`**: the app in a single file, nothing to install.

.NET does not need to be installed. Releases are not signed, so Windows may show "Windows protected your PC" the first time: click "More info" and "Run anyway". You can check the file against `SHA256SUMS.txt`.

Code signing: free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org) (application in progress; see the [code signing policy](CODE_SIGNING.md)). WinMedic collects no data: see the [privacy policy](PRIVACY.md).

## Quick start

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download) on Windows 10/11.

```powershell
git clone https://github.com/bogdanturcu13/winmedic.git WinMedic
cd WinMedic
dotnet run --project src/WinMedic.App          # desktop app
dotnet run --project src/WinMedic.Cli -- diagnose --plan-mbps 600 --md report.md   # command line
```

The desktop app follows your Windows light/dark mode and accent colour, and zooms with Ctrl + and Ctrl −. Its pages:

| Page | What it does |
| --- | --- |
| **Diagnosis** | Checks the PC by itself when the app opens and shows only what is worth fixing, each with a button, plus "Fix everything". Also the state of Windows protections |
| **Optimization** | 100 settings for privacy, ads, AI, Edge, File Explorer, performance, gaming and personalization, and six profiles. Warns when Windows undoes one after an update and puts it back in one click |
| **Games** | Finds Steam and Epic games, puts each on the dedicated graphics card and sets Windows up for gaming in one click |
| **Programs** | Uninstall several programs in a queue, update and install with WinGet, and choose what starts with Windows |
| **Storage** | Disk analysis with a block map, and cleanup with a file-by-file preview; empties the Recycle Bin |
| **Maintenance** | Explained Windows repairs (network, Windows Update, SFC, DISM, TRIM…) and encrypted DNS |
| **Changes** | Everything WinMedic changed with its value before and after, and undo for each change |

For SSD temperature and system settings, use **Restart as administrator** in the app, or run the terminal as administrator.

### Command line

| Command | What it does |
| --- | --- |
| `winmedic-cli diagnose [--plan-mbps N] [--quick] [--no-network] [--md file] [--json file]` | Full read-only diagnosis with ranked recommendations |
| `winmedic-cli disk [PATH] [--depth 3] [--top 20]` | What fills a drive, by folder, plus large files and known caches |
| `winmedic-cli cleaners` | Size of known caches, temp files and package caches, and what is safe to delete |
| `winmedic-cli tweaks list \| status \| plan [ids…]` | Catalog tweaks, their current state, and a dry run of the change |
| `winmedic-cli tweaks apply <ids… \| recommended>`, `revert <ids…>`, `undo`, `undo-all` | Apply or revert with a restore point first (administrator terminal); `undo` puts the last batch back and `undo-all` everything WinMedic changed |
| `winmedic-cli catalog validate [dir]` | Validate the catalog (used by CI) |
| `winmedic-cli clean [--yes]` | Shows what would be deleted; deletes it with `--yes` |
| `winmedic-cli catalog docs [OUT]` | One public page per setting ([docs/tweaks](docs/tweaks/README.md)) |
| `winmedic-cli selftest --ci` | Applies and reverts every registry setting on a disposable test machine |

Add `--lang es` or `--lang en` to force the language (default: your Windows language).

## What it checks

- **Storage:** free space per drive, disk health, SSD wear and temperature, TRIM, hibernation file, folder sizes, known caches (NVIDIA/AMD/DirectX shaders, pip, npm, uv, NuGet, Docker/WSL disks, and more).
- **Memory:** single vs dual channel, configured vs rated speed (XMP/EXPO).
- **Power:** power plan, running on battery.
- **Startup and devices:** startup programs, devices with errors (ignoring ones that are just disabled), old drivers.
- **Network:** adapters, Wi-Fi link rate, signal (RSSI), band and channel, packet loss and jitter, DNS speed against 1.1.1.1/8.8.8.8/9.9.9.9, download speed and latency under load (bufferbloat), and whether Wi-Fi caps your plan.

## Performance

- **Disk analysis.** When run as administrator on an NTFS drive, WinMedic reads the volume's master file table directly instead of opening every folder. On a full system drive this takes seconds rather than minutes. Otherwise it walks folders in parallel without allocating per file. Both engines give the same totals; the tests check them against the original sequential scanner and against a real NTFS image. `winmedic-cli disk --engine walk|mft` forces one engine.
- **Diagnosis.** The hardware checks run in parallel with each other and with the network tests, and the DNS servers are timed at the same time as the pings. The network tests still last as long as before (30 pings per target, 12 s of download), because shortening them would change the results.
- **Cleaners.** All locations are measured in parallel.

## Design principles

- **Zero dependencies** in the core: only the .NET base library. Easier to audit, smaller supply-chain risk.
- **Zero telemetry.** The only network traffic is what you ask for: network tests, WinGet, and the update check when the app opens (can be turned off in Settings).
- **Read-only by default**, dry run before any change, restore point before every batch, undo per change.
- **No kernel drivers.** (The WinRing0 driver used by many monitoring tools is flagged as vulnerable by Microsoft Defender.)
- **Pinned releases** with SHA-256 hashes and build provenance, signed once SignPath approves the project. Never `irm | iex` to "latest".
- **What it does not do, on purpose:** registry cleaning, turning off Defender or Windows Update, disabling services without measuring, memory "boosters", scary issue counts or paid features.

## Roadmap

| Version | Scope |
| --- | --- |
| 0.1 | Desktop app and CLI: read-only diagnosis, disk map, cleaners report, tweak catalog with dry run ✅ |
| 0.2 | 80 Windows settings with check boxes, Essentials/Advanced, recommended preset, apply with restore point, change history and undo; preinstalled app removal ✅ |
| 0.3–0.7 | Home page and first steps, profiles with import/export, drift guard after Windows updates, change history with before/after values, startup programs, real cleanup with preview and weekly schedule, ten repairs, Windows Update and DNS options, WinGet install/update/uninstall, security check, before/after measurements, disk block map and duplicates, 99 settings, zoom ✅ |
| 0.8–0.12 | Automatic PC check with "Fix everything", Games page, fewer and simpler pages, self-update, themes, faster diagnosis, program logos ✅ |
| 1.0 | Undo everything when uninstalling, install in Program Files, error log, tests that install, update and uninstall on a real Windows ✅ |
| Later | Code signing (SignPath), winget and Microsoft Store packages |

## Project layout

```text
src/WinMedic.Core      models, rules, tweak catalog and engine, storage and network probes, reports (cross-platform)
src/WinMedic.Windows   Windows collectors: WMI (via COM), WLAN API, registry
src/WinMedic.Presentation  view models of the desktop app (no WPF dependency, tested on any OS)
src/WinMedic.App       desktop app: WPF with the built-in Fluent theme (Windows only)
src/WinMedic.Cli       the `winmedic-cli` command
tests/WinMedic.Tests   dependency-free test runner (dotnet run --project tests/WinMedic.Tests)
catalog/tweaks         one JSON file per tweak
catalog/cleaners       known locations that take space
catalog/profiles       ready-made selections of tweaks
catalog/apps           programs the Programs page installs with WinGet
packaging/winget       winget manifest templates, filled in by the release workflow
docs/                  catalog schema and contributor docs
```

## Contributing

New tweaks and cleaners are the easiest way to help. Read [CONTRIBUTING.md](CONTRIBUTING.md) and [docs/catalog.md](docs/catalog.md): every tweak needs a source, a detection rule, an undo, Spanish and English text, and must pass `winmedic-cli catalog validate` and the tests.

## License

[MIT](LICENSE)

The logos of the catalog apps are trademarks of their owners and only identify each app ([sources](src/WinMedic.App/Assets/apps/README.md)).
