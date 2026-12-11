---
name: verify-before-pr
description: "Run before a LABZ pull request or before calling a behavior change done. Covers the secret check, web lint, web typecheck, tests, generated contract types, surprise files, and weakened tests. Use when asked to open a PR, verify, or finish the change."
---

# Verify before a pull request

Run this from the repository root before committing a behavior change or opening a pull request. The package manager is npm. There is no root `package.json` and no pnpm or yarn script.

## Commands

1. `node tools/pre-pr/check.mjs`
   Secret-scans files changed versus `main` (plus staged, unstaged, and untracked files), then runs `npm run lint` and `npm run typecheck` in `web/`. The matching secret text is not printed. Exit 0 is required.
2. When `web/` behavior changed, from `web/`: `npm test` and `npm run build`.
3. When `schemas/` changed, from `web/`: `npm run check:generated`. If the types are stale, `npm run gen:types` and commit the generated file. A breaking contract change is its own pull request.
4. When `tools/` changed: `node --test "tools/**/*.test.mjs"` from the root.
5. When C# changed: `dotnet test -c Release` from the root. Run `npm run build` in `web/` first when the host or the release package needs `web/dist`. Narrow a failure with `dotnet test tests/<Project> -c Release` (for example `tests/Labz.Core.Tests`). Web: `npm test -- src/editor/store.test.ts` from `web/`, using the real test file.

Hooks (`.claude/settings.json`, `.cursor/hooks.json`) only secret-scan the edit or the shell command. They do not run lint or typecheck. This command does.

## Diff

Read `git status` and `git diff`. Confirm:

- No surprise file (a log, `web/dist`, `.env`, a credential, a generated file that was not requested).
- No weakened test: a skipped test, a deleted assertion, a broader matcher, or an empty catch added so the run goes green.
- No new dependency unless the pull request states why.
- No `Co-authored-by` trailer and no AI, Cursor, or Claude attribution in the commits or the pull request text.

## UI

When the change is visible in the editor:

- Cover the behavior with the vitest file that already sits next to that UI (`web/src/**/*.test.ts` or `*.test.tsx`).
- Run `npm run dev` in `web/` and exercise the changed control, including the empty and error states that screen already has. A single screenshot is not the check.
- New or resized panels use `web/src/ui/Splitter.tsx` and `web/src/ui/layout.ts`.
- New chrome strings go in `web/src/i18n/pt-BR.ts`. Circuit text comes from the core.

The SPK-7 frame-rate gate is measured on the Windows notebook. Do not claim it passed from this run.

## Pull request

Use `.github/pull_request_template.md`. English. Acceptance criteria point at a test name or a CI run. Dependencies added: `None` when there are none.
