# Security policy

WinMedic reads system information and, from version 0.5, changes system settings with administrator rights. Security reports are taken seriously.

## Reporting a vulnerability

Please **do not open a public issue**. Use GitHub's private vulnerability reporting (Security tab → "Report a vulnerability") with:

- the affected version or commit,
- steps to reproduce,
- the impact you expect.

You should get an answer within 7 days. Fixes are released as a new pinned version with a changelog entry.

## Scope

In scope: the CLI and libraries in `src/`, the catalog in `catalog/`, the release workflow and published binaries.

Especially relevant:

- a catalog entry or code path that can run a command not on the allow-list,
- a way to make WinMedic write outside the registry keys and actions declared in the catalog,
- a tweak whose undo does not restore the previous state,
- tampering with release artifacts.

## Design safeguards

- Tweaks can only use `registry.set`, `registry.delete` and `run` with an allow-listed System32 tool (`powercfg`, `fsutil`).
- System tools are started by full path from System32, never from `PATH`.
- The installed app lives in Program Files, and its catalog is read from inside the `.exe`: programs without administrator rights cannot change what WinMedic applies when it runs as administrator.
- The change history is a file of the user. When undoing, only the values that each catalog setting changes are written, whatever that file says.
- An update is checked against its SHA-256 and kept locked until its installer starts.
- No kernel drivers are shipped.
- Releases are built by GitHub Actions from a tag, with SHA-256 checksums and build provenance attestations.
