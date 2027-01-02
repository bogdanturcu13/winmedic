# Code signing policy

Status: **not signed yet.** Releases are unsigned until the SignPath Foundation accepts the project; verify them with the published SHA-256 checksums and the GitHub build provenance attestation:

```powershell
Get-FileHash .\WinMedic-win-x64.zip -Algorithm SHA256
gh attestation verify .\WinMedic-win-x64.zip --repo bogdanturcu13/winmedic
```

Plan: apply to the [SignPath Foundation](https://signpath.org/) open-source program after the first public release. Once accepted:

- Windows release artifacts are built only by `.github/workflows/release.yml` from a tagged commit and signed through SignPath. The signing steps are already in the workflow and turn on when the repository has the variables `SIGNPATH_ORGANIZATION_ID`, `SIGNPATH_PROJECT_SLUG`, `SIGNPATH_POLICY_SLUG` and the secret `SIGNPATH_API_TOKEN`.
- Free code signing provided by SignPath.io, certificate by SignPath Foundation.

## Team roles

| Role | Who | Responsibilities |
| --- | --- | --- |
| Authors | Anyone | Open pull requests |
| Reviewers | Maintainers | Review every change before merge |
| Approvers | Project owner | Approve each signing request |

All maintainers use multi-factor authentication on GitHub (and SignPath once enrolled).

## Privacy

WinMedic sends no telemetry. The only network connections are the ones the user starts: ping and DNS tests, the download test against `speed.cloudflare.com`, WinGet when you install, update or look for updates, and the update check (the GitHub releases API) when you press it and when WinMedic opens, which you can turn off in Settings.
