import { Position, type Edge, type Node } from '@xyflow/react';
import type { ComponentView, WireView } from '../../../schemas/generated/bridge.v1';
import { localBox, nodePosition, type XY } from './geometry';

export interface SymbolData extends Record<string, unknown> {
  component: ComponentView;
  /** Numbers of the problems that mark this component, from the core. */
  badges: readonly number[];
  /** The core treats this LED as open in the current results. */
  ledOff: boolean;
}

export type SymbolNode = Node<SymbolData, 'symbol'>;

export interface WireData extends Record<string, unknown> {
  wire: WireView;
}

export type WireEdge = Edge<WireData, 'wire'>;

export interface NodeContext {
  selectedId: string | undefined;
  badges: ReadonlyMap<string, readonly number[]>;
  ledsOff: ReadonlySet<string>;
  /** The node the pointer is dragging and where it is now; it keeps that place until the drag ends. */
  drag: { id: string; position: XY } | undefined;
}

const noBadges: readonly number[] = [];

/**
 * Builds the React Flow nodes for the core's components and keeps every unchanged node object, so
 * React Flow skips it (a spike lesson: identity and `measured` must survive a drag, or nodes are
 * re-measured and flash). A replaced node keeps `measured`. The dragged node keeps the pointer's
 * position while core patches for it arrive. When nothing changed the same array comes back.
 */
export function reconcileNodes(previous: readonly SymbolNode[], components: Iterable<ComponentView>, context: NodeContext): SymbolNode[] {
  const byId = new Map<string, SymbolNode>();
  for (const node of previous) {
    byId.set(node.id, node);
  }

  const next: SymbolNode[] = [];
  let same = true;
  let index = 0;
  for (const component of components) {
    const old = byId.get(component.id);
    const node = reconcileNode(old, component, context);
    if (node !== previous[index]) {
      same = false;
    }
    next.push(node);
    index += 1;
  }

  if (same && index === previous.length) {
    return previous as SymbolNode[];
  }

  return next;
}

function reconcileNode(old: SymbolNode | undefined, component: ComponentView, context: NodeContext): SymbolNode {
  const selected = context.selectedId === component.id;
  const badges = context.badges.get(component.id) ?? noBadges;
  const ledOff = context.ledsOff.has(component.id);
  const dragged = context.drag?.id === component.id ? context.drag.position : undefined;
  const position = dragged ?? nodePosition(component);

  if (
    old &&
    old.data.component === component &&
    old.selected === selected &&
    sameNumbers(old.data.badges, badges) &&
    old.data.ledOff === ledOff &&
    old.position.x === position.x &&
    old.position.y === position.y
  ) {
    return old;
  }

  const box = localBox(component.type, component.rotation);
  const node: SymbolNode = {
    id: component.id,
    type: 'symbol',
    position,
    data: { component, badges, ledOff },
    selected,
    width: box.width,
    height: box.height,
    ariaLabel: `${component.typeLabel} ${component.id} ${component.summary}`.trim(),
    // Pins are known up front, so React Flow can draw wires before it measures the DOM.
    handles: component.pins.map((pin) => ({
      id: pin.name,
      type: 'source' as const,
      position: Position.Left,
      x: pin.x - component.x - box.x,
      y: pin.y - component.y - box.y,
      width: 0,
      height: 0,
    })),
  };

  // The size is known, so the node counts as measured at once: fitView and culling then include
  // nodes that were never on screen (onlyRenderVisibleElements never renders them).
  node.measured = old?.measured ?? { width: box.width, height: box.height };

  return node;
}

/** Moves one node during a drag; every other node keeps its identity. */
export function applyDrag(nodes: readonly SymbolNode[], id: string, position: XY): SymbolNode[] {
  return nodes.map((node) => (node.id === id && (node.position.x !== position.x || node.position.y !== position.y) ? { ...node, position } : node));
}

/** Builds the wire edges, keeping unchanged edge objects. */
export function reconcileEdges(previous: readonly WireEdge[], wires: Iterable<WireView>, selectedId: string | undefined): WireEdge[] {
  const byId = new Map<string, WireEdge>();
  for (const edge of previous) {
    byId.set(edge.id, edge);
  }

  const next: WireEdge[] = [];
  let same = true;
  let index = 0;
  for (const wire of wires) {
    const old = byId.get(wire.id);
    const selected = selectedId === wire.id;
    const edge: WireEdge =
      old && old.data?.wire === wire && old.selected === selected
        ? old
        : {
            id: wire.id,
            type: 'wire',
            source: wire.from.componentId,
            sourceHandle: wire.from.pin,
            target: wire.to.componentId,
            targetHandle: wire.to.pin,
            selected,
            data: { wire },
          };
    if (edge !== previous[index]) {
      same = false;
    }
    next.push(edge);
    index += 1;
  }

  if (same && index === previous.length) {
    return previous as WireEdge[];
  }

  return next;
}

/**
 * The wire's polyline with its ends moved to where the pins are now. While a component is being
 * dragged the core's points lag behind; the segment next to each end keeps its direction so the
 * wire stays orthogonal and attached.
 */
export function wirePath(points: readonly XY[], start: XY, end: XY): string {
  if (points.length < 2) {
    return '';
  }

  const moved = points.map((point) => ({ ...point }));
  const first = moved[0]!;
  const second = moved[1]!;
  if (moved.length > 2) {
    if (first.y === second.y) {
      second.y = start.y;
    } else if (first.x === second.x) {
      second.x = start.x;
    }
  }
  moved[0] = start;

  const last = moved.length - 1;
  const beforeLast = moved[last - 1]!;
  const original = points[last]!;
  const originalBefore = points[last - 1]!;
  if (moved.length > 2) {
    if (original.y === originalBefore.y) {
      beforeLast.y = end.y;
    } else if (original.x === originalBefore.x) {
      beforeLast.x = end.x;
    }
  }
  moved[last] = end;

  return moved.map((point, i) => `${i === 0 ? 'M' : 'L'}${point.x} ${point.y}`).join('');
}

function sameNumbers(a: readonly number[], b: readonly number[]): boolean {
  return a === b || (a.length === b.length && a.every((value, i) => value === b[i]));
}
