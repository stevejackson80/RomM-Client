#!/usr/bin/env bash
# Warns, and only warns, at session start when the main checkout is not on `main` or is behind `origin/main`.
#
# Why: Claude Code reads the project's skills, agents, hooks and settings from the main checkout's root, even in a worktree
# session. If that checkout sits on an old branch, or is behind, sessions run without the skills or with out-of-date ones.
#
# It changes nothing in the working tree: no checkout, merge, pull or reset. The one write is `git fetch`, which only updates
# the remote-tracking ref `origin/main` so "behind" can be measured. If anything fails (no network, not a repository), it stays
# silent and exits 0 so it can never get in the way of starting a session.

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
    message="The main checkout is ${behind} commits behind origin/main, so sessions may run with out-of-date skills. Update it with: git pull"
  fi
fi

[ -z "$message" ] && exit 0

# systemMessage is shown to the user; additionalContext tells Claude, so it can mention it.
printf '{"systemMessage":"%s","hookSpecificOutput":{"hookEventName":"SessionStart","additionalContext":"%s"}}\n' "$message" "$message"
exit 0
