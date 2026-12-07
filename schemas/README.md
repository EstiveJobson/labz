# schemas

Versioned contracts shared by the C# core and the web UI. The JSON Schema files are the source of truth.

## `bridge.v1.json`

The message contract between the web UI and the core. Every message is `{ "v": 1, "type", "id", "replyTo?", "payload" }`.

- Commands go from the web UI to the core: `ping`.
- Events go from the core to the web UI: `pong`, `error`.
- The `error` event carries one of `malformed_json`, `unknown_type`, `wrong_version`, `schema_invalid` or `invalid_action`, and a pt-BR message that is ready to show.
- Both sides refuse messages larger than 64 KiB (65,536 UTF-8 bytes). The limit lives in `bridge.limits.json`, which C# and TypeScript tests both read.

Additive changes (a new message type or a new optional field) keep `v: 1`. Breaking changes bump `v` and go in their own pull request, with tests.

## Fixtures

`fixtures/bridge.v1/valid/` has one valid message per type. `fixtures/bridge.v1/invalid/` has messages the core must refuse. `invalid/expected.json` lists, for each invalid file, the error code, the `replyTo` and the pt-BR message the core must send back, and whether the file parses as JSON but fails the schema (`failsSchema`). C# and TypeScript tests both read these files.

## Generated TypeScript

`generated/bridge.v1.ts` is generated from `bridge.v1.json` by `web/scripts/gen-types.mjs`. Do not edit it by hand. Run `npm run gen:types` in `web/` after changing the schema. CI runs `npm run check:generated` and fails if the committed file is stale.
