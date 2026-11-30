import { useEffect, useLayoutEffect, useState } from 'react';
import {
  Background,
  ConnectionMode,
  ReactFlow,
  ReactFlowProvider,
  useReactFlow,
} from '@xyflow/react';
import type { ComponentType } from '../bridge/generated/bridge';
import { postCommand, subscribe } from '../bridge/client';
import strings from '../i18n/strings.pt-BR.json';
import { ComponentNode } from './ComponentNode';
import { applyHostMessage, createModel, type EditorModel } from './editorModel';
import { reconcileEdges, reconcileNodes, type FlowEdgeView, type FlowNodeView } from './flowView';
import { nodeVoltageLabels } from './flowGraph';
import { formatTemplate, summarizeFrames, summarizeLatency, type FrameSummary } from './stats';
import { WireEdge } from './WireEdge';

const nodeTypes = { component: ComponentNode };
const edgeTypes = { wire: WireEdge };

const library: Array<{ type: ComponentType; label: string }> = [
  { type: 'resistor', label: strings.TypeResistor },
  { type: 'capacitor', label: strings.TypeCapacitor },
  { type: 'inductor', label: strings.TypeInductor },
  { type: 'diode', label: strings.TypeDiode },
  { type: 'led', label: strings.TypeLed },
  { type: 'dc_voltage_source', label: strings.TypeVoltageSource },
  { type: 'solar_panel', label: strings.TypeSolarPanel },
  { type: 'battery', label: strings.TypeBattery },
  { type: 'switch', label: strings.TypeSwitch },
  { type: 'ground', label: strings.TypeGround },
];

export function Editor() {
  return (
    <ReactFlowProvider>
      <EditorCanvas />
    </ReactFlowProvider>
  );
}

function EditorCanvas() {
  const [model, setModel] = useState<EditorModel>(createModel);
  const [rfNodes, setRfNodes] = useState<FlowNodeView[]>([]);
  const [rfEdges, setRfEdges] = useState<FlowEdgeView[]>([]);
  const [armed, setArmed] = useState<ComponentType | null>(null);
  const [diagnostics, setDiagnostics] = useState(false);
  const [showFps, setShowFps] = useState(false);
  const [fps, setFps] = useState<FrameSummary | null>(null);
  const [latency, setLatency] = useState<string | null>(null);
  const [measuring, setMeasuring] = useState(false);
  const { screenToFlowPosition, fitView } = useReactFlow();

  useEffect(() => subscribe((message) => setModel((current) => applyHostMessage(current, message))), []);

  useLayoutEffect(() => {
    setRfNodes((current) => reconcileNodes(current, model));
    setRfEdges((current) => reconcileEdges(current, model.edges));
  }, [model]);

  useEffect(() => {
    if (rfNodes.length > 0) {
      fitView();
    }
  }, [rfNodes.length, fitView]);

  useEffect(() => {
    if (!showFps) {
      return undefined;
    }

    const frameMs: number[] = [];
    let last = performance.now();
    let windowStart = last;
    let handle = 0;
    const tick = (now: number) => {
      const dt = now - last;
      last = now;
      if (dt > 0) {
        frameMs.push(dt);
      }
      if (now - windowStart >= 5000) {
        setFps(summarizeFrames(frameMs, now - windowStart));
        frameMs.length = 0;
        windowStart = now;
      }
      handle = requestAnimationFrame(tick);
    };
    handle = requestAnimationFrame(tick);
    return () => cancelAnimationFrame(handle);
  }, [showFps]);

  const onBeforeDelete = async ({
    nodes: deletedNodes,
    edges: deletedEdges,
  }: {
    nodes: Array<{ id: string }>;
    edges: Array<{ id: string }>;
  }) => {
    for (const edge of deletedEdges) {
      try {
        await postCommand('deleteWire', { wireId: edge.id });
      } catch {
        // The error event restores the last stateChanged.
      }
    }
    for (const node of deletedNodes) {
      try {
        await postCommand('deleteComponent', { componentId: node.id });
      } catch {
        // The error event restores the last stateChanged.
      }
    }
    return false;
  };

  const armedLabel = library.find((item) => item.type === armed)?.label;

  return (
    <div className="editor">
      <aside className="library">
        <h1>{strings.LibraryHeader}</h1>
        {library.map((item) => (
          <button
            key={item.type}
            type="button"
            className={item.type === armed ? 'armed' : ''}
            onClick={() => setArmed(item.type)}
          >
            {item.label}
          </button>
        ))}
      </aside>
      <div className="canvas-column">
        <div className="toolbar">
          <button type="button" onClick={() => void send('requestSolve', {})}>
            {strings.WebCalculate}
          </button>
          <button type="button" onClick={() => setDiagnostics((value) => !value)}>
            {strings.WebDiagnostics}
          </button>
          <span className="hint">{armedLabel ? formatTemplate(strings.PlaceHint, armedLabel) : ''}</span>
        </div>
        {model.notice ? <div className="notice">{model.notice}</div> : null}
        {model.committed && model.committed.problems.length > 0 ? (
          <div className="problems">
            <strong>{strings.WebProblems}</strong>
            {model.committed.problems.map((problem) => (
              <div key={problem.message}>{problem.message}</div>
            ))}
          </div>
        ) : null}
        <div className="canvas">
          <ReactFlow
            nodes={rfNodes}
            edges={rfEdges}
            nodeTypes={nodeTypes}
            edgeTypes={edgeTypes}
            nodeOrigin={[0.5, 0.5]}
            onlyRenderVisibleElements
            forceColorMode="light"
            connectionMode={ConnectionMode.Loose}
            deleteKeyCode={['Delete', 'Backspace']}
            onBeforeDelete={onBeforeDelete}
            onNodesChange={(changes) => {
              setRfNodes((current) => changes.applyTo(current));
            }}
            onEdgesChange={(changes) => {
              setRfEdges((current) => changes.applyTo(current));
            }}
            onNodeDragStop={(_, node) => {
              void send('moveComponent', { componentId: node.id, x: node.position.x, y: node.position.y });
            }}
            onConnect={(connection) => {
              if (!connection.source || !connection.target || !connection.sourceHandle || !connection.targetHandle) {
                return;
              }
              void send('connectPins', {
                from: { componentId: connection.source, pin: connection.sourceHandle },
                to: { componentId: connection.target, pin: connection.targetHandle },
              });
            }}
            onPaneClick={(event) => {
              if (!armed) {
                return;
              }
              const point = screenToFlowPosition({ x: event.clientX, y: event.clientY });
              void send('addComponent', { componentType: armed, x: point.x, y: point.y });
            }}
          >
            <Background color="#5c6b7a" bgColor="#f4f7fb" />
          </ReactFlow>
          {model.solve ? (
            <div className="solve-overlay">
              <div>{strings.ColumnVoltage}</div>
              {nodeVoltageLabels(model.solve).map((display, index) => (
                <div key={`${index}:${display}`}>{display}</div>
              ))}
            </div>
          ) : null}
          {showFps && fps ? (
            <div
              className="fps-overlay"
              data-fps-avg={fps.avg}
              data-fps-p5={fps.p5}
              data-fps-at-least-30={fps.atLeast30}
              data-fps-worst-ms={fps.worstMs}
            >
              {formatTemplate(
                strings.WebFpsReport,
                fps.avg.toFixed(0),
                fps.p5.toFixed(0),
                fps.atLeast30.toFixed(0),
                fps.worstMs.toFixed(1),
              )}
            </div>
          ) : null}
        </div>
        {diagnostics ? (
          <div className="diagnostics">
            <button type="button" disabled={measuring} onClick={() => void measure(model, setLatency, setMeasuring)}>
              {strings.WebMeasureLatency}
            </button>
            <button type="button" onClick={() => setShowFps((value) => !value)}>
              {showFps ? strings.WebHideFps : strings.WebShowFps}
            </button>
            <div>{measuring ? strings.WebMeasuring : latency}</div>
          </div>
        ) : null}
      </div>
    </div>
  );
}

async function send<T extends Parameters<typeof postCommand>[0]>(
  type: T,
  payload: Parameters<typeof postCommand<T>>[1],
): Promise<void> {
  try {
    await postCommand(type, payload);
  } catch {
    // The host error event re-renders the last stateChanged.
  }
}

function hostErrorText(error: unknown): string | null {
  if (!error || typeof error !== 'object' || !('message' in error)) {
    return null;
  }

  return typeof error.message === 'string' ? error.message : null;
}

async function measure(
  model: EditorModel,
  setLatency: (value: string) => void,
  setMeasuring: (value: boolean) => void,
): Promise<void> {
  const component = model.committed?.components[0];
  if (!component) {
    setLatency(strings.WebNoComponent);
    return;
  }

  setMeasuring(true);
  const samples: number[] = [];
  try {
    for (let index = 0; index < 100; index += 1) {
      const x = component.x + (index % 2 === 0 ? 20 : 0);
      const started = performance.now();
      await postCommand('moveComponent', { componentId: component.id, x, y: component.y });
      samples.push(performance.now() - started);
    }
    const latency = summarizeLatency(samples);
    setLatency(
      formatTemplate(
        strings.WebLatencyReport,
        latency.avg.toFixed(1),
        latency.p50.toFixed(1),
        latency.p95.toFixed(1),
        latency.max.toFixed(1),
      ),
    );
  } catch (error) {
    setLatency(hostErrorText(error) ?? strings.WebNoComponent);
  } finally {
    setMeasuring(false);
  }
}
