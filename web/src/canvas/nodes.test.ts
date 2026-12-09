import { NodeChangeset } from '@xyflow/react';
import { describe, expect, it } from 'vitest';
import type { ComponentView, Rotation } from '../../../schemas/generated/bridge.v1';
import { EditorStore } from '../editor/store';
import { resistor, stateChanged, wire } from '../test/fixtures';
import { FlowModel } from './flowModel';
import { gridSize, localBox, nodePosition, pinOneAt, rotate } from './geometry';
import { applyDrag, reconcileEdges, reconcileNodes, wirePath, type NodeContext, type SymbolNode } from './nodes';

const context: NodeContext = { selectedId: undefined, badges: new Map(), ledsOff: new Set(), drag: undefined };

function measured(nodes: SymbolNode[]): SymbolNode[] {
  return nodes.map((node) => ({ ...node, measured: { width: node.width!, height: node.height! } }));
}

describe('reconcileNodes', () => {
  const r1 = resistor('R1', 100, 100);
  const r2 = resistor('R2', 300, 100);
  const r3 = resistor('R3', 500, 100);

  it('returns the same array when nothing changed', () => {
    const nodes = reconcileNodes([], [r1, r2, r3], context);

    expect(reconcileNodes(nodes, [r1, r2, r3], context)).toBe(nodes);
  });

  it('replaces only the node whose component changed and keeps its measured size', () => {
    const nodes = measured(reconcileNodes([], [r1, r2, r3], context));
    const moved = { ...r2, x: 320, pins: r2.pins.map((pin) => ({ ...pin, x: pin.x + 20 })) };

    const next = reconcileNodes(nodes, [r1, moved, r3], context);

    expect(next).not.toBe(nodes);
    expect(next[0]).toBe(nodes[0]);
    expect(next[2]).toBe(nodes[2]);
    expect(next[1]).not.toBe(nodes[1]);
    expect(next[1]!.position).toEqual(nodePosition(moved));
    expect(next[1]!.measured).toEqual(nodes[1]!.measured);
  });

  it('keeps the dragged node where the pointer is while core patches for it arrive', () => {
    const nodes = measured(reconcileNodes([], [r1, r2], context));
    const pointer = { x: 400, y: 160 };
    const dragging = applyDrag(nodes, 'R2', pointer);
    expect(dragging[0]).toBe(nodes[0]);

    // The core answers an earlier move: R2 at x 300 → 320. The node stays under the pointer.
    const lagging = { ...r2, x: 320 };
    const next = reconcileNodes(dragging, [r1, lagging], { ...context, drag: { id: 'R2', position: pointer } });

    expect(next[0]).toBe(nodes[0]);
    expect(next[1]!.position).toEqual(pointer);
    expect(next[1]!.data.component).toBe(lagging);
    expect(next[1]!.measured).toEqual(nodes[1]!.measured);
  });

  it('marks selection, problem numbers and LEDs treated as open without touching other nodes', () => {
    const nodes = reconcileNodes([], [r1, r2], context);

    const next = reconcileNodes(nodes, [r1, r2], { ...context, selectedId: 'R2', badges: new Map([['R2', [3]]]), ledsOff: new Set(['R2']) });

    expect(next[0]).toBe(nodes[0]);
    expect(next[1]!.selected).toBe(true);
    expect(next[1]!.data.badges).toEqual([3]);
    expect(next[1]!.data.ledOff).toBe(true);
    // Equal problem numbers in a new array keep the node.
    expect(reconcileNodes(next, [r1, r2], { ...context, selectedId: 'R2', badges: new Map([['R2', [3]]]), ledsOff: new Set(['R2']) })).toBe(next);
  });

  it('puts handles exactly on the core pin positions', () => {
    const [node] = reconcileNodes([], [r1], context);

    const handles = node!.handles!.map((handle) => ({ id: handle.id, x: node!.position.x + handle.x, y: node!.position.y + handle.y }));

    expect(handles).toEqual(r1.pins.map((pin) => ({ id: pin.name, x: pin.x, y: pin.y })));
  });
});

describe('reconcileEdges', () => {
  it('keeps unchanged edges and replaces the one the core rerouted', () => {
    const r1 = resistor('R1', 100, 100);
    const r2 = resistor('R2', 300, 200);
    const a = wire('N1:R2.1', r1, r2);
    const b = wire('N2:R1.1', r2, r1);
    const edges = reconcileEdges([], [a, b], undefined);

    expect(reconcileEdges(edges, [a, b], undefined)).toBe(edges);
    const rerouted = { ...a, points: [...a.points] as typeof a.points };
    const next = reconcileEdges(edges, [rerouted, b], undefined);
    expect(next[1]).toBe(edges[1]);
    expect(next[0]).not.toBe(edges[0]);
    expect(next[0]).toMatchObject({ source: 'R1', sourceHandle: '2', target: 'R2', targetHandle: '1', type: 'wire' });
  });
});

describe('geometry', () => {
  const rotations: Rotation[] = [0, 90, 180, 270];

  it.each(rotations)('keeps the node corner on the grid at rotation %i, so snapping the node snaps pin 1', (rotation) => {
    for (const type of ['resistor', 'ground'] as const) {
      const box = localBox(type, rotation);
      expect(Math.abs(box.x % gridSize)).toBe(0);
      expect(Math.abs(box.y % gridSize)).toBe(0);
      const component = { type, rotation, x: 140, y: 60 } satisfies Pick<ComponentView, 'type' | 'rotation' | 'x' | 'y'>;
      expect(pinOneAt(component, nodePosition(component))).toEqual({ x: 140, y: 60 });
    }
  });

  it('rotates clockwise like the core: 90° maps (x, y) to (-y, x)', () => {
    expect(rotate({ x: 80, y: 0 }, 90)).toEqual({ x: -0, y: 80 });
    expect(rotate({ x: 80, y: 0 }, 180)).toEqual({ x: -80, y: -0 });
    expect(rotate({ x: 80, y: 0 }, 270)).toEqual({ x: 0, y: -80 });
  });
});

describe('wirePath', () => {
  const points = [
    { x: 180, y: 100 },
    { x: 300, y: 100 },
    { x: 300, y: 200 },
  ];

  it('draws the core points when the pins have not moved', () => {
    expect(wirePath(points, { x: 180, y: 100 }, { x: 300, y: 200 })).toBe('M180 100L300 100L300 200');
  });

  it('keeps the wire orthogonal and attached while the far component is dragged', () => {
    // The target pin moved to (340, 260): the bend follows on x, the first segment stays level.
    expect(wirePath(points, { x: 180, y: 100 }, { x: 340, y: 260 })).toBe('M180 100L340 100L340 260');
  });

  it('keeps the wire attached while the near component is dragged', () => {
    expect(wirePath(points, { x: 160, y: 140 }, { x: 300, y: 200 })).toBe('M160 140L300 140L300 200');
  });

  // PR15-P3-13 (CIR-2), with a detour of PR17-P3-5: while either end is dragged, the path starts and
  // ends on the pins and every segment stays horizontal or vertical.
  it('keeps a detour wire orthogonal and on its pins while both ends move', () => {
    const detour = [
      { x: 120, y: 160 },
      { x: 60, y: 160 },
      { x: 60, y: 220 },
      { x: 240, y: 220 },
      { x: 240, y: 160 },
      { x: 300, y: 160 },
    ];
    for (const [start, end] of [
      [{ x: 120, y: 160 }, { x: 300, y: 160 }],
      [{ x: 100, y: 200 }, { x: 300, y: 160 }],
      [{ x: 120, y: 160 }, { x: 340, y: 120 }],
      [{ x: 80, y: 260 }, { x: 360, y: 100 }],
    ] as const) {
      const path = wirePath(detour, start, end);
      const corners = [...path.matchAll(/[ML](-?\d+) (-?\d+)/g)].map((match) => ({ x: Number(match[1]), y: Number(match[2]) }));
      expect(corners[0]).toEqual(start);
      expect(corners.at(-1)).toEqual(end);
      for (let i = 1; i < corners.length; i += 1) {
        const [a, b] = [corners[i - 1]!, corners[i]!];
        expect(a.x === b.x || a.y === b.y).toBe(true);
      }
    }
  });
});

describe('FlowModel', () => {
  it('returns a dragged node to the core position when the drag ends or is refused (BRG-3)', () => {
    const store = new EditorStore();
    store.apply(stateChanged());
    const model = new FlowModel(store);
    const r1 = store.getState().components.get('R1')!;
    const home = nodePosition(r1);

    model.dragTo('R1', { x: home.x + 200, y: home.y + 40 });
    expect(model.getSnapshot().nodes.find((node) => node.id === 'R1')!.position).toEqual({ x: home.x + 200, y: home.y + 40 });

    model.endDrag('R1');
    expect(model.getSnapshot().nodes.find((node) => node.id === 'R1')!.position).toEqual(home);
  });

  it('publishes only when nodes or edges change, and keeps measured sizes across store patches', () => {
    const store = new EditorStore();
    store.apply(stateChanged());
    const model = new FlowModel(store);
    let published = 0;
    model.subscribe(() => (published += 1));

    store.select(undefined);
    model.sync();
    expect(published).toBe(0);

    const node = model.getSnapshot().nodes[0]!;
    model.applyChanges(new NodeChangeset<SymbolNode>([{ id: node.id, type: 'dimensions', dimensions: { width: 80, height: 120 } }]));
    expect(published).toBe(1);
    const sized = model.getSnapshot().nodes[0]!;
    expect(sized.measured).toEqual({ width: 80, height: 120 });

    store.apply({ v: 1, type: 'statePatch', id: 'core-5', payload: { revision: 4, components: [resistor('R1', 220, 100)] } });
    model.sync();
    expect(model.getSnapshot().nodes[0]).toBe(sized);
  });
});
