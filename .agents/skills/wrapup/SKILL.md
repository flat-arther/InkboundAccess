---
name: wrapup
description: Use when the user invokes $wrapup or /wrapup or asks to wrap up, review and tidy, or finish the work on a branch.
---

# Wrapup

## Modes

- Full: commit, code review with fixes, then simplify.
- Simplify only: commit, then simplify, skipping code review.

If the arguments name a mode, use it. Otherwise choose whichever you judge fits.

## 1. Commit everything

1. Run `git status --porcelain` and `git branch --show-current`.
2. Find the default branch: `git symbolic-ref --short refs/remotes/origin/HEAD` (strip the `origin/` prefix). If that fails, use `main` if it exists, otherwise `master`.
3. If the current branch is the default branch, stop and tell the user: wrapup reviews a branch's changes against the default branch, so they should switch to a feature branch first. Do not commit.
4. If the working tree is clean, skip to section 2.
5. Otherwise commit the changes:
   - Look at them with `git status` and `git diff` (staged and unstaged) and at `git log -5` for the repo's commit message style.
   - Never commit files that look like secrets (`.env`, credentials, keys, tokens). If any are among the changes, leave them out and say so.
   - Leave out untracked files that look like stray build output or scratch files and say which ones you skipped. Untracked source files belong in the commit.
   - If the changes are clearly unrelated to each other, split them into separate commits; otherwise make one.
   - Write the message the way the repo's recent commits do.
   - Never use `--no-verify`. If a hook fails, fix the cause, stage again and make a new commit.
6. Run `git status --porcelain` again and confirm it is empty before going on.

## 2. Code review and simplify

1. In full mode, use the available code-review plugin or skill with fixes enabled when supported (the original workflow uses `code-review --fix`). Follow its instructions and review the branch diff against the default branch. Fix actionable issues. In simplify-only mode, skip this step. If the plugin is unavailable in the current session, say so and perform the review directly; do not claim a plugin review ran.
2. Once its fixes are applied, invoke the `simplify` skill when available. Otherwise inspect the changes directly for unnecessary complexity and duplication, and simplify where behavior can be preserved.
3. If either step changed files, rerun checks appropriate to those changes, following AGENTS.md for any build and game testing, then commit as in section 1. Validate documentation with link and content checks; do not launch the game for documentation-only work.
4. Report only a short summary: which mode ran, what was fixed and what was skipped.
5. List any issue that needs the user's input or is too big to fix here, each with your recommended fix.

## Inkbound workspace

Follow the repository AGENTS.md. Keep topic documentation in `docs/` and record completed development work and verification in `docs/devlog.md`. This skill was ported from the Dos2Access workflow.
