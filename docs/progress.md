# Part 4 progress (R6: Grok assistant)

Branch: `feat/p4-grok-assistant`. Plan: `docs/restart-plan.md` (R6 and §3 global rules). Parts 1–3 are merged (#12, #15, #16); their notebook checks stay in those PRs and `docs/regression-checklist.md`.

## Decisions for this part
- xAI docs re-checked on 2026-12-07: `grok-4.3` is active ($1.25 / $2.50 per 1M tokens, 1M context, structured outputs). It stays the default. `grok-4.7` is the flagship ($2 / $6, 500k context) and is offered as the option for complex cases.
- Endpoint: the Responses API (`POST https://api.x.ai/v1/responses`), `store: false`, JSON-schema structured output.
- New core project `core/Labz.Assistant` (xAI client, prompts, explain payload, number check). Proposal reading and auto-layout live in `Labz.Modules.Circuits`. The bridge runs assistant work in the background, like simulation.
- The key comes from Configurações (protected with Windows DPAPI by the host, behind `ISecretProtector`) or `XAI_API_KEY`. It goes web → core once and never core → web. CI uses only fake HTTP handlers.
- `settings.json` is merged per setting (`autosaveMinutes`, `assistantModel`), so one setting never drops another.

## Acceptance IDs
- Done: AI-1, AI-2, AI-3, AI-4, AI-5, AI-6, AI-7, AI-8, BRG-6 (CI, mocks and fixtures only).
- Notebook (Sérgio): AI-9, one real explain flow, offline mode. Steps in `docs/regression-checklist.md` → "Assistente (Grok)". Status: notebook: pending.

## Evidence
- AI-1, BRG-6: `AssistantBridgeTests.The_key_never_reaches_logs_files_requests_or_the_web`, `The_repository_holds_no_key`, `HostWiringTests.The_key_is_stored_protected_by_dpapi_and_read_back`, web `SettingsDialog.test.tsx`, `AssistantPanel.test.tsx` ("the web never talks to xAI"), contract fixtures in `schemas/fixtures/bridge.v1`.
- AI-2: `ProposalReaderTests` (fixtures), `AssistantBridgeTests.An_idea_is_retried_once_then_accepted_as_a_new_project`, `Two_refused_ideas_show_the_reasons_and_change_nothing`, `ExplainAndRetryTests`.
- AI-3: `ProposalReaderTests` (invalid fixtures with pt-BR reasons).
- AI-4: `AutoLayoutTests`.
- AI-5: `AssistantBridgeTests.The_ref1_explain_request_matches_the_golden_file` (`tests/Labz.Bridge.Tests/golden/explain-ref1.json`).
- AI-6: `NumberCheckTests`, the bridge change test, web `AssistantPanel.test.tsx` (badge with icon and words).
- AI-7: `AcceptProposalTests`, `AssistantBridgeTests.A_change_is_rejected_without_a_trace_or_accepted_as_one_undo_step`, `A_change_on_an_edited_value_is_stale`.
- AI-8: `XaiClientTests`, `AssistantBridgeTests.A_failure_gives_a_ptbr_status_and_the_app_keeps_working`, `With_no_key_nothing_is_sent_and_the_app_keeps_working`, `Without_assistant_options_the_assistant_is_off`.

## Slices
1. Branch, this note, draft PR. Done.
2. Units: parse a quantity whose dimension comes from its unit. Done.
3. Proposal schemas and fixtures. Done.
4. Proposal readers with full reject (AI-2, AI-3). Done.
5. Auto-layout (AI-4). Done.
6. Editor batch apply and grok history (AI-7 core). Done.
7. `Labz.Assistant`: client, prompts, explain payload, number check (AI-5, AI-6, AI-8 core). Done.
8. Contract messages, fixtures, generated types (BRG-6). Done.
9. Bridge: settings, credential store, assistant service (AI-1, AI-7, AI-8). Done.
10. Host: DPAPI and wiring. Done.
11. Web: Configurações and the Assistente panel. Done.
12. Docs (`docs/assistant.md`, README, regression checklist), checks, PR ready. Done.

## CI fix (2026-12-08)
CI run 47890016983 failed `The_ref1_explain_request_matches_the_golden_file`: on the Windows CI checkout the raw-string prompts had CRLF line endings, so the request body held `\r\n` where the golden file has `\n`. The prompts are now normalized to LF (`AssistantPrompts.Lf`); the golden file is unchanged. Regression: `ExplainAndRetryTests.Prompts_end_lines_with_lf_whatever_the_source_line_endings`, also checked locally with the prompts file converted to CRLF.

## Next step
Part 4 is complete in code. Sérgio runs the notebook checks (AI-9, one real explain flow, offline mode) with his own key.

## Deferred fixes from Parts 2–4 (2026-12-09)
Branch `fix/deferred-p2-p4`. Every P2 and P3 left by the reviews of #15, #16 and #17, plus the UX requests (resizable panels, `.ac` messages, `.dc` legend), is fixed with its own commit and tests. The item list, the commit of each item, the checkpoint runs and the pt-BR manual checks for Sérgio are in `docs/final-fixes-progress.md`; the new notebook checks are in `docs/regression-checklist.md`.
