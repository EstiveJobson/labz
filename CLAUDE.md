# LABZ

LABZ is a desktop circuit lab and simulator for Windows. This repository is a fresh restart of that project.

## Architecture

The C# .NET core that runs on the PC is the single source of truth. It owns units, the circuit model, the circuit engine, and ngspice integration.

The user interface is a React + TypeScript web app (HTML/CSS) hosted in WebView2. The UI never owns circuit state. It sends intents to the core and renders the state and patches the core returns, through a versioned message contract.

Do not put circuit truth, solver results, or project persistence in the web app. The host and the web UI are adapters around the core.

The host's job is to create the window, host WebView2, and relay messages between the web UI and the core. Keep that shell thin.

## Planned layout

These directories are the intended shape of the restart. They do not exist yet.

- `core/` — C# units, circuit model, engine, and ngspice integration
- `host/` — WPF or WinForms shell that hosts WebView2
- `web/` — React + TypeScript UI
- `tests/` — automated tests

Keep the contract between `core/` and `web/` versioned and explicit. Changes that break the contract belong in their own pull request, with tests.

## Previous work

The previous codebase lives on `archive/v0-main`. The WebView2 editor spike lives on `spike/webview-editor`. Both are reference only. Do not merge them as-is, and do not copy from them without understanding why the code still fits this architecture.

## Workflow

- Always work on a new branch and open a pull request to `main`.
- Never commit directly to `main`.
- Never force-push to `main`.
- Keep pull requests small and focused.
- Write or update tests with the change they cover.
- Commit messages, pull request text, the README, and code comments are in English.
- User-facing app text is in Brazilian Portuguese (pt-BR).
- Never add `Co-authored-by` trailers or any AI, Cursor, or Claude attribution to commits or pull requests.
- Never commit secrets.
- Do not add a dependency without stating the reason in the pull request.
- Keep performance in mind. The spike target is 500 components at 60 fps.

Name branches after the work they contain, for example `feat/...`, `fix/...`, or `chore/...`. Open the pull request as soon as the change is ready for review, and do not merge your own work until review says it is ready.

## Testing

Every behavior change should come with tests in the same pull request. Prefer tests at the core and contract layers, where they stay fast and independent of the UI. UI tests are welcome when they protect a user-visible path, but they do not replace core tests.

If a change is hard to test, simplify the design before adding broad mocks.

## Performance

The editor and solver path should stay usable on a typical Windows PC. The spike target is 500 components at 60 fps. Avoid work on the UI thread that can wait, and keep message payloads and redraws cheap enough to hold that target as the schematic grows.

## Notes for Claude Code

Read this file before making changes. Prefer a thin, testable core and a UI that stays easy to replace. When in doubt, preserve the core as the source of truth and keep the message contract stable.
