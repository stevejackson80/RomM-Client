# Moving releases off RomM-Client-Releases

A plan. Steps 1 to 3 are done; 4 and 5 are not. `RomM-Client-Releases` exists because this repository was private. It is public now, so the app and the
website can read releases from here.

## What depended on the old repository

| What | Reads or writes |
|---|---|
| Installed apps (up to 1.0.2-rc.1) | `releases.json` on its `main` branch, and the GitHub API for it if that file cannot be read |
| The website's Download page (`ReleaseFeed.cs`) | The same file, and links to its releases page |
| `release.yml`, "Publish the release" | Copies each release to it, using the `RELEASES_TOKEN` secret |
| `update-list.yml` | Writes its `releases.json`, using the same secret |
| `README.md`, `docs/TEST-PLAN.md`, `docs/WEBSITE.md`, `docs/ROADMAP.md`, tests | Links and names |

## The idea that keeps it small

Up to 1.0.2-rc.1 the app takes each download address from the list and does not require it to be in any particular repository
(later versions require that release's own files in this repository). So the old repository
needs **only an up-to-date `releases.json`** whose addresses point at this repository's release files. Releases no longer need to be
copied there. One thing is given up: an installed app that cannot read that file asks GitHub's API for the old repository's releases,
and would be told it is up to date.

## Where the new list lives

A branch of its own, `release-list`, holding only `releases.json`:

`https://raw.githubusercontent.com/stevejackson80/RomM-Client/release-list/releases.json`

A plain file is kept because GitHub's API allows 60 requests an hour per address without a login. It is not on `main`, so that nothing
commits there outside a pull request.

## Steps

**Cut no release between merging step 1 and finishing step 4.** The website still builds its release-notes and "all releases" links
from the old repository, which gets no new releases.

1. **Workflows** (one pull request).
   - `update-list.yml` builds the list from this repository's releases and writes it to `release-list`, using the workflow's own token
     (`contents: write`).
   - It also writes the same file to the old repository, still using `RELEASES_TOKEN`.
   - **Only finished releases are listed: those with `SHA256SUMS.txt`.** Here a release is created before its installers are built, so
     without this a half-built or failed release could be offered. The old repository only ever received finished ones.
   - `release.yml` stops copying releases to the old repository.
   - The README's download link moves to this repository, since the old one gets no new releases from now on.
2. **Check by hand**, before any app depends on it: run *Update list*, then compare both files. 1.0.1 and 1.0.2-rc.1 are already in both
   repositories with the same file names. Download one file from each new address without being signed in.
3. **App and website** (a second pull request, written): `UpdateService.ReleasesRepo` and `ReleaseFeed.Repository` become
   `stevejackson80/RomM-Client`, the list address uses `release-list`, and the links and tests follow. The app also skips a release without `SHA256SUMS.txt`, with a test: its API fallback
   lists unfinished releases, which the list file leaves out. (Creating releases as drafts until finished would do the same.) It also refuses to install unless a matching
   checksum is found. Before step 3 the check was skipped when there was none.
4. **Redeploy the website**, and check its Download page.
5. **Release** a candidate. Check that an installed rc.1 (reading the old list) is offered it and installs it, and that the new version
   finds the next one from the new list.

`release-list` is protected against deletion and force-pushes by a ruleset of its own, since it decides what installed apps
download. Anyone with write access can still add an ordinary commit to it, and the checksum is found through the same list. The app
and the website therefore only take a release's own files in this repository: a changed list cannot send them elsewhere or to
another release, though someone who can publish a release here, or replace one's files, still decides what is installed.
A version tag may only have letters, digits, dots and dashes; the release workflow refuses any other. Renaming or moving the repository would
make installed apps ignore every release, without an error, so don't without shipping the new name first.

## The old repository afterwards

- **Do not delete it.** Anyone still on an older version reads its list, and people may have bookmarked its release files.
- Keep its releases that exist now. Say in its README that new ones are in this repository.
- Writing its list can stop once older versions no longer matter. It can then be archived: its files stay readable, and older apps
  stop being told about newer versions. That is the owner's decision.

## To decide

- Whether to give the old repository a final date, or keep its list up to date indefinitely (it costs one workflow step and a token
  that has to be renewed before it expires).

## Related, since the repository became public

- There is no licence file.
- The history has not been checked for secrets or personal data.
- GitHub pauses scheduled workflows in a public repository after 60 days without activity, which would stop the hourly list update.

## Not checked

- No update has been installed from the new list, or through the old one since its addresses changed. The claim that older apps accept any address comes from reading the code as it was up to 1.0.2-rc.1.
