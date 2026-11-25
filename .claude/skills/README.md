# Project skills

| Skill | Use it for |
|---|---|
| `develop` | Making a change: branch, failing test first, code to the house rules, build and test, commit, then the review loops. |
| `platform-work` | Adding or changing a platform or emulator: every place it appears, emulator fact checks, controller art, docs. Called by `develop`. |
| `peer-review` | An independent review of the diff by the `peer-reviewer` agent in a fresh context, which has not seen the develop work and is expected to disagree. |
| `security-review` | An independent security review of the diff by the `security-reviewer` agent in a fresh context. |

Order: `develop` writes and commits, then `peer-review` until it passes, then `security-review` until it passes, then a final `peer-review`
if the security fixes changed code. A reviewer agent that cannot be found is a failure, never a skipped step. Every fix is a new commit.
More skills (QA runs, pull requests, releases) can be added here.

Agents are in `.claude/agents/`: `peer-reviewer` and `security-reviewer`.
