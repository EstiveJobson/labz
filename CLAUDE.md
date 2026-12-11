# LABZ

Read and follow [AGENTS.md](AGENTS.md) before making changes. It is the always-on standard for Claude Code and Grok Build. Do not copy those rules into this file.

On-demand skills live in `.cursor/skills/`. Read the matching `SKILL.md` when the work fits, and do not load the others up front:

- `.cursor/skills/verify-before-pr/SKILL.md` — before a commit or a pull request
- `.cursor/skills/evidence-first-debug/SKILL.md` — when fixing a bug
- `.cursor/skills/grounded-feature-slice/SKILL.md` — when adding a feature

`node tools/pre-pr/check.mjs` is the pre-PR command (secret scan, then web lint and typecheck). Claude Code runs the secret half from `.claude/settings.json` before Edit, Write, and shell tools. Grok Build runs the same script from `.cursor/hooks.json`.
