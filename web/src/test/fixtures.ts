import { readFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import type { ComponentView, SimulationProgressEvent, SimulationResultEvent, SolveResultEvent, StateChangedEvent, WireView } from '../../../schemas/generated/bridge.v1';

const validDir = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..', '..', 'schemas', 'fixtures', 'bridge.v1', 'valid');

/** A valid contract fixture, parsed. */
export function fixture<T>(name: string): T {
  return JSON.parse(readFileSync(path.join(validDir, name), 'utf8')) as T;
}

export const stateChanged = () => fixture<StateChangedEvent>('state-changed.json');
export const solveResult = () => fixture<SolveResultEvent>('solve-result.json');
export const simulationResult = () => fixture<SimulationResultEvent>('simulation-result.json');
export const simulationDcResult = () => fixture<SimulationResultEvent>('simulation-result-dc.json');
export const simulationProgress = () => fixture<SimulationProgressEvent>('simulation-progress.json');

/** A resistor view with pin 1 at (x, y) and rotation 0, as the core would send it. */
export function resistor(id: string, x: number, y: number, summary = '1 kΩ'): ComponentView {
  return {
    id,
    type: 'resistor',
    typeLabel: 'Resistor',
    x,
    y,
    rotation: 0,
    summary,
    params: [{ name: 'resistance', label: 'Resistência', kind: 'quantity', display: summary, unit: 'Ω', required: true }],
    pins: [
      { name: '1', label: '1', x, y },
      { name: '2', label: '2', x: x + 80, y },
    ],
  };
}

export function wire(id: string, from: ComponentView, to: ComponentView): WireView {
  return {
    id,
    netId: id.split(':')[0]!,
    from: { componentId: from.id, pin: '2' },
    to: { componentId: to.id, pin: '1' },
    points: [
      { x: from.x + 80, y: from.y },
      { x: to.x, y: from.y },
      { x: to.x, y: to.y },
    ],
  };
}

/** Every string value in a JSON value: the display strings the core sent. */
export function stringsOf(value: unknown, into = new Set<string>()): Set<string> {
  if (typeof value === 'string') {
    into.add(value);
  } else if (Array.isArray(value)) {
    value.forEach((item) => stringsOf(item, into));
  } else if (value && typeof value === 'object') {
    Object.values(value).forEach((item) => stringsOf(item, into));
  }

  return into;
}
