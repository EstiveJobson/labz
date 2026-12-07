# Part 4 progress (R6: Grok assistant)

Branch: `feat/p4-grok-assistant`. Plan: `docs/restart-plan.md` (R6 and §3 global rules). Parts 1–3 are merged (#12, #15, #16); their notebook checks stay in those PRs and `docs/regression-checklist.md`.

## Decisions for this part
- xAI docs re-checked on 2026-12-07: `grok-4.3` is active ($1.25 / $2.50 per 1M tokens, 1M context, structured outputs). It stays the default. `grok-4.7` is the flagship ($2 / $6, 500k context) and is offered as the option for complex cases.
- Endpoint: the Responses API (`POST https://api.x.ai/v1/responses`), `store: false`, JSON-schema structured output.
- New core project `core/Labz.Assistant` (xAI client, prompts, explain payload, number check). Proposal reading and auto-layout live in `Labz.Modules.Circuits`. The bridge runs assistant work in the background, like simulation.
- The key comes from Configurações (protected with Windows DPAPI by the host, behind `ISecretProtector`) or `XAI_API_KEY`. It goes web → core once and never core → web. CI uses only fake HTTP handlers.

## Acceptance IDs
- Done: none yet.
- Remaining: AI-1, AI-2, AI-3, AI-4, AI-5, AI-6, AI-7, AI-8, BRG-6.
- Notebook (Sérgio): AI-9, one real explain flow, offline mode.

## Slices
1. Branch, this note, draft PR. **(in progress)**
2. Units: parse a quantity whose dimension comes from its unit.
3. Proposal schemas and fixtures.
4. Proposal readers with full reject (AI-2, AI-3).
5. Auto-layout (AI-4).
6. Editor batch apply and grok history (AI-7 core).
7. `Labz.Assistant`: client, prompts, explain payload, number check (AI-5, AI-6, AI-8 core).
8. Contract messages, fixtures, generated types (BRG-6).
9. Bridge: settings, credential store, assistant service (AI-1, AI-7, AI-8).
10. Host: DPAPI and wiring.
11. Web: Configurações and the Assistente panel.
12. Docs, checks, PR ready.

## Next step
Slice 2.
