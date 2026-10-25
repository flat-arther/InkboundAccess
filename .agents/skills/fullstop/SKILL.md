---
name: fullstop
description: Use when the user invokes $fullstop or /fullstop or asks you to take a task all the way to a committed, pushed feature branch without a PR and without merging it.
---

# Fullstop

Own the task from start to tested, committed and pushed feature branch. No PR, and don't merge into the default branch. Only ask the user when you truly cannot continue on your own, for example when a requirement is ambiguous in a way that changes the result, or you need access you don't have.

## Rules

- Never merge into the default branch.
- Never force-push. Push with plain `git push`. If a push is rejected because the remote moved, run `git pull --no-rebase` and push again. Never rebase or amend commits that are already pushed.
- Never use `--no-verify`. If a hook fails, fix the cause.
- Never commit secrets (`.env`, credentials, keys, tokens).

## 1. Set up a branch

Determine the default branch from origin/HEAD, falling back to main or master when present. On the default branch in the main worktree, pull if behind and create a new worktree on a short descriptive feature branch. On an existing feature branch and worktree, stay there. Preserve unrelated user changes.

## 2. Do the work

1. Make the change.
2. Prove it works with checks appropriate to the change. Follow AGENTS.md for build, direct installation, background game verification, and shutdown. For documentation-only changes, check links and content without rebuilding or launching the game. Add tests when they verify meaningful new behavior. Every change in the diff must have relevant evidence; keep a list of checks and results.

## 3. Wrap up

Use [wrapup](../wrapup/SKILL.md) when review and cleanup would help; otherwise commit directly. Resolve this routine choice using judgment.

If you ran it and it reports issues that need the user's input, decide whether you can resolve them yourself. Ask only if you can't.

If you skipped it, commit the work yourself, matching the repo's commit message style.

## 4. Push the branch

Push and If the repo has no remote, skip this and section 5, and include it in the report.

## 5. Watch CI

1. Find the run for the pushed commit: `gh run list --branch <branch> --commit <sha>`. Runs can take a few seconds to appear, so check once more before deciding there is none.
2. If no run started (no workflows, only `pull_request` triggers, or not a GitHub remote), skip CI and say so in the report. This is not a failure.
3. Otherwise wait with `gh run watch <id> --exit-status`. Run it in a background exec session and poll that session with short waits so progress updates remain possible; do not repeatedly start new watchers.
4. If it fails, read the logs with `gh run view <id> --log-failed`, fix the cause, commit, push and watch the new run. After 3 failed attempts, stop and report as blocked.

## 6. Report

Give the user:

- the branch name
- the state: ready to merge, or blocked
- the CI result, or why CI was skipped
- the proof list
- anything you skipped or that needs their decision, each with your recommended fix

## Inkbound workspace

Follow the repository AGENTS.md. Keep topic documentation in `docs/` and record completed development work and verification in `docs/devlog.md`. This skill was ported from the Dos2Access workflow.
