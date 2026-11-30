import { type Edge, type Node } from '@xyflow/react';
import type { ComponentNodeData } from './ComponentNode';
import type { EditorModel } from './editorModel';
import { nodeHeight, nodeWidth, readoutFor, type FlowEdge, type FlowNode } from './flowGraph';
import type { WireEdgeData } from './WireEdge';
import { toFlowNode } from './flowNode';

export type FlowNodeView = Node<ComponentNodeData>;
export type FlowEdgeView = Edge<WireEdgeData>;

// React Flow hides a node (`visibility: hidden`) while `measured` width and height
// are missing, and it keeps those measurements only when the node object is the
// same reference. A drag that rebuilt every node left the whole canvas blank
// until the pointer stopped and the resize observers caught up.
export function reconcileNodes(previous: FlowNodeView[], model: EditorModel): FlowNodeView[] {
  if (model.nodes.length === 0) {
    return previous.length === 0 ? previous : [];
  }

  const byId = new Map(previous.map((node) => [node.id, node]));
  let changed = previous.length !== model.nodes.length;
  const next = model.nodes.map((source) => {
    const existing = byId.get(source.id);
    const reading = readoutFor(source.id, model.solve);
    if (existing && samePresentation(existing, source, reading)) {
      return existing;
    }

    changed = true;
    return withMeasurement(toFlowNode(source, reading), existing);
  });

  if (!changed && next.every((node, index) => node === previous[index])) {
    return previous;
  }

  return next;
}

export function reconcileEdges(previous: FlowEdgeView[], edges: FlowEdge[]): FlowEdgeView[] {
  const byId = new Map(previous.map((edge) => [edge.id, edge]));
  let changed = previous.length !== edges.length;
  const next = edges.map((source) => {
    const existing = byId.get(source.id);
    if (existing && sameEdge(existing, source)) {
      return existing;
    }

    changed = true;
    return toEdge(source, existing?.selected);
  });

  if (!changed && next.every((edge, index) => edge === previous[index])) {
    return previous;
  }

  return next;
}

function samePresentation(
  existing: FlowNodeView,
  source: FlowNode,
  reading: { voltage?: string; current?: string },
): boolean {
  const data = existing.data;
  if (!existing.measured?.width || !existing.measured.height) {
    return false;
  }

  if (existing.position.x !== source.x || existing.position.y !== source.y) {
    return false;
  }

  if (data.componentType !== source.data.componentType || data.label !== source.data.label) {
    return false;
  }

  if (data.rotation !== source.data.rotation || data.voltage !== reading.voltage || data.current !== reading.current) {
    return false;
  }

  if (data.params.length !== source.data.params.length || data.pins.length !== source.data.pins.length) {
    return false;
  }

  for (let index = 0; index < data.params.length; index += 1) {
    if (data.params[index] !== source.data.params[index]) {
      return false;
    }
  }

  for (let index = 0; index < data.pins.length; index += 1) {
    const pin = data.pins[index];
    const other = source.data.pins[index];
    if (pin.name !== other.name || pin.dx !== other.dx || pin.dy !== other.dy) {
      return false;
    }
  }

  return true;
}

function withMeasurement(node: FlowNodeView, existing: FlowNodeView | undefined): FlowNodeView {
  const width = existing?.measured?.width ?? existing?.width ?? nodeWidth;
  const height = existing?.measured?.height ?? existing?.height ?? nodeHeight;
  return {
    ...node,
    selected: existing?.selected ?? node.selected,
    width,
    height,
    measured: { width, height },
  };
}

function sameEdge(existing: FlowEdgeView, source: FlowEdge): boolean {
  if (existing.source !== source.source || existing.target !== source.target) {
    return false;
  }

  if (existing.sourceHandle !== source.sourceHandle || existing.targetHandle !== source.targetHandle) {
    return false;
  }

  const points = existing.data?.points;
  if (!points || points.length !== source.points.length) {
    return false;
  }

  for (let index = 0; index < points.length; index += 1) {
    if (points[index].x !== source.points[index].x || points[index].y !== source.points[index].y) {
      return false;
    }
  }

  return true;
}

function toEdge(source: FlowEdge, selected: boolean | undefined): FlowEdgeView {
  return {
    id: source.id,
    source: source.source,
    target: source.target,
    sourceHandle: source.sourceHandle,
    targetHandle: source.targetHandle,
    selected,
    type: 'wire',
    data: { points: source.points },
  };
}
