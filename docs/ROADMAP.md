# Roadmap

Where the project could go after 1.0.1. Nothing here is promised or scheduled: it is written down so that it is not forgotten.
Small, concrete jobs live in [`TODO.md`](TODO.md); this file is for bigger decisions and the work behind them.

## 1. Signed Windows installer (free, through SignPath Foundation)

**Why.** An unsigned installer shows "Windows protected your PC" with "Unknown publisher". A signature names the publisher. It does not remove
the warning by itself: Microsoft's SmartScreen still warns about a new file until enough people have downloaded it (since 2024 even the
expensive EV certificates do not get instant reputation). It still helps, and it is the right thing to do for a program that people install.

**The route.** [SignPath Foundation](https://signpath.org/terms) signs open-source projects for free. The first releases (1.0.1 and the one or
two after it) stay unsigned: SignPath wants a project that is already released in the form that is to be signed, and that is maintained.
Linux needs no certificate (the AppImage ships with `SHA256SUMS.txt`, which the app checks), and SignPath does not sign AppImages.

Other routes, if this one is refused or not wanted: Certum's open-source certificate (listed at EUR 69 and EUR 359, not clear which is which),
SSL.com individual validation, or Microsoft's Artifact Signing (price and UK individual eligibility not checked). All paid. A self-signed
certificate is no use: Windows does not trust it.

### What SignPath requires, and where the project stands

| Condition | Where we are |
|---|---|
| An OSI-approved licence, with no commercial dual-licensing, for all components | **To do.** The repository has no licence file. Choose one (see the decisions below). Every dependency is permissive (Avalonia, SkiaSharp, NLayer, NVorbis, SharpCompress, MIT; the controller database and SDL3, zlib; the Inter font). |
| No proprietary, non-open-source component | **Fine.** The emulators are downloaded when needed and are not shipped. |
| The source is public | **To do.** The repository is private (`RomM-Client-Releases` is public but holds only releases). |
| Built from source in a verifiable, automated way, with every job of the workflow on GitHub-hosted runners (SignPath's GitHub page says this for open-source projects) | **To do.** `release.yml` runs every job on the self-hosted runners. See "The build" below. |
| Binaries carry metadata: product name equal to the project name, and the version, in every build | **To do.** The `.csproj` files and `installer/windows/RommClient.iss` set no product, company or version resource. Cheap, and useful even unsigned. |
| The project is released, maintained, and described on its download page | **Fine.** |
| The team that signs owns the repository, with roles (author, reviewer, approver); multi-factor authentication on GitHub and SignPath; every release approved by hand | **To do.** For a solo project one person holds every role. Allowed in principle; acceptance is at SignPath's discretion, with no appeal. |
| A "Code signing policy" on the website, the team roles, a privacy statement, and the line "Free code signing provided by SignPath.io, certificate by SignPath Foundation" | **To do.** The site already has a privacy page. |
| Privacy: software that sends data must have a privacy policy, show it during installation, and let the user turn the sending off | **Mostly there.** Reports are only sent when the player chooses, Discord is off until switched on, and `ReportsUrl` can be set to `"off"`. The installer should link the privacy page. |
| An uninstaller, no hidden system changes | **Fine.** |

### The build (the biggest piece of work)

- Move the Windows installer build to a **GitHub-hosted Windows runner** (`windows-latest`): install Inno Setup there, publish the native AOT
  build, build the installer. A public repository gets free hosted minutes, so cost should not be the reason for the self-hosted runners any more.
- Put the **Linux AppImage in a separate workflow** (it is not signed), so that the signed workflow has no self-hosted job.
- In the signed workflow: upload the installer with `actions/upload-artifact`, submit it with `signpath/github-action-submit-signing-request`, wait,
  then publish the signed file. Turn on "Verify origin" on the signing policy.
- **Signing the program inside the installer as well as the installer.** SignPath's pages give no ready recipe for an Inno Setup installer with an
  inner `.exe`. The likely way is to sign the program before Inno Setup packs it, then sign the installer (two requests, or both files as separate
  entries in one request). To be worked out with SignPath's documentation or support.
- Keep the release flow's checks (SHA-256 sums, the public releases repository, the update list). The app checks a download against the sums,
  so they must be made **after** signing, from the signed installer.

### Decisions to make first

1. **Is the source going public at all?** Everything in this section depends on it.
2. **Which licence?** (MIT or Apache-2.0 are the simple choices; GPL-3.0 keeps changes open. RomM itself is AGPL-3.0; talking to it over its API
   does not make this program a derivative of it.) No commercial dual-licensing.
3. **The commit email.** 240 commits are authored as `steve@ijacks.co.uk`, which becomes public with the history. Either accept that, or use the
   GitHub no-reply address from now on (rewriting history is not needed and not advised).
4. **The website pictures.** The screenshots in `src/RommClient.Web/wwwroot/img/screens` use real game covers. They are already on the public
   website, but publishing them as files in a public repository is a decision about other people's artwork.
5. **The name.** "RomM Client" uses the name of the RomM project. SignPath checks the project's reputation and control; a short statement that
   it is an unofficial client for RomM, on the code signing page, would avoid a misunderstanding.
6. **Two-step MFA** on both GitHub and SignPath for the account, with recovery codes kept safe.

### Steps, in order

1. Decide the points above.
2. *(Safe to do any time, and useful anyway)* Set the product name, company, copyright and version in the program and the installer.
3. Choose and add the licence; add a third-party notices file (the packages and licences listed above, plus SDL3 and the controller database).
4. Review the repository once for anything that should not be public: workflow names, internal URLs, the `.claude` folder, the `.vs` folder, local paths.
5. Move the Windows build to GitHub-hosted runners and split off the Linux workflow; prove it by cutting a release candidate.
6. Make the repository public.
7. Release 1.0.1 and one or two more unsigned.
8. Apply to SignPath Foundation (project, signing policy, team roles); add the code signing policy page and the attribution to the website.
9. Add the signing request to the release workflow; sign a release candidate; check what Windows shows; then sign the next release.
10. Say plainly on the Download page that the first versions are unsigned and what the SmartScreen prompt means.

## 2. Smaller ideas that came up along the way

Not commitments. Each is a few hours at most.

- **Packaging uses less temporary space.** `installer/linux/package.sh` copies the debug files into `/tmp` and then deletes them, which filled the
  memory-backed `/tmp` once and failed the Linux job. Skipping them at the copy would fix it for good.
- **Arcade, further.** Games that need CHD files, a place for MAME's samples, and a way for a game's BIOS ZIP (Split and Non-Merged sets) to sit beside it.
- **The note about the emulator's own controls once per emulator**, not once per platform, so that switching a platform's emulator says it again.
- **More systems tried by hand**, and the firmware checks widened as each is tried (see `TODO.md`).
- **A check of the whole firmware list** against the real cores as each system is played, so that "Optional" and "Required" on the Platforms page are
  all confirmed (the Atari Lynx was found to be wrong that way).
