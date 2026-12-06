import { readFileSync, readdirSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { Ajv2020 } from 'ajv/dist/2020.js';
import { describe, expect, it } from 'vitest';
import type { BridgeMessage, CoreErrorEvent, PingCommand, PongEvent } from '../../../schemas/generated/bridge.v1';

const schemasDir = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..', '..', 'schemas');
const fixturesDir = path.join(schemasDir, 'fixtures', 'bridge.v1');
const schema = JSON.parse(readFileSync(path.join(schemasDir, 'bridge.v1.json'), 'utf8')) as object;
const validate = new Ajv2020({ allErrors: true, strict: false }).compile(schema);

const read = (...parts: string[]) => readFileSync(path.join(fixturesDir, ...parts), 'utf8');

// Typed copies of the valid fixtures. `satisfies` fails typecheck if the generated types drift from the fixtures.
const typedValid = {
  'ping.json': { v: 1, type: 'ping', id: 'web-1', payload: {} } satisfies PingCommand,
  'pong.json': {
    v: 1,
    type: 'pong',
    id: 'core-1',
    replyTo: 'web-1',
    payload: { coreVersion: '0.1.0', contractVersion: 1 },
  } satisfies PongEvent,
  'error.json': {
    v: 1,
    type: 'error',
    id: 'core-2',
    replyTo: 'web-2',
    payload: { code: 'unknown_type', message: 'O tipo de mensagem "explode" não faz parte do contrato.' },
  } satisfies CoreErrorEvent,
} satisfies Record<string, BridgeMessage>;

interface Expectation {
  code: CoreErrorEvent['payload']['code'];
  replyTo: string | null;
  failsSchema: boolean;
  message: string;
}

const expected = JSON.parse(read('invalid', 'expected.json')) as Record<string, Expectation>;

describe('bridge.v1 fixtures', () => {
  it('has a typed copy of every valid fixture, and each matches the schema', () => {
    const files = readdirSync(path.join(fixturesDir, 'valid')).sort();
    expect(files).toEqual(Object.keys(typedValid).sort());

    for (const [file, typed] of Object.entries(typedValid)) {
      const fixture: unknown = JSON.parse(read('valid', file));
      expect(fixture).toEqual(typed);
      expect(validate(fixture), `${file}: ${JSON.stringify(validate.errors)}`).toBe(true);
    }
  });

  it('lists every invalid fixture in expected.json', () => {
    const files = readdirSync(path.join(fixturesDir, 'invalid')).filter((file) => file !== 'expected.json');
    expect(files.sort()).toEqual(Object.keys(expected).sort());
  });

  it.each(Object.entries(expected))('%s is refused as described', (file, expectation) => {
    const text = read('invalid', file);
    expect(expectation.message.length).toBeGreaterThan(0);
    if (expectation.failsSchema) {
      expect(validate(JSON.parse(text))).toBe(false);
    }
    if (file.endsWith('.txt')) {
      expect(() => JSON.parse(text)).toThrow();
    }
  });
});
