---
name: git-workflow
description: Use when branching, committing, writing commit messages or PR descriptions, resolving merge conflicts, rebasing, using worktrees, tagging releases or recovering from git mistakes.
---

# Git Workflow

## Branching
- **Trunk-based** by default: short-lived branches off `main` (hours to a few days), merged through PR,
  with `main` always deployable.
- Branch names: `feat/invoice-export`, `fix/token-expiry-401`, `chore/upgrade-node-22`.
- Use `git worktree add ../proj-feat feat/x` to work on parallel tasks (or parallel agents) without
  stashing.

## Commits
- **Conventional Commits:** `type(scope): imperative summary` with at most about 72 characters in the
  summary.
  Types: `feat`, `fix`, `refactor`, `perf`, `test`, `docs`, `build`, `ci`, `chore`, `revert`.
  Breaking change: `feat!:` or a `BREAKING CHANGE:` footer.
- The body explains **why**, not what (the diff shows what). Reference issues.
- Atomic commits: each one builds and passes tests and does one logical thing. Commit at every green step
  in TDD.
- Never commit secrets, `.env`, build output or large binaries. Keep `.gitignore` up to date.

## Pull requests
Keep them small (ideally under 400 lines of logic). The description covers what and why, how it was
tested (commands and results), screenshots for UI, risks, and rollback. Link the spec and ADRs.
Self-review before requesting review.

## History hygiene
- Rebase your *own* unpublished branch onto `main` to keep it current. Squash-merge or rebase-merge to
  keep `main` linear.
- **Never rewrite shared history** (no force-push to `main` or branches others use). If you must
  force-push your own branch, use `--force-with-lease`.
- Never bypass hooks with `--no-verify`. Fix what the hook caught.

## Conflicts
Understand both sides before choosing. Read the commits that introduced each (`git log -p --merge`). Run
the tests after resolving. If unsure, ask the other change's author.

## Recovery
- Lost a commit: `git reflog`, then `git branch rescue <sha>`.
- Undo a published commit: `git revert <sha>`, not reset.
- Wrong branch: `git stash`, `git switch correct-branch`, `git stash pop`.
- Find a regression: `git bisect start`, `git bisect bad`, `git bisect good <sha>`, then
  `git bisect run <test>`.

## Releases
Semantic versioning. Tags `vX.Y.Z`. A changelog generated from Conventional Commits (release-please,
changesets). Signed tags for published artefacts.

**Always ask the user before pushing, opening a PR, tagging or force-pushing.**
