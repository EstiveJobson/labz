import type { BridgeMessage, SolveResult, StateChanged } from '../bridge/generated/bridge';
import { edgesFromState, nodesFromState, type FlowEdge, type FlowNode } from './flowGraph';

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
    case 'stateChanged':
      return {
        committed: message.payload,
        nodes: nodesFromState(message.payload),
        edges: edgesFromState(message.payload),
        solve: null,
        notice: null,
      };
    case 'solveResult':
      return { ...model, solve: message.payload };
    case 'error':
      return {
        ...model,
        nodes: model.committed ? nodesFromState(model.committed) : [],
        edges: model.committed ? edgesFromState(model.committed) : [],
        notice: message.payload.message,
      };
    case 'addComponent':
    case 'moveComponent':
    case 'deleteComponent':
    case 'connectPins':
    case 'deleteWire':
    case 'requestSolve':
      return model;
    default: {
      const unexpected: never = message;
      throw new Error(`Unexpected bridge message ${JSON.stringify(unexpected)}`);
    }
  }
}

export function previewDrag(model: EditorModel, id: string, x: number, y: number): EditorModel {
  return {
    ...model,
    nodes: model.nodes.map((node) => (node.id === id ? { ...node, x, y } : node)),
  };
}
