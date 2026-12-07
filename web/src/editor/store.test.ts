import { describe, expect, it } from 'vitest';
import type { CoreEvent } from '../bridge/client';
import { resistor, simulationResult, solveResult, stateChanged } from '../test/fixtures';
import { EditorStore, newerProgress, type SimulationProgress } from './store';

function patch(payload: Extract<CoreEvent, { type: 'statePatch' }>['payload']): CoreEvent {
  return { v: 1, type: 'statePatch', id: 'core-9', payload };
}

describe('EditorStore', () => {
  it('replaces everything on stateChanged and keeps the core order', () => {
    const store = new EditorStore();
    store.apply(stateChanged());

    const state = store.getState();
    expect(state.loaded).toBe(true);
    expect(state.revision).toBe(3);
    expect([...state.components.keys()]).toEqual(['V1', 'R1']);
    expect([...state.wires.keys()]).toEqual(['N1:R1.1']);
    expect(state.document?.status).toBe('Alterações não salvas');
    expect(state.componentTypes.get('V1')).toBe('Fonte de tensão CC');
  });

  it('applies a split stateChanged only when every part of the revision is in, in any order', () => {
    const whole = stateChanged();
    const [v1, r1] = whole.payload.components;
    const part = (index: number, components: typeof whole.payload.components, wires: typeof whole.payload.wires): CoreEvent => ({
      ...whole,
      payload: { ...whole.payload, revision: 7, part: { index, count: 2 }, components, wires, problems: index === 0 ? whole.payload.problems : [] },
    });
    const store = new EditorStore();

    store.apply(part(1, [r1!], []));
    expect(store.getState().loaded).toBe(false);
    store.apply(part(0, [v1!], whole.payload.wires));

    const state = store.getState();
    expect(state.revision).toBe(7);
    expect([...state.components.keys()]).toEqual(['V1', 'R1']);
    expect(state.wires.size).toBe(1);
    expect(state.problems).toHaveLength(1);
  });

  it('drops an incomplete split when a newer revision starts', () => {
    const whole = stateChanged();
    const store = new EditorStore();
    store.apply({ ...whole, payload: { ...whole.payload, revision: 5, part: { index: 0, count: 2 } } });
    store.apply({ ...whole, payload: { ...whole.payload, revision: 6, part: { index: 1, count: 2 } } });
    expect(store.getState().loaded).toBe(false);

    store.apply({ ...whole, payload: { ...whole.payload, revision: 6, part: { index: 0, count: 2 } } });
    expect(store.getState().revision).toBe(6);
  });

  it('patches only what changed and keeps the identity of untouched components', () => {
    const store = new EditorStore();
    store.apply(stateChanged());
    const before = store.getState();

    store.apply(patch({ revision: 4, components: [resistor('R1', 220, 100, '150 Ω')] }));

    const after = store.getState();
    expect(after.revision).toBe(4);
    expect(after.components.get('V1')).toBe(before.components.get('V1'));
    expect(after.components.get('R1')?.x).toBe(220);
    expect(after.wires).toBe(before.wires);
    expect(after.problems).toBe(before.problems);
    // A move keeps the type map, so panels that read it skip the patch.
    expect(after.componentTypes).toBe(before.componentTypes);
  });

  it('removes components and wires and drops a selection that no longer exists', () => {
    const store = new EditorStore();
    store.apply(stateChanged());
    store.select({ kind: 'component', id: 'R1' });

    store.apply(patch({ revision: 4, removedComponentIds: ['R1'], removedWireIds: ['N1:R1.1'], problems: [] }));

    const state = store.getState();
    expect([...state.components.keys()]).toEqual(['V1']);
    expect(state.wires.size).toBe(0);
    expect(state.problems).toEqual([]);
    expect(state.selection).toBeUndefined();
    expect(state.componentTypes.has('R1')).toBe(false);
  });

  it('assembles a split solveResult and marks results older than the state as not current', () => {
    const result = solveResult();
    const store = new EditorStore();
    store.apply(stateChanged());
    store.apply({ ...result, payload: { ...result.payload, revision: 3, part: { index: 0, count: 2 } } });
    expect(store.getState().solve).toBeUndefined();

    store.apply({ ...result, payload: { ...result.payload, revision: 3, part: { index: 1, count: 2 }, components: [], cards: [] } });

    const solve = store.getState().solve!;
    expect(solve.components).toHaveLength(1);
    expect(solve.cards).toHaveLength(2);
    expect('part' in solve).toBe(false);
    expect(EditorStore.resultsCurrent(store.getState())).toBe(true);

    store.apply(patch({ revision: 4 }));
    expect(EditorStore.resultsCurrent(store.getState())).toBe(false);
  });

  it('turns a core error into a toast with its pt-BR message', () => {
    const store = new EditorStore();
    store.apply({ v: 1, type: 'error', id: 'core-1', replyTo: 'web-1', payload: { code: 'invalid_action', message: 'O componente R9 não existe.' } });

    expect(store.getState().toast?.message).toBe('O componente R9 não existe.');
    store.dismissToast();
    expect(store.getState().toast).toBeUndefined();
  });

  it('keeps the snapshot when nothing changed, as useSyncExternalStore needs', () => {
    const store = new EditorStore();
    store.apply(stateChanged());
    store.select({ kind: 'component', id: 'R1' });
    const snapshot = store.getState();

    store.select({ kind: 'component', id: 'R1' });

    expect(store.getState()).toBe(snapshot);
  });
});

function progress(simulationId: number, state: SimulationProgress['state'], fraction?: number): CoreEvent {
  return {
    v: 1,
    type: 'simulationProgress',
    id: 'core-m1',
    payload: { simulationId, revision: 4, analysis: 'tran', state, ...(fraction === undefined ? {} : { fraction, display: 'x' }) },
  };
}

describe('EditorStore simulation', () => {
  it('keeps the newest request and never steps a state back', () => {
    const store = new EditorStore();
    const states = () => store.getState().simulationProgress?.state;

    store.apply(progress(1, 'running', 0.2));
    // The reply to the command can arrive after the background events it announced.
    store.apply(progress(1, 'scheduled'));
    expect(states()).toBe('running');
    store.apply(progress(1, 'running', 0.5));
    expect(store.getState().simulationProgress?.fraction).toBe(0.5);
    store.apply(progress(1, 'done'));
    store.apply(progress(1, 'running', 0.9));
    expect(states()).toBe('done');

    store.apply(progress(3, 'scheduled'));
    store.apply(progress(2, 'done'));
    expect(store.getState().simulationProgress?.simulationId).toBe(3);
    store.apply(progress(3, 'cancelled'));
    expect(states()).toBe('cancelled');
    expect(newerProgress(undefined, progress(1, 'scheduled').payload as SimulationProgress)).toBe(true);
  });

  it('applies a split simulation result once every part is in, and drops an older one', () => {
    const whole = simulationResult();
    const part = (simulationId: number, index: number): CoreEvent => ({
      ...whole,
      payload: {
        ...whole.payload,
        simulationId,
        part: { index, count: 2 },
        rows: index === 0 ? whole.payload.rows.slice(0, 2) : whole.payload.rows.slice(2),
        values: index === 0 ? whole.payload.values : [],
        log: index === 0 ? [] : whole.payload.log,
      },
    });
    const store = new EditorStore();

    store.apply(part(5, 1));
    expect(store.getState().simulation).toBeUndefined();
    store.apply(part(5, 0));

    const result = store.getState().simulation!;
    expect(result.simulationId).toBe(5);
    expect(result.rows).toEqual(whole.payload.rows);
    expect(result.values).toEqual(whole.payload.values);
    expect(result.log).toEqual(whole.payload.log);
    expect('part' in result).toBe(false);

    store.apply({ ...whole, payload: { ...whole.payload, simulationId: 4 } });
    expect(store.getState().simulation!.simulationId).toBe(5);
  });
});
