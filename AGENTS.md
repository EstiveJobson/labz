# LABZ

LABZ is a Windows 10/11 desktop circuit lab. The C# core is the source of truth. A React + TypeScript UI runs in WebView2 inside a thin WPF host. The UI sends intents and renders the state the core returns. It does not own circuit truth, solver results, or project persistence.

The product UI is the React app in WebView2. The v0 XAML editor does not return unless a future pull request decides otherwise.

## Stack

- .NET 10 SDK, pinned in `global.json` (`10.0.100`, `rollForward: latestFeature`). `dotnet test` uses Microsoft.Testing.Platform.
- Node.js from `web/.nvmrc`. The web app is npm only (`web/package-lock.json`). There is no root `package.json` and no pnpm or yarn lockfile.
- WebView2 Runtime on Windows. CI is `windows-2025` (`.github/workflows/ci.yml`).

## Commands

From `web/`:

- `npm ci` — install
- `npm run dev` — Vite dev server
- `npm run lint` — `eslint src scripts`
- `npm run typecheck` — `tsc --noEmit`
- `npm test` — `vitest run`
- `npm run build` — `tsc --noEmit` and `vite build` (the host copies `web/dist`)
- `npm run gen:types` — regenerate contract types
- `npm run check:generated` — fail when generated types are stale

From the repository root:

- `node --test "tools/**/*.test.mjs"` — tool tests
- `node tools/pre-pr/check.mjs` — secret-scan the branch diff, then `npm run lint` and `npm run typecheck` in `web/`
- `dotnet build -c Release` — after `npm run build` in `web/` (a Release host build fails without `web/dist`)
- `dotnet test -c Release`
- `dotnet run --project host/Labz.Host -c Release` — run the app on Windows
- `node tools/package/package.mjs` — release zip, after the web build
- `node tools/log-scan/scan-logs.mjs <folder>` — PKG-2 log scan

## Layout

- `core/` — `Labz.Core`, `Labz.Bridge`, `Labz.Modules.Circuits`, `Labz.Spice`, `Labz.Assistant`. No WPF, WinForms, `System.Windows`, or WebView2 (CORE-7).
- `host/` — `Labz.Host`. The only project that may reference WPF or WebView2.
- `web/` — React UI. `src/bridge` (contract client), `src/editor` (store fed by the core), `src/canvas` (schematic), `src/ui` (panels), `src/i18n/pt-BR.ts` (UI catalog).
- `schemas/` — versioned message contract, fixtures, and committed generated TypeScript types.
- `tests/` — .NET tests. `tests/Labz.Architecture.Tests` enforces CORE-7 and fails if it does not reference a project under `core/`.
- `tools/` — attribution guard, log scan, packaging, and the pre-PR check.
- `docs/` — design, decisions, and engine notes. `archive/v0-main` is a reference branch only.

## Git

- Work on a new branch and open a pull request to `main`. Never commit directly to `main`. Never force-push to `main`.
- Name the branch for the work (`feat/...`, `fix/...`, `chore/...`). One part per pull request. Open it when it is ready for review, and do not merge it yourself.
- Every behavior change ships with tests in the same pull request. Prefer core and contract tests. Use `.github/pull_request_template.md`.
- Do not add a dependency without stating why in the pull request.

## Language

- English for code, comments, commits, pull requests, docs, and these rules.
- Brazilian Portuguese (pt-BR) for user-facing UI text. Chrome strings live in `web/src/i18n/pt-BR.ts`. Circuit messages come from the core, already in pt-BR.

## Hard boundaries

- Never commit secrets or `.env` files. `.env.example` is the only dotenv name that may be committed. The xAI key stays in DPAPI or `XAI_API_KEY`, never in the repo, logs, or project files.
- Never add a `Co-authored-by` trailer, or any AI, Cursor, or Claude attribution, in commits, pull requests, or code.
- Do not put circuit truth, solver results, or project persistence in `web/`.
- Only `host/` may reference WPF, WinForms, `System.Windows`, or WebView2.
- A change that breaks the message contract is its own pull request and bumps the contract version.
- Every editor panel uses the shared splitter (`web/src/ui/Splitter.tsx`, `web/src/ui/layout.ts`).
- Aim for a 500-component schematic to stay smooth. 60 fps is not the gate. The gate is 95% of frames at 30 fps or more during a drag, measured on the Windows notebook while it is plugged in and set to maximum-performance mode. Do not claim that gate passed from another run.

On-demand procedures, not loaded up front: `.cursor/skills/verify-before-pr`, `.cursor/skills/evidence-first-debug`, `.cursor/skills/grounded-feature-slice`.
