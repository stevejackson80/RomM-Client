---
name: security-review
description: Independent security review of the current branch or a pull request for RomM Client (credentials, archives, paths, launching, downloads, TLS, reports, dependencies), run in a fresh agent that has not seen how the code was written. Use after peer-review passes, before a pull request, or when asked for a security check.
---

# security-review: an independent security check

Like `peer-review`, this does not run in the current conversation. It starts the `security-reviewer` agent
(`.claude/agents/security-reviewer.md`) in a fresh context and relays its report.

## How to run it

1. Work out the target only: the current branch, a pull request number, or a branch name. The review covers the committed diff against
   `origin/main`, so commit first.
2. Start the agent with the Agent tool, `subagent_type: "security-reviewer"` (never `"fork"`). The prompt is the target and nothing
   else, for example: `Review the current branch against origin/main.` No summary of the change, no plan, no "this is safe because".
3. Show the user its report as written. Do not soften findings or drop ones you disagree with.

**If the agent cannot be found or cannot start, that is a failure.** Stop and tell the user. Do not review the diff yourself, do not
use a fork or a general-purpose agent in its place, and do not report the review as done.

## Pass or fail

It **passes** with no High or Medium findings (Low ones are listed). Any High or Medium fails.

## What happens next

You are the author, not the judge. For each finding, fix it as a new commit (never amend), or give a specific reason it is wrong. Then
run the review again with a **new** agent. If the same finding returns after you answered it, or after three rounds, stop and put the
disagreement to the user.

## Limits to state

The agent reads and runs read-only commands. It does not test against a live server or run the app. Say so, with anything the report says
it did not check.
