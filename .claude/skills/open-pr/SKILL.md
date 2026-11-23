---
name: open-pr
description: Commit the current work on a branch, push it, and open a pull request to main in the project's house style with Auto-fix switched on. Use when the user asks to open, create or raise a pull request. Never merges.
---

# open-pr: branch, commit, push, pull request

Do not merge, enable auto-merge, push to `main` or force-push. The owner merges.

## 1. Before anything

- `git branch --show-current`. If it is `main`, create `feature/…`, `fix/…` or `docs/…` first.
- Run the `qa` skill if it has not been run on this exact state, and `style-review` if code changed. Do not open a PR over a
  failing build; if the user insists, say so in the description.
- `git status` and `git diff`: confirm no secrets, keys, tokens, `.env` files, personal data, or local paths (such as a user
  profile folder) are in the change. Stop and tell the user if any are.

## 2. Commit

Stage files by name. The message says what changed and why, in plain English. End it with the attribution lines the session gives.
Prefer a new commit to amending. Never skip hooks.

## 3. Push and open

```powershell
git push -u origin <branch>
gh pr create --repo stevejackson80/RomM-Client --base main --head <branch> --title "<title>" --body-file <file>
```

Write the body to a file with the Write tool (PowerShell and bash quoting both break on quotes). Body:

- **What changed** and why, in a few lines.
- **Checked:** exactly what `qa` ran and its result.
- **Not checked:** what was not run or cannot be (real emulator, controller, Linux runner, the website redeploy, which the owner does).
- End with the PR attribution line the session gives.

Link the PR in the reply as `owner/repo#N` or a full URL, never a bare `#N`.

## 4. After opening

Call `mcp__ccd_pr__get_status`; if it does not report the PR, call `mcp__ccd_pr__bind_pr`. Turn on Auto-fix right away (as the project
rule requires). Do not poll CI yourself. Tell the user the PR is ready for them to merge.
