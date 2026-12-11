---
name: evidence-first-debug
description: "Use when fixing a LABZ bug, a failing test, a wrong solver or simulation result, or a UI that does not match the core. Requires a minimal repro and a failing test before the patch. Do not use for a new feature."
---

# Evidence first

Fix the cause. Do not mask the symptom.

## Reproduce

Find the smallest command or fixture that fails. Prefer an existing test over a new story.

- Web, from `web/`: `npm test -- src/editor/store.test.ts` (use the real file).
- Core or bridge, from the root: `dotnet test tests/Labz.Core.Tests -c Release` (use the project that owns the bug: `Labz.Core.Tests`, `Labz.Bridge.Tests`, `Labz.Modules.Circuits.Tests`, `Labz.Assistant.Tests`, `Labz.Spice.Tests`, `Labz.Host.Tests`).
- A log file, not a source file: `node tools/log-scan/scan-logs.mjs <folder>`. That scan is PKG-2. It does not replace the failing test.

Read the failure output before editing. Quote the assertion or the exception in the notes you keep for the pull request. If you cannot reproduce it, say so and stop. Do not patch a guess.

## Failing test first

Add or tighten a test at the layer that owns the bug. Core and contract tests are the default. UI tests are extra when the bug is what the screen shows.

- .NET tests live in `tests/` and use xUnit. Follow the existing method names in that project.
- Web tests live next to the code and run with `vitest` (`npm test` in `web/`).
- Contract bugs use a fixture under `schemas/fixtures/` plus the bridge test that already loads fixtures.

Run that test and confirm it fails for the reason you think. Then change the implementation.

## The fix

The core owns circuit truth, solver results, and project files. If the UI disagrees with the core, fix the rendering or the intent it sent. Do not store a second result in `web/`.

Do not:

- catch and ignore the error
- skip, delete, or loosen the test that caught it
- special-case one sample value
- hide the failure behind a broader timeout or a retry

Run the narrow test again, then `node tools/pre-pr/check.mjs` from the root. Follow `.cursor/skills/verify-before-pr/SKILL.md` before the pull request.
