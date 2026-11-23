---
name: release-candidate
description: Cut a pre-release release candidate (vX.Y.Z-rc.N) of RomM Client from main after checking the release notes and known issues. Use only when the user explicitly asks for a release candidate. Never cuts the final release.
---

# release-candidate

Releasing is public and hard to undo. Do nothing here unless the user asked for a release candidate in this conversation, and
confirm the exact tag with them before creating it.

## 1. Check first

- `git fetch origin` and confirm `main` is what should ship: all intended pull requests are merged, and CI on `main` is green
  (`gh run list --repo stevejackson80/RomM-Client --branch main --limit 5`).
- Work from an up-to-date `main`. Never commit or push to `main`.
- Find the next tag: `gh release list --repo stevejackson80/RomM-Client --limit 10`. For a new version the first candidate is
  `vX.Y.Z-rc.1`; otherwise increment `N`. Check the tag does not exist.
- Read `docs/RELEASE-NOTES-<version>.md` and `docs/TODO.md`. Report anything stale: new platforms or emulators missing from the
  notes, known issues that are fixed or missing. Do not edit them on `main`; if they need changes, they go on a `docs/…` branch
  and a pull request first (use `open-pr`).
- Run the `qa` skill on `main`. Report any failure; do not release over one without the owner saying so.

## 2. Confirm

Tell the user the tag, the commit it will target, the notes status, and the `qa` result. Wait for a clear yes.

## 3. Create it

Always a pre-release:

```powershell
gh release create vX.Y.Z-rc.N --repo stevejackson80/RomM-Client --target main --title "RomM Client vX.Y.Z-rc.N" --prerelease --generate-notes
```

## 4. Report

Link the release, say it is a pre-release with generated notes, and say what was not checked (the installer on a clean machine,
the Linux AppImage, a real emulator run). Do not watch or poll the release workflow; say it runs on the owner's self-hosted
runners and can be re-run if the Linux job runs out of `/tmp` space.

## Never

- The final (non-pre-release) release, or any release the user did not ask for. The final one uses the hand-written
  `docs/RELEASE-NOTES-<version>.md` with `--notes-file`, and only when the owner says it is stable.
- Force-pushing or moving an existing tag.
