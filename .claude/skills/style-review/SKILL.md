---
name: style-review
description: Check the current diff against RomM Client's house rules (no var, using braces, one type per file, summaries, wording, no secrets or local paths, native AOT) and fix or list the violations. Use after coding and before a pull request, or when asked to check style.
---

# style-review: the diff against CLAUDE.md

Review only the lines changed (`git diff origin/main...HEAD` and uncommitted changes). Never reformat a whole file, and never run
`dotnet format` over files.

## Checklist

Code:
- [ ] No `var` (anonymous types excepted). The build catches this with `-warnaserror`, but look anyway.
- [ ] `using` statements have braces; no `using var`.
- [ ] One type per file, file named for the type. Nested types stay inside the parent; partials are named like `X.Updates.cs`.
- [ ] Every new type has a `/// <summary>`, including nested, private and test types. Public and internal members have summaries.
- [ ] Comments say why, not what, and give the source of a non-obvious emulator rule.
- [ ] Native AOT: no reflection serialisation, no `Assembly` scanning; JSON goes through `CoreJson` / `ReportJson`.
- [ ] No copied lists of platforms, emulators, cores, firmware or pads; the catalogs are the only place.
- [ ] No new check that blocks a game unless the core cannot start without it.

Tests:
- [ ] A fix has a test that fails without it; names are sentences; no leftover probe tests.

Wording (player-visible text and the website):
- [ ] Short, plain, sentence case, contractions. No "please", "successfully", exclamation marks, or raw exceptions.
- [ ] Errors say what happened and what to do; messages name the exact file or setting.
- [ ] "RomM" is the server, "RomM Client" is this app; nothing implies it is official.
- [ ] Website text says what is untried and never promises what the app does not do.

Safety:
- [ ] No secrets, keys, tokens, `.env`, personal names, email addresses or local paths in code or docs.
- [ ] Non-ASCII text written with Write/Edit (not PowerShell 5.1); search the diff for `Ã`.

Keep in step:
- [ ] A platform or emulator change also touches the catalogs, `Platforms.razor`, `docs/CONTROLLERS.md`, `docs/TEST-PLAN.md`,
      `docs/TODO.md` and the release notes.
- [ ] A new platform or emulator has its controller: a `PlatformControllers` entry, a `ControllerArt` outline of that console's own
      pad, and both in the controller tests. Flag a missing outline as a must-fix.

## Output

Fix clear violations in place (small edits only). List anything that needs a decision. Finish with: files checked, fixes made,
open questions. Do not review for logic bugs; that is `/code-review`.
