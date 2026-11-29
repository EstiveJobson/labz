import { renderToStaticMarkup } from 'react-dom/server';
import { expect, test } from 'vitest';
import type { Error as ErrorMessage, SolveResult, StateChanged } from '../bridge/generated/bridge';
import errorFixture from '../../../schemas/fixtures/bridge/valid/error.json';
import solveResultFixture from '../../../schemas/fixtures/bridge/valid/solve-result.json';
import stateChangedFixture from '../../../schemas/fixtures/bridge/valid/state-changed.json';
import { ComponentCaption } from './ComponentNode';
import { applyHostMessage, createModel, previewDrag } from './editorModel';
import { edgesFromState, flowPosition, nodeVoltageLabels, nodesFromState, readoutFor } from './flowGraph';
import { percentile } from './stats';

test('canvas nodes and edges come from stateChanged positions', () => {
  const payload = (stateChangedFixture as unknown as StateChanged).payload;
  const nodes = nodesFromState(payload);
  const edges = edgesFromState(payload);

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
