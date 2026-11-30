import type { BridgeMessage, SolveResult, StateChanged } from '../bridge/generated/bridge';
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

function wireNotice(undrawnWireIds: string[]): string | null {
  if (undrawnWireIds.length === 0) {
    return null;
  }

  return formatTemplate(strings.WebUndrawnWires, undrawnWireIds.join(', '));
}

export function previewDrag(model: EditorModel, id: string, x: number, y: number): EditorModel {
  return {
    ...model,
    nodes: model.nodes.map((node) => (node.id === id ? { ...node, x, y } : node)),
  };
}
