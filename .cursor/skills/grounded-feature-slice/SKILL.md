---
name: grounded-feature-slice
description: "Use when adding a user-visible LABZ feature. Scopes one vertical slice across the core, the message contract, and the web UI, with an explicit out-of-scope list and checks that prove it is done. Do not use for a repo-wide rewrite."
---

# One slice

Ship one user-visible outcome. Name what you will not change.

## Scope

Write three short lines before editing:

- Outcome: what the person can do when this slice is done.
- In scope: the existing path you will extend. Core behavior in `core/`. A new intent or event goes through `schemas/` and `core/Labz.Bridge`, then the web client in `web/src/bridge`. The screen renders core state (`web/src/editor`, `web/src/ui`, `web/src/canvas`). It does not compute circuit results.
- Out of scope: name the neighboring work you will leave undone (solver changes, a contract version bump, unrelated panels, a new dependency).

`archive/v0-main` and `spike/webview-editor` are reference only. Do not copy from them unless the current layout still calls for that shape.

Match the project that already owns the behavior:

- Units, project file, engine: `core/Labz.Core` and `tests/Labz.Core.Tests`.
- Components, validator, DC solver: `core/Labz.Modules.Circuits` and `tests/Labz.Modules.Circuits.Tests`.
- Messages: `schemas/bridge.v1.json`, fixtures, `core/Labz.Bridge`, `tests/Labz.Bridge.Tests`.
- ngspice: `core/Labz.Spice` and `tests/Labz.Spice.Tests`.
- Assistant: `core/Labz.Assistant` and `tests/Labz.Assistant.Tests`.
- Window and WebView2: `host/Labz.Host` only. `core/` must not reference WPF, WinForms, `System.Windows`, or WebView2.

## UI rules for this slice

- Chrome strings in `web/src/i18n/pt-BR.ts` (pt-BR). Code, tests, and the pull request stay in English.
- A new editor panel uses `web/src/ui/Splitter.tsx` and `web/src/ui/layout.ts`.
- Do not add a dependency unless the pull request says why.

## Done

All of these are true:

- A core or contract test fails before the behavior exists and passes after. Add a web test when the slice changes what the screen shows.
- `schemas/` edits pass `npm run check:generated` in `web/`. Commit generated types with the schema.
- `node tools/pre-pr/check.mjs` exits 0.
- The out-of-scope list is still untouched.
- Follow `.cursor/skills/verify-before-pr/SKILL.md` before opening the pull request.

A change that breaks the message contract is not part of this slice. It is its own pull request.
