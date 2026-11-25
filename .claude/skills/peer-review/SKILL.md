---
name: peer-review
description: Independent review of the current branch or a pull request for bugs, design and RomM Client's house rules, run in a fresh agent that has not seen how the code was written and is expected to disagree with it. Use after develop and before a pull request, or when asked to review code or check style.
---

# peer-review: an independent second opinion

The review is only worth having if the reviewer has not been told why the code looks the way it does. So **this skill does not review
in the current conversation.** It starts the `peer-reviewer` agent (`.claude/agents/peer-reviewer.md`) in a fresh context and relays
what it says.

## How to run it

1. Work out the target only: the current branch (`git branch --show-current`), a pull request number, or a branch name. Make sure
   the work is committed or say that the review will cover the committed diff against `origin/main` only.
2. Start the agent with the Agent tool, `subagent_type: "peer-reviewer"` (never `"fork"`, which would hand it this conversation). The
   prompt is the target and nothing else, for example: `Review the current branch against origin/main.` Do not add a summary of the
   change, the plan, what you were trying to do, what you are unsure about, or what you think is fine. Do not tell it to be gentle.
3. Show the user its report as written. Do not soften findings or drop the ones you disagree with.

**If the agent cannot be found or cannot start, that is a failure.** Stop and tell the user. Do not review the diff yourself, do not
use a fork or a general-purpose agent in its place, and do not report the review as done.

## Pass or fail

The review **passes** when the verdict is "approve" and there are no Must fix or Should fix items. Anything else fails. State which it was.

## What happens next

- If you wrote the code (the `develop` skill ran in this conversation), you are the author, not the judge. For each finding either fix it,
  or reply to it with a specific reason it is wrong. Do not dismiss a finding because it is inconvenient. Better way and Nit items are
  applied or answered in the report. Where a finding is a matter of taste, ask the user.
- Fixes go in as new commits (never amend). After fixes, run the review again with a **new** agent (not a follow-up message to the old
  one), so each round is as independent as the first.
- Repeat until it passes. If the same finding returns after you answered it, or after three rounds, stop and put the disagreement to
  the user.

## Limits to state

The agent reads and runs read-only commands, builds and tests. It does not launch the app or the games. Say that in your summary, along
with anything the report says it did not check.
