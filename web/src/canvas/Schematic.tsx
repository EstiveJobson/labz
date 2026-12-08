import {
  Background,
  BackgroundVariant,
  ConnectionMode,
  ReactFlow,
  useReactFlow,
  useViewportStore,
  type Connection,
  type EdgeTypes,
  type NodeChangeset,
  type NodeTypes,
  type OnNodeDrag,
  type ReactFlowProps,
} from '@xyflow/react';
import { useCallback, useEffect, useRef, useState, useSyncExternalStore, type DragEvent } from 'react';
import type { ComponentType } from '../../../schemas/generated/bridge.v1';
import { useEditorContext } from '../editor/context';
import { FlowModel } from './flowModel';
import { detailFor, gridSize, pinOneAt } from './geometry';
import { MoveSender } from './moveSender';
import type { SymbolNode as SymbolNodeType, WireEdge as WireEdgeType } from './nodes';
import { SymbolNode } from './SymbolNode';
import { WireEdge } from './WireEdge';

/** The data type a palette tile puts on a drag, so the schematic knows what to place. */
export const paletteDragType = 'application/x-labz-component';

const nodeTypes: NodeTypes = { symbol: SymbolNode };
const edgeTypes: EdgeTypes = { wire: WireEdge };

/**
 * React Flow settings carried over from the M1.5 spike's performance lessons:
 * - onlyRenderVisibleElements keeps a 500-component schematic cheap to draw;
 * - forceColorMode "light" keeps React Flow off the system theme, whose dark pane flashed black
 *   during drags; the black look comes from the tokens and an opaque canvas pane instead;
 * - no elevation on select, so selecting does not reorder and re-render every node.
 * Deleting, selecting and connecting go through the core, so React Flow's own keys are off.
 */
export const flowProps = {
  onlyRenderVisibleElements: true,
  forceColorMode: 'light',
  connectionMode: ConnectionMode.Loose,
  snapToGrid: true,
  snapGrid: [gridSize, gridSize],
  minZoom: 0.2,
  maxZoom: 4,
  deleteKeyCode: null,
  selectionKeyCode: null,
  multiSelectionKeyCode: null,
  selectNodesOnDrag: false,
  elevateNodesOnSelect: false,
  elevateEdgesOnSelect: false,
  zoomOnDoubleClick: false,
  nodeDragThreshold: 1,
  proOptions: { hideAttribution: true },
} as const satisfies Partial<ReactFlowProps<SymbolNodeType, WireEdgeType>>;

export const fitOptions = { padding: 0.15, maxZoom: 1.5 } as const;

/**
 * `fitRequest` grows when the view should fit the drawing, as after opening a project; the fit waits for the new nodes.
 * `onUserMove` runs when the person starts a zoom or a pan (not when the app fits the view).
 */
export function Schematic({ fitRequest, onUserMove }: { fitRequest: number; onUserMove?: () => void }) {
  const { store, actions } = useEditorContext();
  const [model] = useState(() => new FlowModel(store));
  const flow = useReactFlow<SymbolNodeType, WireEdgeType>();
  const senders = useRef(new Map<string, MoveSender>());
  const detail = useViewportStore((state) => detailFor(state.transform[2]));

  useEffect(() => {
    model.sync();
    return store.subscribe(model.sync);
  }, [model, store]);

  const { nodes, edges } = useSyncExternalStore(model.subscribe, model.getSnapshot);
  const fitted = useRef(0);

  useEffect(() => {
    if (fitRequest !== fitted.current && nodes.length > 0) {
      fitted.current = fitRequest;
      void flow.fitView(fitOptions);
    }
  }, [fitRequest, nodes, flow]);

  const onNodesChange = useCallback(
    (changes: NodeChangeset<SymbolNodeType>) => {
      model.applyChanges(changes);
      for (const change of changes.getByType('position')) {
        if (change.position && change.dragging) {
          const component = store.getState().components.get(change.id);
          const sender = senders.current.get(change.id);
          if (component && sender) {
            model.dragTo(change.id, change.position);
            sender.update(pinOneAt(component, change.position));
          }
        }
      }
    },
    [model, store],
  );

  const onNodeDragStart: OnNodeDrag<SymbolNodeType> = useCallback(
    (_event, node) => {
      store.select({ kind: 'component', id: node.id });
      senders.current.set(
        node.id,
        new MoveSender(async (at, dragging) => (await actions.move(node.id, at.x, at.y, dragging))?.type === 'statePatch'),
      );
    },
    [actions, store],
  );

  const onNodeDragStop: OnNodeDrag<SymbolNodeType> = useCallback(
    (_event, node) => {
      const sender = senders.current.get(node.id);
      senders.current.delete(node.id);
      if (!sender) {
        return;
      }

      // Refused or not, the node then shows where the core says it is (BRG-3).
      void sender.finish(pinOneAt(node.data.component, node.position)).finally(() => model.endDrag(node.id));
    },
    [model],
  );

  const onConnect = useCallback(
    (connection: Connection) => {
      if (connection.sourceHandle && connection.targetHandle) {
        actions.connect({ componentId: connection.source, pin: connection.sourceHandle }, { componentId: connection.target, pin: connection.targetHandle });
      }
    },
    [actions],
  );

  const onDragOver = useCallback((event: DragEvent) => {
    if (event.dataTransfer.types.includes(paletteDragType)) {
      event.preventDefault();
      event.dataTransfer.dropEffect = 'copy';
    }
  }, []);

  const onDrop = useCallback(
    (event: DragEvent) => {
      const type = event.dataTransfer.getData(paletteDragType) as ComponentType | '';
      if (!type) {
        return;
      }

      event.preventDefault();
      const at = flow.screenToFlowPosition({ x: event.clientX, y: event.clientY });
      void actions.addComponent(type, at.x, at.y);
    },
    [actions, flow],
  );

  return (
    <ReactFlow<SymbolNodeType, WireEdgeType>
      {...flowProps}
      className={`schematic detail-${detail}`}
      nodes={nodes}
      edges={edges}
      nodeTypes={nodeTypes}
      edgeTypes={edgeTypes}
      onNodesChange={onNodesChange}
      onNodeDragStart={onNodeDragStart}
      onNodeDragStop={onNodeDragStop}
      onNodeClick={(_event, node) => store.select({ kind: 'component', id: node.id })}
      onEdgeClick={(_event, edge) => store.select({ kind: 'wire', id: edge.id })}
      onPaneClick={() => store.select(undefined)}
      onConnect={onConnect}
      onMoveStart={(event) => {
        if (event) {
          onUserMove?.();
        }
      }}
      onDragOver={onDragOver}
      onDrop={onDrop}
    >
      <Background variant={BackgroundVariant.Dots} gap={gridSize} size={1.3} color="var(--lz-canvas-grid-dot)" />
    </ReactFlow>
  );
}
