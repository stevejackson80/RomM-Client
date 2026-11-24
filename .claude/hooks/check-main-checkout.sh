#!/usr/bin/env bash
# Keeps the main checkout current at session start, and warns when it cannot.
#
# Why: Claude Code reads the project's skills, agents, hooks and settings from the main checkout's root, even in a worktree
# session. If that checkout sits on an old branch, or is behind, sessions run without the skills or with out-of-date ones.
#
# What it does:
#  - on `main`, clean, and behind origin/main: fast-forwards it (`git merge --ff-only`), then tells the user it did.
#  - on `main` but not clean, or diverged (it has commits of its own): changes nothing and warns.
#  - on any other branch: changes nothing and warns.
#  - up to date: silent.
# It never commits, resets, stashes or discards anything. A fast-forward only moves `main` forward onto commits that are already
# on origin/main, and git refuses it if that would overwrite a local change. It also runs `git fetch`, which only updates the
# remote-tracking ref `origin/main`. If anything else fails (no network, not a repository, a lock file), it stays silent and
# exits 0 so it can never get in the way of starting a session.

root="${CLAUDE_PROJECT_DIR:-}"
if [ -z "$root" ]; then
  root="$(git rev-parse --show-toplevel 2>/dev/null)" || exit 0
fi
cd "$root" 2>/dev/null || exit 0

branch="$(git branch --show-current 2>/dev/null)" || exit 0

# A short fetch; `timeout` is missing on some machines, so use it only when present.
if command -v timeout >/dev/null 2>&1; then
  timeout 15 git fetch --quiet origin main 2>/dev/null
else
  git fetch --quiet origin main 2>/dev/null
fi

message=""
if [ "$branch" != "main" ]; then
  # Keep only characters that are safe inside a JSON string.
  safe_branch="$(printf '%s' "$branch" | tr -cd 'A-Za-z0-9._/-')"
  message="The main checkout is on '${safe_branch}', not main, so sessions may run without the project's skills or with old ones. Switch it with: git switch main"
else
  behind="$(git rev-list --count HEAD..origin/main 2>/dev/null)" || behind=0
  if [ "${behind:-0}" -gt 0 ] 2>/dev/null; then
    dirty="$(git status --porcelain 2>/dev/null)"
    if [ -n "$dirty" ]; then
      message="The main checkout is ${behind} commits behind origin/main and has uncommitted changes, so it was not updated and sessions may run with out-of-date skills. Commit or stash the changes, then run: git pull"
    elif git merge --ff-only --quiet origin/main >/dev/null 2>&1; then
      message="Updated the main checkout by ${behind} commits from origin/main so sessions have the latest skills. If the skills list looks old, run /reload-skills."
    else
      message="The main checkout is ${behind} commits behind origin/main but could not be fast-forwarded (it may have commits of its own), so sessions may run with out-of-date skills. Look at it with: git status"
    fi
  fi
fi

[ -z "$message" ] && exit 0

# systemMessage is shown to the user; additionalContext tells Claude, so it can mention it.
printf '{"systemMessage":"%s","hookSpecificOutput":{"hookEventName":"SessionStart","additionalContext":"%s"}}\n' "$message" "$message"
exit 0
