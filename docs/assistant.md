# Grok assistant (R6)

Grok turns an idea into a circuit proposal the user reviews, explains the engine's results, and proposes value changes that the engine then recalculates. Grok never computes (G4): every number LABZ shows comes from the engine, and numbers in Grok's text that match no engine result are marked "não verificado".

## Where the code lives

| Part | Place |
| --- | --- |
| xAI client, model list, system prompts, explain payload, number check, one-retry loop | `core/Labz.Assistant` |
| Proposal schemas | `schemas/circuit-proposal.v0.json`, `schemas/change-proposal.v0.json`, fixtures in `schemas/fixtures/` |
| Proposal readers (full reject, pt-BR reasons), auto-layout, history entries | `core/Labz.Modules.Circuits/Assistant`, `core/Labz.Modules.Circuits/Drawing/AutoLayout.cs` |
| Background requests, settings, credential store, `decideProposal` | `core/Labz.Bridge` (`AssistantService`, `CredentialStore`, `SettingsFile`, `BridgeDispatcher`) |
| DPAPI | `host/Labz.Host/DpapiProtector.cs` |
| Assistente panel, Configurações dialog | `web/src/assistant`, `web/src/settings` |

The web never calls xAI. The page's CSP keeps `connect-src 'none'`, and a test checks that no web source calls `fetch` or names an xAI address.

## Model and prices

Checked against the xAI docs on 2026-12-07:

| Model | Use | Price per 1M tokens (in / out) | Context |
| --- | --- | --- | --- |
| `grok-4.3` | Default | US$1.25 / US$2.50 (doubled above 200k tokens; cached input US$0.20) | 1M |
| `grok-4.7` | Configurações option for complex cases | US$2 / US$6 (cached input US$0.50) | 500k |

LABZ calls the Responses API (`POST https://api.x.ai/v1/responses`) with `store: false` and a strict JSON-schema output format. A REF-1 question sends about 44 KB of JSON (`tests/Labz.Bridge.Tests/golden/explain-ref1.json`), roughly 12k input tokens.

Each call has a 60 s timeout. These failures each show a pt-BR status, and design, calculation and simulation keep working:

- no key: no call is made at all;
- no network;
- 401 or 403;
- 402 (no credits);
- 429;
- a timeout;
- a 5xx or an unexpected body.

## The key

- Typed once in Configurações, in a password field that is cleared as soon as it is sent. It travels web → core once. The core never sends it back: `assistantStatus` says only where the key comes from (`stored`, `environment` or `none`). This is BRG-6.
- Stored as bytes protected with Windows DPAPI for the current user, with a fixed extra entropy, in `%LOCALAPPDATA%\LABZ\assistant.credential`. Only that Windows account on that PC can read it back.
- A stored key wins over the `XAI_API_KEY` environment variable. "Apagar chave gravada" removes the file.
- The key appears only in the `Authorization` header. It is never in:
  - logs, which hold event codes such as `assistant.request.question` and `assistant.failed.ratelimited`;
  - the project file or autosave copies;
  - `settings.json`, which holds `autosaveMinutes` and `assistantModel`;
  - request bodies;
  - messages to the web.
- AI-1 tests check all of the above. The tests build a fake key at run time, and CI scans the repository for anything key-like.

## Flows

### Idea → circuit (old flow F1)

1. The user types an idea. The system prompt (`AssistantPrompts.Idea`) lists every library part with its pins and parameters, taken from `ComponentLibrary`. It tells Grok to choose parts and values only and never to compute results.
2. Grok answers in `circuit-proposal.v0`. `CircuitProposalReader` checks the answer in the order of old SPEC §7.4:
   - the JSON parses;
   - it matches the schema;
   - every type is known;
   - every parameter parses with the right dimension;
   - every pin exists and is used once;
   - there is exactly one ground net, named `0`, holding the ground pins (in the project, the net gets a fresh id, since ground comes only from the Terra component);
   - then the circuit validator: floating parts, source loops, unconnected pins and sane ranges.

   Any failure refuses the whole proposal, with pt-BR reasons.
3. On refusal, the reasons go back to Grok once (D6). If the second answer is refused too, the panel shows the reasons and nothing changes.
4. A valid proposal is shown as a card. Its values are "não verificado" until the engine calculates them (D5). **Aceitar** opens it as a new project:
   - placed by `AutoLayout`;
   - with the idea saved;
   - with a history entry whose source is `grok`.

   It asks first if the open project has unsaved changes.

### Question → explanation and changes

1. The engine calculates a snapshot of the open project. The request (`AssistantService.QuestionRequest`) carries:
   - the question;
   - the project without layout;
   - every engine result as `{resultId, value, unit, display, formula}`, sorted by id;
   - the engine's warnings.

   The system prompt has the rule of old SPEC §7.3 word for word: "Never compute numbers. Quote only values from `results`, citing their resultId. If a needed number is missing, ask the app to compute it."
2. Grok answers in `change-proposal.v0`: an explanation and zero or more `{target, from, to, reason}` changes.
3. `NumberCheck` splits the explanation into segments. A number with a unit is compared with engine results of the same dimension, and a bare number with any result, within 0.5% in SI. A match is shown with its `resultId`. A number that matches nothing is marked "não verificado" with an icon and the words (AI-6).
4. Changes are checked as a whole:
   - the target exists;
   - the new value parses;
   - `from` matches the project;
   - the changed circuit still validates.

   **Aceitar** reads the answer again against the project as it is now. If a value changed in the meantime, the proposal is refused as stale. It is also stale when the circuit is no longer the one Grok saw: each change proposal keeps the project id and a SHA-256 fingerprint of the circuit without its layout (`CircuitFingerprint`: components, parameters, the pins each net joins and the usage profiles). Moving or rotating parts keeps it acceptable; any other edit, or opening or starting another project, does not. Loading a project forgets every pending proposal, and the web drops the card when the document id changes (PR17-P2-1). Otherwise it applies every change as one undo step, writes history entries with source `grok`, and the engine recalculates. **Recusar** changes nothing: same revision, same file.

## Reviewing the prompts

The prompts are in `core/Labz.Assistant/AssistantPrompts.cs`. They are English, for the model, and ask Grok to write everything the user reads in Brazilian Portuguese. The exact request body of a REF-1 question is committed in `tests/Labz.Bridge.Tests/golden/explain-ref1.json` (AI-5). To rewrite it after an intended change, run the bridge tests with `LABZ_UPDATE_GOLDEN=1`.

## Manual checks

AI-9, one real explain flow and the offline mode need Sérgio's key and the internet. They are in `docs/regression-checklist.md` under "Assistente (Grok)".
