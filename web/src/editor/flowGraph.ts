import type { ComponentView, SolveResult, StateChanged } from '../bridge/generated/bridge';

export const nodeWidth = 160;
export const nodeHeight = 120;

export interface FlowPin {
  name: string;
  dx: number;
  dy: number;
}

export interface FlowComponentData {
  componentType: ComponentView['type'];
  label: string;
  rotation: ComponentView['rotation'];
  params: string[];
  pins: FlowPin[];
}

export interface FlowNode {
  id: string;
  x: number;
  y: number;
  selected: boolean;
  data: FlowComponentData;
}

export interface FlowEdge {
  id: string;
  source: string;
  target: string;
  sourceHandle: string;
  targetHandle: string;
  selected: boolean;
  points: { x: number; y: number }[];
}

export interface Readout {
  voltage?: string;
  current?: string;
}

export function nodesFromState(payload: StateChanged['payload']): FlowNode[] {
  return payload.components.map((component) => ({
    id: component.id,
    x: component.x,
    y: component.y,
    selected: false,
    data: {
      componentType: component.type,
      label: component.label,
      rotation: component.rotation,
      params: component.params.map((param) => param.display),
      pins: component.pins.map((pin) => ({
        name: pin.name,
        dx: pin.x - component.x,
        dy: pin.y - component.y,
      })),
    },
  }));
}

export interface DrawnWires {
  edges: FlowEdge[];
  undrawnWireIds: string[];
}

export function edgesFromState(payload: StateChanged['payload']): DrawnWires {
  const edges: FlowEdge[] = [];
  const undrawnWireIds: string[] = [];
  for (const wire of payload.wires) {
    const ends = edgeEnds(wire, payload);
    if (!ends) {
      undrawnWireIds.push(wire.id);
      continue;
    }

    edges.push({
      id: wire.id,
      source: ends.source,
      target: ends.target,
      sourceHandle: ends.sourceHandle,
      targetHandle: ends.targetHandle,
      selected: false,
      points: wire.points.map((point) => ({ x: point.x, y: point.y })),
    });
  }

  return { edges, undrawnWireIds };
}

export function flowPosition(node: FlowNode): { x: number; y: number } {
  return { x: node.x, y: node.y };
}

export function readoutFor(componentId: string, solve: SolveResult['payload'] | null): Readout {
  if (!solve) {
    return {};
  }

  const rows = solve.components.filter((item) => item.id === componentId);
  return {
    voltage: rows.find((item) => item.resultId.endsWith('.V'))?.display,
    current: rows.find((item) => item.resultId.endsWith('.I'))?.display,
  };
}

export function nodeVoltageLabels(solve: SolveResult['payload'] | null): string[] {
  if (!solve) {
    return [];
  }

  return solve.nodes.map((node) => node.display);
}

function edgeEnds(
  wire: StateChanged['payload']['wires'][number],
  payload: StateChanged['payload'],
): { source: string; sourceHandle: string; target: string; targetHandle: string } | null {
  if (wire.endpoints.length >= 2) {
    return {
      source: wire.endpoints[0].componentId,
      sourceHandle: wire.endpoints[0].pin,
      target: wire.endpoints[1].componentId,
      targetHandle: wire.endpoints[1].pin,
    };
  }

  if (wire.endpoints.length === 1) {
    const leaf = wire.endpoints[0];
    const net = payload.nets.find((item) => item.id === wire.netId);
    const other = net?.connections.find(
      (item) => item.componentId !== leaf.componentId || item.pin !== leaf.pin,
    );
    if (!other) {
      return null;
    }

    return {
      source: leaf.componentId,
      sourceHandle: leaf.pin,
      target: other.componentId,
      targetHandle: other.pin,
    };
  }

  return null;
}
