# LABZ

LABZ is a desktop circuit lab and simulator for Windows 10/11. This repository is a fresh restart of that project. The host requires the .NET 10 runtime and the WebView2 Runtime.

## Architecture

The C# .NET core that runs on the PC is the single source of truth. It owns units, the circuit model, the circuit engine, and ngspice integration.

The user interface is a React + TypeScript web app (HTML/CSS) hosted in WebView2. The UI never owns circuit state. It sends intents to the core and renders the state, and the patches, that the core returns, through a versioned message contract.

Do not put circuit truth, solver results, or project persistence in the web app. The host and the web UI are adapters around the core.

The host's job is to create the window, host WebView2, and relay messages between the web UI and the core. Keep that shell thin.

This restart adopts React + TypeScript in WebView2 as the product UI. The v0 XAML editor does not return unless a future pull request decides otherwise. The M1.5 decision note on `spike/webview-editor` stays as reference, including the fps gate and the message contract, but its provisional recommendation to keep the XAML editor is superseded by this restart.

### CORE-7

Libraries under `core/`, and any bridge or message-contract assembly, must not reference WPF, WinForms, `System.Windows`, or WebView2. Only `host/` may reference those types. `tests/Labz.Architecture.Tests` enforces this rule and fails if it does not reference a project under `core/`.

## Layout

- `core/` — C# units, circuit model, engine, the bridge (message contract), and later ngspice integration
- `host/` — WPF shell that hosts WebView2
- `web/` — React + TypeScript UI
- `schemas/` — versioned message-contract schemas, fixtures, and committed generated TypeScript types
- `tests/` — automated .NET tests (web tests live next to the code in `web/`)
- `tools/` — repository tooling, such as the CI attribution guard

Keep the contract between `core/` and `web/` versioned and explicit. Schemas, fixtures, and generated TypeScript types are shared between C# and the web UI, committed to the repo, and checked in CI so they stay up to date. Changes that break the contract belong in their own pull request, with tests.

## Toolchain

- The SDK is .NET 10, pinned to `10.0.100` in `global.json`, with `rollForward` set to `latestFeature`.
- The app runs on Windows 10 or 11 with the WebView2 Runtime.
- CI runs on `windows-2025` (`.github/workflows/ci.yml`), with `global-json-file` for the SDK pin and Node from `web/.nvmrc`.
- `global.json` also selects Microsoft.Testing.Platform as the `dotnet test` runner.

## Previous work

The previous codebase lives on `archive/v0-main`. The WebView2 editor spike lives on `spike/webview-editor`. Both are reference only. Do not merge them as-is, and do not copy from them without understanding why the code still fits this architecture.

## Workflow

- Always work on a new branch and open a pull request to `main`.
- Never commit directly to `main`.
- Never force-push to `main`.
- One part per PR, reviewable commit by commit.
- Write or update tests with the change they cover.
- Every panel of the editor screen uses the shared splitter (`web/src/ui/Splitter.tsx` and `web/src/ui/layout.ts`): it resizes by dragging its border, remembers its size, and keeps the schematic usable.
- Commit messages, pull request text, the README, and code comments are in English.
- User-facing app text is in Brazilian Portuguese (pt-BR).
- Never add `Co-authored-by` trailers or any AI, Cursor, or Claude attribution to commits or pull requests.
- Never commit secrets.
- Do not add a dependency without stating the reason in the pull request.
- Keep performance in mind. Aim for a 500-component schematic to stay smooth, ideally near 60 fps. The real acceptance gate, from SPK-7 in the M1.5 decision note on `spike/webview-editor`, is 95% of frames at 30 fps or more during a drag, measured on Sérgio's Windows notebook while it is plugged in and set to maximum-performance mode ("Melhor desempenho"). Do not treat 60 fps as the gate, and do not claim that the spike passed at 60 fps.

Name branches after the work they contain, for example `feat/...`, `fix/...`, or `chore/...`. Open the pull request as soon as the change is ready for review, and do not merge your own work until review says it is ready.

## Testing

Every behavior change should come with tests in the same pull request. Prefer tests at the core and contract layers, where they stay fast and independent of the UI. UI tests are welcome when they protect a user-visible path, but they do not replace core tests.

If a change is hard to test, simplify the design before adding broad mocks.

## Performance

The editor and solver path should stay usable on a typical Windows PC. Aim for a 500-component schematic to stay smooth, ideally near 60 fps. The M1.5 spike acceptance gate (SPK-7) is 95% of frames at 30 fps or more during a drag, measured on the Windows notebook in maximum-performance mode. Avoid work on the UI thread that can wait, and keep message payloads and redraws cheap enough to hold that gate as the schematic grows.

## Notes for Claude Code

Read this file before making changes. Prefer a thin, testable core and a UI that stays easy to replace. When in doubt, preserve the core as the source of truth and keep the message contract stable.
