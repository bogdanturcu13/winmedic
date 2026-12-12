# Contributing

Thanks for helping! The easiest contributions are **new tweaks and cleaners**, and **new diagnosis rules**.

## Build and test

```powershell
dotnet build
dotnet run --project tests/WinMedic.Tests
dotnet run --project src/WinMedic.Cli -- catalog validate
```

The test runner has no dependencies and also runs on Linux (everything except the Windows collectors).

### NTFS test image

`tests/fixtures/ntfs-sample.img.gz` is a small NTFS volume used to test the MFT reader, and `ntfs-sample.expected.json` holds the totals that the normal folder scan gives for it. To rebuild both on Linux (needs `mkntfs` and `ntfs-3g`), run `tests/fixtures/make-ntfs-fixture.sh`. Any change to the scanners must keep `ScanEquivalenceTests` passing.

## Rules for tweaks

A tweak is merged only if:

1. **It has a source.** Prefer Microsoft documentation (Policy CSP, Group Policy, support articles). Community-only values set `"documented": false`.
2. **It is detectable.** `detect` must show whether it is applied, so the app never re-applies blindly.
3. **It is reversible.** Registry tweaks are undone from a snapshot; `run` actions need explicit `undoActions`.
4. **Its risk is honest.** 0 read-only · 1 reversible, no side effects · 2 reversible but changes behaviour · 3 hard to undo (expert mode only).
5. **It has English and Spanish text.**
6. **It does not weaken security.** No tweaks that turn off Defender, firewall, updates, UAC, SmartScreen or core isolation.
7. **It is not placebo.** No "RAM boosters", registry cleaners or network "gaming" tweaks without a measured effect.

See [docs/catalog.md](docs/catalog.md) for the schema.

## Rules for code

- No new NuGet dependencies in `WinMedic.Core` without discussion.
- Windows-only code goes in `WinMedic.Windows`, marked `[SupportedOSPlatform("windows")]`.
- New user-facing text goes in `Localization/Strings.cs` in both languages (a test checks this).
- Add a test for every new rule.

## Profiles, apps and repairs

- **Profiles** (`catalog/profiles/*.json`) list tweak ids. A profile only checks boxes; the user still reviews and applies. Never include risk 3 tweaks; the tests check every id exists.
- **Apps** (`catalog/apps/*.json`) are installed by exact WinGet id from the `winget` source. Add only programs with an official package, a one-line description in English and Spanish, and one of the existing categories.
- **Repairs** live in code (`src/WinMedic.Core/Maintenance/Repairs.cs`) because each one runs system programs. They may only use the programs in `RepairCatalog.AllowedPrograms`, never delete user data (Windows Update reset renames folders), and need `repair.<id>.title/description/when` text in both languages.
- After changing tweaks, regenerate the public pages with `winmedic-cli catalog docs docs/tweaks`.
