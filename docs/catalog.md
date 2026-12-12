# Catalog format

The catalog is plain JSON so it can be reviewed in a pull request and validated without extra tools. Comments (`//`) and trailing commas are allowed.

## Tweaks: `catalog/tweaks/<id>.json`

```json
{
  "id": "privacy.advertising-id",
  "title":       { "en": "Turn off the advertising ID", "es": "Desactivar el ID de publicidad" },
  "description": { "en": "…", "es": "…" },
  "module": "privacy",
  "risk": 1,
  "source": "https://learn.microsoft.com/…",
  "documented": true,
  "requires": { "minBuild": 10240, "admin": false },
  "detect": [
    { "hive": "HKCU", "path": "Software\\Microsoft\\Windows\\CurrentVersion\\AdvertisingInfo", "name": "Enabled", "equals": 0 }
  ],
  "apply": [
    { "type": "registry.set", "hive": "HKCU", "path": "Software\\Microsoft\\Windows\\CurrentVersion\\AdvertisingInfo",
      "name": "Enabled", "kind": "dword", "value": 0 }
  ],
  "defaults": [
    { "type": "registry.set", "hive": "HKCU", "path": "Software\\Microsoft\\Windows\\CurrentVersion\\AdvertisingInfo",
      "name": "Enabled", "kind": "dword", "value": 1 }
  ],
  "recommended": true,
  "restart": "none"
}
```

| Field | Rules |
| --- | --- |
| `id` | `module.name`, lowercase; the file name must be `<id>.json` |
| `module` | privacy, debloat, ai, search, start, explorer, power, storage, network, performance, gaming, startup, update |
| `risk` | 0–3 (see CONTRIBUTING.md). Risk 2 and 3 appear under **Advanced** in the app |
| `recommended` | part of the "Select recommended" preset; only allowed for risk 0–1 |
| `restart` | `none`, `explorer`, `signout` or `reboot`: what has to restart before the change shows |
| `source` | https URL where the setting is documented |
| `documented` | `false` for community-known values without official documentation |
| `requires.admin` | must be `true` if anything touches `HKLM`, a service or uses `run` |
| `requires.minBuild` | the tweak is hidden on older Windows builds |
| `detect` | all conditions true = applied; some = partial; none = not applied. Types: registry (default; `hive`, `path`, `name`, `equals`), `service` (`name` and the start type in `equals`; a missing service counts as applied and hides the tweak), `appx` (`name` of the package, `equals: "absent"`) |
| `apply` | `registry.set` (`kind`: dword, qword, string; name `(default)` is the key's default value), `registry.delete`, `registry.deletekey` (only `HKCU\Software\Classes\CLSID\{…}`), `service.start` (`name`, `value` 2 automatic, 3 manual, 4 disabled; never creates a service), `appx.remove` (exact package `name`, current user only) or `run` (`command`: powercfg or fsutil, plus `args`) |
| `undo` | `snapshot`: previous values are saved and restored; `defaults` is then required and holds the Windows default, used when the setting was changed outside WinMedic. `actions`: `undoActions` are run. `store`: app removals; `storeQuery` is what to search for in the Microsoft Store to reinstall |

### How applying works

The app and `winmedic-cli tweaks apply` create a restore point first (if that fails, nothing changes unless the user chooses to continue), then revert and apply the chosen tweaks one by one, and record every change with its snapshot in `%LocalAppData%\WinMedic\history.json`. "Undo last changes" and `winmedic-cli tweaks undo` put the last batch back. A tweak that fails does not stop the others; its error is shown.

## Cleaners: `catalog/cleaners/*.json`

An array of known locations that take space:

```json
{
  "id": "nvidia-shader-cache",
  "name": { "en": "NVIDIA shader cache", "es": "Caché de shaders de NVIDIA" },
  "category": "Cache",
  "paths": ["%LOCALAPPDATA%\\NVIDIA\\DXCache"],
  "regenerates": true,
  "deletable": true,
  "notes": { "en": "…", "es": "…" }
}
```

Categories: `Cache`, `Temp`, `Download`, `VirtualDisk`, `System`, `UserData`.
`deletable` is only allowed for regenerable caches, temp files and downloads, never for virtual disks, system files or user data.
