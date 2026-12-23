---
name: fullsend
description: Use when the user invokes $fullsend or /fullsend or asks you to take a task all the way to merged and pushed on the default branch, without a PR.
---

# Fullsend

Own the task end to end, up to merged into the default branch and pushed. No PR. Invoking this skill authorizes merging and pushing the default branch for the requested task.

## 1. Get to a ready branch

Read [fullstop](../fullstop/SKILL.md) and invoke it and follow it through section 6. All of its rules still apply, including no force-pushing. Its "never merge" rule is lifted only by section 2 below.

## 2. Merge gate

Merge only when all of these are true. If any is false, don't merge. Report like `fullstop` does and say which condition failed.

1. The proof list covers every change in the diff.
2. Every test, type check and linter you ran passes.
3. CI passed on the branch's latest commit, or no CI runs on push.

## 3. Merge and push

1. Switch to the default branch and run `git pull`.
2. Run `git merge --no-ff <feature-branch>`. If there are conflicts, resolve them when the right result is clear, then rerun the proofs. If it isn't clear, run `git merge --abort` and report.
3. On the clean, versioned main merge commit, run `./script/start-release.ps1` to build and check the ZIP, upload the draft, and push main and its annotated version tag atomically. See `docs/installer.md`. If branch protection or required checks refuse the push, don't bypass them. Report it and suggest a pull request instead.
4. Watch CI on the default branch the same way as `fullstop` section 5. If it fails, fix it with a new commit on the default branch and push. Never force-push or rewrite main. After 3 failed attempts, stop and report main as red.
5. Keep the permanent beta branch. Verify the published release and its assets.

## 4. Report

Give the user the merge commit hash, the CI result on the default branch (or why it was skipped), the proof list, and anything you skipped.

## Inkbound workspace

Follow the repository AGENTS.md. Keep topic documentation in `docs/` and record completed development work and verification in `docs/devlog.md`. This skill was ported from the Dos2Access workflow.
