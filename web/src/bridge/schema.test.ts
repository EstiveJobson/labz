import { readdirSync, readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import Ajv2020 from 'ajv/dist/2020';
import { expect, test } from 'vitest';
import addComponentFixture from '../../../schemas/fixtures/bridge/valid/add-component.json';
import connectPinsFixture from '../../../schemas/fixtures/bridge/valid/connect-pins.json';
import deleteComponentFixture from '../../../schemas/fixtures/bridge/valid/delete-component.json';
import deleteWireFixture from '../../../schemas/fixtures/bridge/valid/delete-wire.json';
import errorFixture from '../../../schemas/fixtures/bridge/valid/error.json';
import moveComponentFixture from '../../../schemas/fixtures/bridge/valid/move-component.json';
import requestSolveFixture from '../../../schemas/fixtures/bridge/valid/request-solve.json';
import solveResultFixture from '../../../schemas/fixtures/bridge/valid/solve-result.json';
import stateChangedFixture from '../../../schemas/fixtures/bridge/valid/state-changed.json';
import statePatchFixture from '../../../schemas/fixtures/bridge/valid/state-patch.json';
import type {
  AddComponent,
  BridgeMessage,
  ConnectPins,
  DeleteComponent,
  DeleteWire,
  Error as ErrorMessage,
  MoveComponent,
  RequestSolve,
  SolveResult,
  StateChanged,
  StatePatch,
} from './generated/bridge';

const here = dirname(fileURLToPath(import.meta.url));
const fixtures = join(here, '../../../schemas/fixtures/bridge');
const schemaPath = join(here, '../../../schemas/bridge.v1.json');

const addComponent = {
  v: 1,
  type: 'addComponent',
  id: 'cmd-add',
  payload: { componentType: 'resistor', x: 100, y: 80 },
} as const satisfies AddComponent;

const moveComponent = {
  v: 1,
  type: 'moveComponent',
  id: 'cmd-move',
  payload: { componentId: 'R1', x: 140, y: 80 },
} as const satisfies MoveComponent;

const deleteComponent = {
  v: 1,
  type: 'deleteComponent',
  id: 'cmd-delete',
  payload: { componentId: 'R1' },
} as const satisfies DeleteComponent;

const connectPins = {
  v: 1,
  type: 'connectPins',
  id: 'cmd-connect',
  payload: {
    from: { componentId: 'R1', pin: '2' },
    to: { componentId: 'V1', pin: '+' },
  },
} as const satisfies ConnectPins;

const deleteWire = {
  v: 1,
  type: 'deleteWire',
  id: 'cmd-unwire',
  payload: { wireId: 'N1' },
} as const satisfies DeleteWire;

const requestSolve = {
  v: 1,
  type: 'requestSolve',
  id: 'cmd-solve',
  payload: {},
} as const satisfies RequestSolve;

const stateChanged = {
  v: 1,
  type: 'stateChanged',
  id: 'evt-state',
  replyTo: 'cmd-add',
  payload: {
    components: [
      {
        id: 'R1',
        type: 'resistor',
        x: 100,
        y: 80,
        rotation: 0,
        label: 'R1',
        params: [
          { name: 'resistance', display: '1 kΩ' },
          { name: 'powerRating', display: '0,25 W' },
        ],
        pins: [
          { name: '1', x: 60, y: 80 },
          { name: '2', x: 140, y: 80 },
        ],
      },
    ],
    wires: [
      {
        id: 'N1',
        netId: 'N1',
        endpoints: [
          { componentId: 'R1', pin: '2' },
          { componentId: 'V1', pin: '+' },
        ],
        points: [
          { x: 140, y: 80 },
          { x: 200, y: 80 },
        ],
      },
    ],
    nets: [
      {
        id: 'N1',
        connections: [
          { componentId: 'R1', pin: '2' },
          { componentId: 'V1', pin: '+' },
        ],
      },
    ],
    problems: [],
  },
} as const satisfies StateChanged;

const statePatch = {
  v: 1,
  type: 'statePatch',
  id: 'evt-patch',
  replyTo: 'cmd-move',
  payload: {
    components: [
      {
        id: 'R1',
        type: 'resistor',
        x: 140,
        y: 80,
        rotation: 0,
        label: 'R1',
        params: [{ name: 'resistance', display: '1 kΩ' }],
        pins: [
          { name: '1', x: 100, y: 80 },
          { name: '2', x: 180, y: 80 },
        ],
      },
    ],
  },
} as const satisfies StatePatch;

const solveResult = {
  v: 1,
  type: 'solveResult',
  id: 'evt-solve',
  replyTo: 'cmd-solve',
  payload: {
    nodes: [{ id: 'N1', value: 2.5, unit: 'V', resultId: 'N1.V', display: '2,5 V' }],
    components: [{ id: 'R1', value: 0.0025, unit: 'A', resultId: 'R1.I', display: '2,5 mA' }],
  },
} as const satisfies SolveResult;

const failure = {
  v: 1,
  type: 'error',
  id: 'evt-error',
  replyTo: 'cmd-move',
  payload: {
    message: 'A rede "?" cita o componente desconhecido "R9".',
    code: 'invalid_action',
  },
} as const satisfies ErrorMessage;

const typedFixtures: BridgeMessage[] = [
  addComponent,
  moveComponent,
  deleteComponent,
  connectPins,
  deleteWire,
  requestSolve,
  stateChanged,
  statePatch,
  solveResult,
  failure,
];

test('shared fixtures validate against the schema and the generated types', () => {
  expect(addComponent).toEqual(addComponentFixture);
  expect(moveComponent).toEqual(moveComponentFixture);
  expect(deleteComponent).toEqual(deleteComponentFixture);
  expect(connectPins).toEqual(connectPinsFixture);
  expect(deleteWire).toEqual(deleteWireFixture);
  expect(requestSolve).toEqual(requestSolveFixture);
  expect(stateChanged).toEqual(stateChangedFixture);
  expect(statePatch).toEqual(statePatchFixture);
  expect(solveResult).toEqual(solveResultFixture);
  expect(failure).toEqual(errorFixture);

  const ajv = new Ajv2020({ allErrors: true, strict: false });
  const validate = ajv.compile(JSON.parse(readFileSync(schemaPath, 'utf8')) as object);

  for (const message of typedFixtures) {
    expect(validate(message), JSON.stringify(validate.errors)).toBe(true);
  }

  const validNames = readdirSync(join(fixtures, 'valid')).filter((name) => name.endsWith('.json'));
  expect(validNames).toHaveLength(typedFixtures.length);

  for (const name of readdirSync(join(fixtures, 'invalid')).filter((file) => file.endsWith('.json'))) {
    const body: unknown = JSON.parse(readFileSync(join(fixtures, 'invalid', name), 'utf8'));
    expect(validate(body), name).toBe(false);
  }

  const shortId = 'a'.repeat(64);
  const longId = 'a'.repeat(65);
  const twoHundred = 'a'.repeat(200);
  expect(validate({ v: 1, type: 'addComponent', id: shortId, payload: { componentType: 'resistor', x: 0, y: 0 } })).toBe(
    true,
  );
  expect(validate({ v: 1, type: 'addComponent', id: longId, payload: { componentType: 'resistor', x: 0, y: 0 } })).toBe(
    false,
  );
  expect(
    validate({ v: 1, type: 'addComponent', id: twoHundred, payload: { componentType: 'resistor', x: 0, y: 0 } }),
  ).toBe(false);
  expect(
    validate({ v: 1, type: 'addComponent', id: 'bounds', payload: { componentType: 'resistor', x: 100000, y: -100000 } }),
  ).toBe(true);
  expect(
    validate({ v: 1, type: 'addComponent', id: 'over', payload: { componentType: 'resistor', x: 100001, y: 0 } }),
  ).toBe(false);
  expect(
    validate({ v: 1.0, type: 'addComponent', id: 'decimal', payload: { componentType: 'resistor', x: 0, y: 0 } }),
  ).toBe(true);

  const syntax = join(fixtures, 'syntax');
  expect(() => JSON.parse(readFileSync(join(syntax, 'trailing-comma.json'), 'utf8'))).toThrow();
  const duplicate = readFileSync(join(syntax, 'duplicate-property.json'), 'utf8');
  expect(duplicate.split('"v"').length).toBeGreaterThan(2);

  expect(() => JSON.parse(readFileSync(join(fixtures, 'invalid', 'malformed.txt'), 'utf8'))).toThrow();

  const sequence = JSON.parse(readFileSync(join(fixtures, 'sequences', 'spk-2.json'), 'utf8')) as BridgeMessage[];
  expect(sequence).toHaveLength(6);
  for (const command of sequence) {
    expect(validate(command), JSON.stringify(validate.errors)).toBe(true);
  }
});
