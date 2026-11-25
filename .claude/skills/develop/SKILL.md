---
name: develop
description: Implement a feature, fix or refactor in RomM Client the way the project expects, with tests, on its own branch, committed locally, then loop through peer-review, security-review and a final peer-review until each passes on the final code. Use for any request to change code here. Never pushes or opens the pull request.
argument-hint: "[what to build or fix]"
allowed-tools: Read, Grep, Glob, PowerShell(git fetch:*), PowerShell(git status:*), PowerShell(git branch:*), PowerShell(git diff:*), PowerShell(git log:*), PowerShell(git switch:*), PowerShell(git add:*), PowerShell(git commit:*), PowerShell(git worktree list:*), PowerShell(dotnet build:*), PowerShell(dotnet test:*), PowerShell(dotnet publish:*)
---

# develop: make the change

`CLAUDE.md` holds the layout, code standards and wording rules. Follow it; this skill sets the order of work and adds what is easy to
forget. All commands here are PowerShell. Never push, and never open the pull request.

## 0. Pick the path

- **Light path**: use it only when every one of these is true, and **prove it from the diff** (`git diff --stat` and `git diff`), not
  from memory of what you meant to do:
  - the change is comments, docs, or player-facing wording, with no logic change (a string in code counts only if it is shown to
    the player and is not parsed, compared or used as a path or argument);
  - at most 10 lines added or removed in total, and 3 files or fewer;
  - it touches nothing that handles credentials, archives, file paths, launching programs, downloads or the network.
  
  Do steps 1, 3 (look at the result instead of testing), 4, 5 (build and test the project you touched, skip the AOT publish) and 7.
  The report lists the three checks above with the numbers, says the reviews were skipped and why, and the user can ask for them.
- **Full path**: everything else, and whenever you are unsure. If the diff grows past the light limits, switch to the full path.

## 1. Set up

1. **Check the reviewers exist before you write any code (full path).** `peer-reviewer` and `security-reviewer` must be in the Agent
   tool's list of agent types, and the `peer-review` and `security-review` skills must be in the Skill list. If any is missing, **stop and report a failure**: the
   reviews cannot be skipped, replaced by an inline review, or done later. Tell the user the project's skills and agents are read from
   the main checkout, which needs merging and a `git pull` (`git worktree list` shows where it is).
2. `git fetch origin`, then `git status` and `git branch --show-current`.
   - On `main`, or on a branch that is not this task's: `git switch -c <feature|fix|docs>/<name> origin/main`. Never branch from the
     local `main` or from another feature branch.
   - A `claude/…` branch the app made for this session is this task's branch: carry on.
   - Unrelated uncommitted changes: stop and ask.
3. Read what the change touches: `docs/CONTROLLERS.md` for pad work, `docs/TODO.md` for the item, `docs/WEBSITE.md` for website work.
4. **Search before writing.** Grep the repo (case-insensitive, by name, slug and core name) for what you are about to add. The task is
   often "finish" or "fix", not "add". If what you find does not match the request, say so and ask one question.
5. Find the nearest finished example and copy its shape.

## 2. Settle the open questions

Ask the user only when the answer changes the design (which platform, which behaviour, a public-facing choice). For anything with a
conventional answer, choose it, carry on, and list it in the report as an assumption. **Two exceptions that always ask:** a controller
drawing needs a photo from the user (`platform-work` 3a), and it is not finished until the user says the render matches it (3e).

**Checkpoint on large work.** If the plan touches more than three areas (Core, Desktop, Web, Api, tests, docs, installer or workflows
each count as one) or more than ten files, write the plan down (files, approach, tests, risks), show it to the user, and wait for an OK
before writing code. For platform or emulator work, run the table in `platform-work` step 1 first and put it in the plan.

## 3. Tests

- **Fix:** write a test that fails for the reason in the bug report. Run it and see it fail. Then fix it.
- **Feature:** tests for its rules, not every line. One test that walks every platform or emulator beats one per case.
- **Docs, wording and website text:** no test needed. Look at the result instead.
- Names are sentences. UI tests use `Headless.Run` and the helpers in `tests/RommFrontend.Desktop.Tests`. No probe tests left behind.

## 4. Code

Follow `CLAUDE.md`. The ones that get missed:

- No `var`; `using` always with braces; one type per file; a `/// <summary>` on every type, tests included.
- Native AOT: source-generated JSON only; no new trim or AOT warnings.
- Add to the catalogs, never copy a list. Emulator facts come from the real core or its docs, and say what you did not try.
- Do not block what works.
- Player text: short, plain, no "please", no "successfully", names the exact file or setting.

**Keep the diff to what was asked.** No drive-by fixes, renames or tidying, and no reformatting a whole file. If you notice something else,
list it at the end of the report and leave it alone.

## 5. Check

**Run every `dotnet` command in the background** (the PowerShell tool with `run_in_background: true`) and wait for it to finish. Do
not poll or sleep. When it ends, read its whole output; a build or test that has not finished has not passed. Run these one after
another, from the repo root:

```powershell
dotnet build RommFrontend.slnx --configuration Release -warnaserror
```

Then test the project for each area you changed, with `-warnaserror`:

| Changed | Test |
|---|---|
| `src/RommFrontend.Core` | `tests/RommFrontend.Tests`, and `tests/RommFrontend.Desktop.Tests` |
| `src/RommFrontend.Desktop` | `tests/RommFrontend.Desktop.Tests` |
| `src/RommClient.Web` | `tests/RommClient.Web.Tests` |
| `src/RommClient.Api` and shared contracts | `tests/RommClient.Api.Tests` and `tests/RommClient.Web.Tests` |
| `installer/`, `deploy/`, `tools/`, `.github/workflows/` | no test project covers these: read the change twice, and say it was not run |

Set `ROMM_NETWORK_TESTS=1` only when the change is to an emulator download source or its URL; otherwise leave it off.

For Desktop changes, check the native AOT publish too, since CI does:

```powershell
dotnet publish src/RommFrontend.Desktop --runtime win-x64 -warnaserror
```

Linux is only built by CI. Say in the report that Linux was not built here, and do not claim it works.

**Anything drawn on screen: render it and look at the picture** with the Read tool. For the desktop app, use the headless tests that
save a PNG (`ROMM_SCREENSHOT_DIR` for the page tests, `ROMM_CONTROLLER_SCREENSHOT` for the controller screen). Point either at the
scratchpad, never into the repo. `preview_start` only shows the website. The report names each picture you looked at.

**Flaky tests.** A failure in `BackgroundSyncTests`, `SoundtrackTests` or `DiscordPresenceTests`: re-run once and say you did. If it fails
again, it is a real problem: make the test deterministic in its own commit, separate from the task's changes. Any other failure is a bug.

## 6. Keep things in step

A platform, emulator, core, firmware file or controller mapping: run the `platform-work` skill. It lists every place to change, how to
verify emulator facts, and how to draw and look at the controller. Do it before step 5's checks, then run the checks.

## 7. Commit

**Every piece of work is a new commit.** Never amend, squash, rebase, reset or force anything, including when a review sends you back.

1. Write the message to a file in the scratchpad with the Write tool, then `git commit -F <that file>`. It says what changed and why, and ends
   with the attribution lines the session gives. For a review fix it also says which findings it answers.
2. Stage only the files you changed on purpose (`git add <paths>`), check `git diff --cached --stat`, then commit. No secrets, personal
   names or local paths.

## 8. The review loops (full path)

A review that cannot run is a failure, not a skipped step. If the Agent tool reports that `peer-reviewer` or `security-reviewer` is
unknown or cannot start, stop and tell the user. Do not review inline, do not carry on without it.

**Overall cap.** Count every review round across all three loops. After six rounds in total, stop and ask the user, whatever the
per-loop counts say.

**Loop 1: peer-review.** `develop → peer-review → (fails) → develop → peer-review …`

1. Run `peer-review` on the branch. Pass it only the target, never your reasoning.
2. It **passes** when the verdict is "approve" and there are no Must fix or Should fix items. Anything else fails.
3. On a fail, go back to steps 3 to 7 for each finding. Fix it, or write down a specific reason it is wrong. Better way and Nit items
   are applied or answered in the report. Commit the fixes as new commits, then run `peer-review` again with a **new** agent.
4. It is agreed when the author has nothing left unanswered and `peer-review` passes. If the same finding comes back after you answered
   it, or after three rounds, stop and put the disagreement to the user. Do not loop forever and do not override the reviewer.

**Loop 2: security-review.** Only after loop 1 has passed. `security-review → (fails) → develop → security-review …`

1. Run `security-review`. It **passes** with no High or Medium findings. Low findings are listed in the report.
2. On a fail, go back to steps 3 to 7 for each finding, as new commits, then run `security-review` again.
3. After three rounds without a pass, stop and ask the user.

**Loop 3: final peer-review.** Only after loop 2 has passed. `develop → … → security-review (passes) → peer-review`

1. If any commit was made since `peer-review` last passed (the security fixes), run `peer-review` again with a new agent, under the
   same pass and fail rules as loop 1. If nothing changed since, that pass already covers the final code: skip it and say so.
2. If it fails, fix as new commits. Those fixes changed the code after `security-review` passed, so go back to loop 2, then loop 3
   again. Stop when `peer-review` and `security-review` have each passed with no commits between them.
3. Three trips round loops 2 and 3 without a clean finish: stop and ask the user.

## 9. Report

What changed; every command you ran and its result; each review round and how it ended; what you did not run; assumptions you made;
anything you noticed and left.
