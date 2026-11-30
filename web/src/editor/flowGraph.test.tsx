import { NodeChangeset } from '@xyflow/react';
import { renderToStaticMarkup } from 'react-dom/server';
import { expect, test } from 'vitest';
import type { Error as ErrorMessage, SolveResult, StateChanged } from '../bridge/generated/bridge';
import errorFixture from '../../../schemas/fixtures/bridge/valid/error.json';
import solveResultFixture from '../../../schemas/fixtures/bridge/valid/solve-result.json';
import stateChangedFixture from '../../../schemas/fixtures/bridge/valid/state-changed.json';
import strings from '../i18n/strings.pt-BR.json';
import { ComponentCaption } from './ComponentNode';
import { applyHostMessage, createModel, previewDrag } from './editorModel';
import { reconcileNodes, type FlowNodeView } from './flowView';
import { edgesFromState, flowPosition, nodeVoltageLabels, nodesFromState, readoutFor } from './flowGraph';
import { percentile, summarizeFrames, summarizeLatency } from './stats';

test('canvas nodes and edges come from stateChanged positions', () => {
  const payload = (stateChangedFixture as unknown as StateChanged).payload;
  const nodes = nodesFromState(payload);
  const { edges, undrawnWireIds } = edgesFromState(payload);
  expect(undrawnWireIds).toEqual([]);

  expect(nodes.map((node) => node.id)).toEqual(payload.components.map((component) => component.id));
  for (const component of payload.components) {
    const node = nodes.find((item) => item.id === component.id);
    expect(node).toBeDefined();
    expect(flowPosition(node!)).toEqual({ x: component.x, y: component.y });
    expect(node!.data.pins).toEqual(
      component.pins.map((pin) => ({
        name: pin.name,
        dx: pin.x - component.x,
        dy: pin.y - component.y,
      })),
    );
  }

  expect(edges.map((edge) => edge.id)).toEqual(payload.wires.map((wire) => wire.id));
  for (const wire of payload.wires) {
    expect(edges.find((edge) => edge.id === wire.id)?.points).toEqual(wire.points);
  }
});

test('a drag keeps every other node object and its measured size', () => {
  const state = structuredClone(stateChangedFixture) as unknown as StateChanged;
  const second = structuredClone(state.payload.components[0]);
  second.id = 'R2';
  second.label = 'R2';
  second.x = 300;
  state.payload.components.push(second);
  const model = applyHostMessage(createModel(), state);
  const mounted = reconcileNodes([], model);
  expect(mounted.map((node) => node.id)).toEqual(['R1', 'R2']);
  expect(mounted.every((node) => (node.measured?.width ?? 0) > 0 && (node.measured?.height ?? 0) > 0)).toBe(true);

  const dragged = new NodeChangeset<FlowNodeView>([
    { id: 'R1', type: 'position', position: { x: 40, y: 80 }, dragging: true },
  ]).applyTo(mounted);
  expect(dragged[1]).toBe(mounted[1]);
  expect(dragged[0]).not.toBe(mounted[0]);
  expect(dragged[0].measured).toEqual(mounted[0].measured);
  expect(dragged[0].position).toEqual({ x: 40, y: 80 });

  const patched = applyHostMessage(model, {
    v: 1,
    type: 'statePatch',
    id: 'evt-patch',
    replyTo: 'cmd-move',
    payload: { components: [{ ...state.payload.components[0], x: 140 }] },
  });
  const after = reconcileNodes(dragged, patched);
  expect(after[1]).toBe(dragged[1]);
  expect(after[0].measured).toEqual(dragged[0].measured);
  expect(after[0].position).toEqual({ x: 140, y: 80 });
});

test('a move patch keeps the other node and a solve that is still valid', () => {
  const state = structuredClone(stateChangedFixture) as unknown as StateChanged;
  const second = structuredClone(state.payload.components[0]);
  second.id = 'R2';
  second.label = 'R2';
  second.x = 300;
  state.payload.components.push(second);
  let model = applyHostMessage(createModel(), state);
  const solve = solveResultFixture as unknown as SolveResult;
  model = applyHostMessage(model, solve);
  const untouched = model.nodes[1];
  model = applyHostMessage(model, {
    v: 1,
    type: 'statePatch',
    id: 'evt-patch',
    replyTo: 'cmd-move',
    payload: { components: [{ ...state.payload.components[0], x: 140 }] },
  });
  expect(model.nodes[0]?.x).toBe(140);
  expect(model.nodes[1]).toBe(untouched);
  expect(model.solve?.components[0]?.display).toBe('2,5 mA');
});

test('an error undoes an optimistic drag and restores the last stateChanged', () => {
  let model = applyHostMessage(createModel(), stateChangedFixture as unknown as StateChanged);
  model = previewDrag(model, 'R1', 999, 999);
  expect(model.nodes[0]?.x).toBe(999);

  model = applyHostMessage(model, errorFixture as unknown as ErrorMessage);
  expect(flowPosition(model.nodes[0]!)).toEqual({ x: 100, y: 80 });
  expect(model.notice).toBe((errorFixture as unknown as ErrorMessage).payload.message);
});

test('the canvas shows only solve display strings', () => {
  const solve = (solveResultFixture as unknown as SolveResult).payload;
  const reading = readoutFor('R1', solve);
  const html = renderToStaticMarkup(
    <ComponentCaption label="R1" params={['1 kΩ']} voltage={reading.voltage} current={reading.current} />,
  );

  expect(html).toContain('2,5 mA');
  expect(html).not.toContain('0.0025');
  expect(nodeVoltageLabels(solve)).toEqual(['2,5 V']);
  expect(nodeVoltageLabels(solve).join(' ')).not.toContain('2.5');
});

test('percentile uses nearest rank', () => {
  const samples = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];
  expect(percentile(samples, 50)).toBe(5);
  expect(percentile(samples, 95)).toBe(10);
});

test('readoutFor keeps voltage on V and current on I', () => {
  const solve = structuredClone(solveResultFixture) as unknown as SolveResult;
  solve.payload.components[0].display = 'CURRENT-MARK';
  solve.payload.components.push({
    id: 'R1',
    value: 2.5,
    unit: 'V',
    resultId: 'R1.V',
    display: 'VOLTAGE-MARK',
  });

  const reading = readoutFor('R1', solve.payload);
  expect(reading.voltage).toBe('VOLTAGE-MARK');
  expect(reading.current).toBe('CURRENT-MARK');
});

test('a new stateChanged drops a stale solve', () => {
  const state = stateChangedFixture as unknown as StateChanged;
  const solve = solveResultFixture as unknown as SolveResult;
  let model = applyHostMessage(createModel(), state);
  model = applyHostMessage(model, solve);
  expect(model.solve?.components[0]?.display).toBe('2,5 mA');

  model = applyHostMessage(model, state);
  expect(model.solve).toBeNull();
});

test('a single-ended wire with no other pin is a visible warning', () => {
  const state = structuredClone(stateChangedFixture) as unknown as StateChanged;
  state.payload.wires = [
    {
      id: 'N1:R1.1',
      netId: 'N1',
      endpoints: [{ componentId: 'R1', pin: '1' }],
      points: [
        { x: 60, y: 80 },
        { x: 80, y: 80 },
      ],
    },
  ];
  state.payload.nets = [{ id: 'N1', connections: [{ componentId: 'R1', pin: '1' }] }];

  const drawn = edgesFromState(state.payload);
  expect(drawn.edges).toEqual([]);
  expect(drawn.undrawnWireIds).toEqual(['N1:R1.1']);

  const model = applyHostMessage(createModel(), state);
  expect(model.notice).toContain('N1:R1.1');
  expect(model.notice).toBe(strings.WebUndrawnWires.replace('{0}', 'N1:R1.1'));
});

test('a single-ended wire draws when the net has another pin', () => {
  const payload = structuredClone((stateChangedFixture as unknown as StateChanged).payload);
  payload.wires = [
    {
      id: 'N1:R1.1',
      netId: 'N1',
      endpoints: [{ componentId: 'R1', pin: '1' }],
      points: [
        { x: 60, y: 80 },
        { x: 80, y: 80 },
      ],
    },
  ];
  payload.nets = [
    {
      id: 'N1',
      connections: [
        { componentId: 'R1', pin: '1' },
        { componentId: 'R1', pin: '2' },
      ],
    },
  ];

  const drawn = edgesFromState(payload);
  expect(drawn.undrawnWireIds).toEqual([]);
  expect(drawn.edges.map((edge) => [edge.source, edge.sourceHandle, edge.target, edge.targetHandle])).toEqual([
    ['R1', '1', 'R1', '2'],
  ]);
});

test('an unknown host message is ignored', () => {
  const model = applyHostMessage(createModel(), { v: 1, type: 'not-a-command', id: 'x' } as never);
  expect(model).toEqual(createModel());
});

test('frame and latency summaries match the notebook rule', () => {
  const frameMs = [...Array.from({ length: 19 }, () => 16), 100];
  const elapsed = frameMs.reduce((sum, value) => sum + value, 0);
  const frames = summarizeFrames(frameMs, elapsed);
  expect(frames.atLeast30).toBe(95);
  expect(frames.p5).toBeCloseTo(10);
  expect(frames.worstMs).toBe(100);
  expect(frames.avg).toBeCloseTo((1000 * frameMs.length) / elapsed);

  const latency = summarizeLatency([10, 20, 30, 40]);
  expect(latency.avg).toBe(25);
  expect(latency.p50).toBe(20);
  expect(latency.p95).toBe(40);
  expect(latency.max).toBe(40);
});
