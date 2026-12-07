import { NodeChangeset } from '@xyflow/react';
import type { ProblemView } from '../../../schemas/generated/bridge.v1';
import type { EditorState, EditorStore, SolveResult } from '../editor/store';
import type { XY } from './geometry';
import { reconcileEdges, reconcileNodes, type SymbolNode, type WireEdge } from './nodes';

export interface FlowSnapshot {
  nodes: SymbolNode[];
  edges: WireEdge[];
}

/**
 * The React Flow view of the editor state, outside React so it can be tested and so a store
 * change re-renders the schematic only when nodes or edges really changed. It owns the two bits
 * of view state React Flow needs: measured sizes and the position of a node being dragged.
 */
export class FlowModel {
  private snapshot: FlowSnapshot = { nodes: [], edges: [] };
  private readonly listeners = new Set<() => void>();
  private drag: { id: string; position: XY } | undefined;
  private problems: readonly ProblemView[] | undefined;
  private badges: ReadonlyMap<string, readonly number[]> = new Map();
  private solve: SolveResult | undefined;
  private ledsOff: ReadonlySet<string> = new Set();
  private source: EditorState | undefined;

  constructor(private readonly store: Pick<EditorStore, 'getState'>) {
    this.sync();
  }

  getSnapshot = (): FlowSnapshot => this.snapshot;

  subscribe = (listener: () => void): (() => void) => {
    this.listeners.add(listener);
    return () => this.listeners.delete(listener);
  };

  /** Rebuilds nodes and edges from the store, keeping every unchanged object. */
  sync = (): void => {
    const state = this.store.getState();
    const previous = this.source;
    if (
      previous &&
      previous.components === state.components &&
      previous.wires === state.wires &&
      previous.selection === state.selection &&
      previous.problems === state.problems &&
      previous.solve === state.solve
    ) {
      return;
    }

    this.source = state;
    this.rebuild(state);
  };

  /** The pointer moved a node: it stays where the pointer is until the drag ends. */
  dragTo(id: string, position: XY): void {
    this.drag = { id, position };
    if (this.source) {
      this.rebuild(this.source);
    }
  }

  /** The drag ended or was refused: the node goes back to the core's position for it. */
  endDrag(id: string): void {
    if (this.drag?.id !== id) {
      return;
    }

    this.drag = undefined;
    if (this.source) {
      this.rebuild(this.source);
    }
  }

  /** Applies React Flow's own changes. Only sizes are kept; positions come from dragTo and selection from the store. */
  applyChanges(changes: NodeChangeset<SymbolNode>): void {
    const kept = changes.getByType('dimensions');
    if (kept.length === 0) {
      return;
    }

    const nodes = new NodeChangeset<SymbolNode>(kept).applyTo(this.snapshot.nodes);
    this.publish({ nodes, edges: this.snapshot.edges });
  }

  private rebuild(state: EditorState): void {
    if (state.problems !== this.problems) {
      this.problems = state.problems;
      this.badges = badgesOf(state.problems);
    }

    if (state.solve !== this.solve) {
      this.solve = state.solve;
      this.ledsOff = new Set(state.solve?.ledsOff ?? []);
    }

    const selection = state.selection;
    const nodes = reconcileNodes(this.snapshot.nodes, state.components.values(), {
      selectedId: selection?.kind === 'component' ? selection.id : undefined,
      badges: this.badges,
      ledsOff: this.ledsOff,
      drag: this.drag && state.components.has(this.drag.id) ? this.drag : undefined,
    });
    const edges = reconcileEdges(this.snapshot.edges, state.wires.values(), selection?.kind === 'wire' ? selection.id : undefined);
    if (nodes !== this.snapshot.nodes || edges !== this.snapshot.edges) {
      this.publish({ nodes, edges });
    }
  }

  private publish(snapshot: FlowSnapshot): void {
    this.snapshot = snapshot;
    for (const listener of this.listeners) {
      listener();
    }
  }
}

function badgesOf(problems: readonly ProblemView[]): Map<string, number[]> {
  const badges = new Map<string, number[]>();
  for (const problem of problems) {
    for (const id of problem.componentIds) {
      const list = badges.get(id) ?? [];
      list.push(problem.number);
      badges.set(id, list);
    }
  }

  return badges;
}
