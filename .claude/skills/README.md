# Project skills

Skills for working on RomM Client with Claude Code. Each lives in its own folder with a `SKILL.md`. Run one by name
(for example `/dev`) or just describe the task; Claude picks the matching skill from its description.

## The usual order

1. **`dev`**: do the coding. Searches for existing support first, then writes the code and tests on a branch.
2. **`qa`**: build and test as CI does, plus the security checks (packages, secrets, security review).
3. **`style-review`**: check the diff against the house rules in `CLAUDE.md`.
4. **`open-pr`**: commit, push, open the pull request, turn on Auto-fix. Never merges.
5. **`release-candidate`**: cut a pre-release `-rc.N`. Only when you ask, and it confirms the tag first.

## The reviewer is an agent, not a skill

**`review-pr`** lives in `.claude/agents/review-pr.md`. An agent always starts in a fresh context, so the reviewer has not seen how the
code was written and cannot be talked into agreeing with it. Ask for it by name ("use the review-pr agent on PR 180", or on the
current branch) and give it only the target. It is read-only; it never posts, approves or merges.

## Helpers that `dev` calls

- **`controller-art`**: the controls and the outline for a platform's controller, rendered and looked at.
- **`docs-sync`**: finds every place that should mention a platform or emulator and what is missing.
- **`emulator-fact-check`**: checks a firmware, folder or mapping claim against the real core or its documentation.
- **`website-screenshots`**: regenerates the website pictures and checks each one by eye.

## Notes

- A skill loads into the **current session**, so it sees everything already said in it. Anything that must be independent of earlier
  work (such as a review) is an agent in `.claude/agents/` instead.
- Skills are guidance, not enforcement. A rule that must always hold (such as never committing to `main`) belongs in a hook.
- **Skills are read from the main checkout.** Worktree sessions started from the desktop app take the project's skills, agents, hooks and
  settings from the main checkout's root, not from the worktree. A session-start hook (`.claude/hooks/check-main-checkout.sh`, set up in
  `.claude/settings.json`) keeps that checkout current: when it is on `main`, clean and behind `origin/main`, it fast-forwards it
  (`git merge --ff-only`, nothing is committed, reset or discarded) and says so. It only warns, and changes nothing, when the
  checkout is on another branch, has uncommitted changes, or has commits of its own; the fix is then `git switch main` or `git pull`
  there. If a skill is still not found, run `/reload-skills` and then `/skills`.
- Keep a skill short and specific, and change it when the project's rules change. `CLAUDE.md` is the source of truth for the rules.
