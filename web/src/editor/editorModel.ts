import type { BridgeMessage, SolveResult, StateChanged, StatePatch } from '../bridge/generated/bridge';
import strings from '../i18n/strings.pt-BR.json';
import { edgesFromState, nodesFromState, type FlowEdge, type FlowNode } from './flowGraph';
import { formatTemplate } from './stats';

export interface EditorModel {
  committed: StateChanged['payload'] | null;
  nodes: FlowNode[];
  edges: FlowEdge[];
  solve: SolveResult['payload'] | null;
  notice: string | null;
}

export function createModel(): EditorModel {
  return { committed: null, nodes: [], edges: [], solve: null, notice: null };
}

export function applyHostMessage(model: EditorModel, message: BridgeMessage): EditorModel {
  switch (message.type) {
    case 'stateChanged': {
      const drawn = edgesFromState(message.payload);
      return {
        committed: message.payload,
        nodes: nodesFromState(message.payload),
        edges: drawn.edges,
        solve: null,
        notice: wireNotice(drawn.undrawnWireIds),
      };
    }
    case 'statePatch':
      return applyPatch(model, message);
    case 'solveResult':
      return { ...model, solve: message.payload };
    case 'error':
      return {
        ...model,
        nodes: model.committed ? nodesFromState(model.committed) : [],
        edges: model.committed ? edgesFromState(model.committed).edges : [],
        notice: message.payload.message,
      };
    case 'addComponent':
    case 'moveComponent':
    case 'deleteComponent':
    case 'connectPins':
    case 'deleteWire':
    case 'requestSolve':
      return model;
    default:
      console.warn('Ignored bridge message', message);
      return model;
  }
}

function applyPatch(model: EditorModel, message: StatePatch): EditorModel {
  const base = model.committed ?? { components: [], wires: [], nets: [], problems: [] };
  const patch = message.payload;
  const committed: StateChanged['payload'] = {
    components: mergeById(base.components, patch.components, patch.removedComponentIds),
    wires: mergeById(base.wires, patch.wires, patch.removedWireIds),
    nets: mergeById(base.nets, patch.nets, patch.removedNetIds),
    problems: patch.problems ?? base.problems,
  };
  const drawn = edgesFromState(committed);
  const addsComponent = (patch.components ?? []).some(
    (component) => !base.components.some((existing) => existing.id === component.id),
  );
  const electrical =
    patch.problems !== undefined ||
    (patch.removedComponentIds?.length ?? 0) > 0 ||
    patch.nets !== undefined ||
    (patch.removedNetIds?.length ?? 0) > 0 ||
    (patch.removedWireIds?.length ?? 0) > 0 ||
    addsComponent;
  return {
    committed,
    nodes: patchFlowNodes(model.nodes, patch),
    edges: drawn.edges,
    solve: electrical ? null : model.solve,
    notice: wireNotice(drawn.undrawnWireIds),
  };
}

function patchFlowNodes(nodes: FlowNode[], patch: StatePatch['payload']): FlowNode[] {
  const removed = new Set(patch.removedComponentIds ?? []);
  const updates = new Map((patch.components ?? []).map((component) => [component.id, component]));
  if (removed.size === 0 && updates.size === 0) {
    return nodes;
  }

  const next: FlowNode[] = [];
  const seen = new Set<string>();
  for (const node of nodes) {
    if (removed.has(node.id)) {
      continue;
    }

    const update = updates.get(node.id);
    if (!update) {
      next.push(node);
      seen.add(node.id);
      continue;
    }

    seen.add(node.id);
    const built = nodesFromState({ components: [update], wires: [], nets: [], problems: [] })[0];
    built.selected = node.selected;
    next.push(sameFlowNode(node, built) ? node : built);
  }

  for (const update of updates.values()) {
    if (!seen.has(update.id)) {
      next.push(nodesFromState({ components: [update], wires: [], nets: [], problems: [] })[0]);
    }
  }

  return next;
}

function sameFlowNode(left: FlowNode, right: FlowNode): boolean {
  if (left.x !== right.x || left.y !== right.y || left.data.rotation !== right.data.rotation) {
    return false;
  }

  if (left.data.label !== right.data.label || left.data.componentType !== right.data.componentType) {
    return false;
  }

  if (left.data.params.length !== right.data.params.length || left.data.pins.length !== right.data.pins.length) {
    return false;
  }

  for (let index = 0; index < left.data.params.length; index += 1) {
    if (left.data.params[index] !== right.data.params[index]) {
      return false;
    }
  }

  for (let index = 0; index < left.data.pins.length; index += 1) {
    const pin = left.data.pins[index];
    const other = right.data.pins[index];
    if (pin.name !== other.name || pin.dx !== other.dx || pin.dy !== other.dy) {
      return false;
    }
  }

  return true;
}

function mergeById<T extends { id: string }>(current: T[], upsert: T[] | undefined, removed: string[] | undefined): T[] {
  if (!upsert?.length && !removed?.length) {
    return current;
  }

  const remove = new Set(removed ?? []);
  const replace = new Map((upsert ?? []).map((item) => [item.id, item]));
  const next: T[] = [];
  const seen = new Set<string>();
  for (const item of current) {
    if (remove.has(item.id)) {
      continue;
    }

    const update = replace.get(item.id);
    if (update) {
      seen.add(item.id);
      next.push(update);
    } else {
      next.push(item);
    }
  }

  for (const item of upsert ?? []) {
    if (!seen.has(item.id) && !remove.has(item.id)) {
      next.push(item);
    }
  }

  return next;
}

function wireNotice(undrawnWireIds: string[]): string | null {
  if (undrawnWireIds.length === 0) {
    return null;
  }

  return formatTemplate(strings.WebUndrawnWires, undrawnWireIds.join(', '));
}

export function previewDrag(model: EditorModel, id: string, x: number, y: number): EditorModel {
  const index = model.nodes.findIndex((node) => node.id === id);
  if (index < 0) {
    return model;
  }

  const current = model.nodes[index];
  if (current.x === x && current.y === y) {
    return model;
  }

  const nodes = model.nodes.slice();
  nodes[index] = { ...current, x, y };
  return { ...model, nodes };
}
