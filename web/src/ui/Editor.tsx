import { useReactFlow } from '@xyflow/react';
import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { AssistantPanel } from '../assistant/AssistantPanel';
import { fitOptions, Schematic } from '../canvas/Schematic';
import { FrameRecorder, measureLatency } from '../diagnostics/meters';
import { useEditor, useEditorContext } from '../editor/context';
import { SimulationPanel } from '../simulation/SimulationPanel';
import { ptBR } from '../i18n/pt-BR';
import { SettingsDialog } from '../settings/SettingsDialog';
import { SimulatedFailure } from './ErrorBoundary';
import { shortcutFor } from './shortcuts';
import { ProblemBanner, SuspendedChip } from './ProblemBanner';
import type { MenuItem } from './Menu';
import { layoutStyle, panelStyle, readLayout, resetPanel, resolveLayout, writeLayout, type LayoutSizes, type PanelId, type Viewport } from './layout';
import { Palette } from './Palette';
import { PropertiesPanel } from './PropertiesPanel';
import { ResultsPanel } from './ResultsPanel';
import { Splitter } from './Splitter';
import { TopBar } from './TopBar';

/** The test schematic size the Diagnóstico menu generates (PRF-1, PRF-2). */
const testSchematicSize = 500;

/** The editor screen from docs/design/mockups/Main.dc.html. */
export function Editor({ coreVersion }: { coreVersion: string }) {
  const { store, actions } = useEditorContext();
  const flow = useReactFlow();
  const schematic = useRef<HTMLDivElement>(null);
  const [recorder] = useState(() => new FrameRecorder());
  const [showFps, setShowFps] = useState(false);
  const [latency, setLatency] = useState<'off' | 'measuring' | 'done'>('off');
  const [failing, setFailing] = useState(false);
  const [simulationOpen, setSimulationOpen] = useState(false);
  const [assistantOpen, setAssistantOpen] = useState(false);
  const [settingsOpen, setSettingsOpen] = useState(false);
  const closeSettings = useCallback(() => setSettingsOpen(false), []);

  // Whether the assistant has a key and which model it uses; the key itself never comes to the web.
  useEffect(() => {
    void actions.requestAssistantStatus();
  }, [actions]);

  // The schematic fits once the nodes of the newly opened drawing are in (the first state, too).
  const [fitRequest, setFitRequest] = useState(1);
  // Whether the person zoomed or panned since the last fit: then a resized panel leaves the view alone.
  const viewMoved = useRef(false);
  const fit = useCallback(() => {
    viewMoved.current = false;
    setFitRequest((value) => value + 1);
  }, []);
  const view = useMemo(
    () => ({ moved: () => (viewMoved.current = true), fitted: () => (viewMoved.current = false) }),
    [],
  );

  // Panel sizes (UX-RESIZE): UI-only state in localStorage, clamped to the window so the schematic stays usable.
  const workspace = useRef<HTMLDivElement>(null);
  const [sizes, setSizes] = useState<LayoutSizes>(() => readLayout(browserStorage()));
  const [viewport, setViewport] = useState<Viewport>(windowViewport);
  useEffect(() => {
    const onResize = () => setViewport(windowViewport());
    window.addEventListener('resize', onResize);
    return () => window.removeEventListener('resize', onResize);
  }, []);
  const layout = useMemo(() => resolveLayout(sizes, viewport), [sizes, viewport]);

  // Never during a drag; after it, two frames later, once React Flow has measured its new size.
  const refitAfterResize = useCallback(() => {
    if (!viewMoved.current) {
      requestAnimationFrame(() => requestAnimationFrame(fit));
    }
  }, [fit]);
  const previewPanel = useCallback((panel: PanelId, size: number) => {
    for (const [name, value] of Object.entries(panelStyle(panel, size))) {
      workspace.current?.style.setProperty(name, value);
    }
  }, []);
  const storeSizes = useCallback(
    (panel: PanelId, next: LayoutSizes) => {
      // The drag preview wrote these straight to the DOM; React writes the stored ones back on render.
      for (const name of Object.keys(panelStyle(panel, 0))) {
        workspace.current?.style.removeProperty(name);
      }

      setSizes(next);
      writeLayout(browserStorage(), next);
      refitAfterResize();
    },
    [refitAfterResize],
  );
  const commitPanel = useCallback((panel: PanelId, size: number) => storeSizes(panel, { ...sizes, [panel]: size }), [sizes, storeSizes]);
  const resetPanelSize = useCallback((panel: PanelId) => storeSizes(panel, resetPanel(sizes, panel)), [sizes, storeSizes]);
  const splitter = { layout, viewport, onPreview: previewPanel, onCommit: commitPanel, onReset: resetPanelSize };

  const center = useCallback(() => {
    const rect = schematic.current?.getBoundingClientRect();
    if (!rect) {
      return { x: 0, y: 0 };
    }

    return flow.screenToFlowPosition({ x: rect.left + rect.width / 2, y: rect.top + rect.height / 2 });
  }, [flow]);

  useEffect(() => {
    const onKey = (event: KeyboardEvent) => {
      if (event.defaultPrevented) {
        return;
      }

      const selection = store.getState().selection;
      switch (shortcutFor(event, isTextField(event.target))) {
        case 'save':
          event.preventDefault();
          if (!event.repeat) {
            actions.save();
          }
          break;
        case 'undo':
          event.preventDefault();
          actions.undo();
          break;
        case 'redo':
          event.preventDefault();
          actions.redo();
          break;
        case 'delete':
          event.preventDefault();
          actions.deleteSelection();
          break;
        case 'rotate':
          if (selection?.kind === 'component') {
            event.preventDefault();
            actions.rotate(selection.id);
          }
          break;
        case 'clearSelection':
          store.select(undefined);
          break;
        default:
          break;
      }
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [actions, store]);

  useEffect(() => {
    if (!showFps) {
      return;
    }

    recorder.reset();
    let frame = requestAnimationFrame(function loop(now) {
      recorder.frame(now);
      frame = requestAnimationFrame(loop);
    });
    const timer = setInterval(() => {
      const samples = recorder.takeIfChanged();
      if (samples) {
        void actions.summarize('frames', samples);
      }
    }, 1000);
    const up = () => recorder.pointer(false);
    window.addEventListener('pointerup', up);
    return () => {
      cancelAnimationFrame(frame);
      clearInterval(timer);
      window.removeEventListener('pointerup', up);
    };
  }, [showFps, recorder, actions]);

  const runLatency = async () => {
    const first = store.getState().components.values().next().value;
    if (!first) {
      store.showToast(ptBR.latencyNeedsComponent);
      return;
    }

    setLatency('measuring');
    const samples = await measureLatency(
      async (at, dragging) => (await actions.move(first.id, at.x, at.y, dragging))?.type === 'statePatch',
      { x: first.x, y: first.y },
    );
    await actions.summarize('latency', samples);
    setLatency('done');
  };

  const diagnostics: MenuItem[] = [
    { label: ptBR.generateTest, onSelect: () => void actions.generateTestSchematic(testSchematicSize).then(fit) },
    { label: ptBR.measureLatency, onSelect: () => void runLatency(), disabled: latency === 'measuring' },
    { label: ptBR.showFps, onSelect: () => setShowFps((value) => !value), checked: showFps },
    { label: ptBR.simulateUiError, onSelect: () => setFailing(true) },
  ];

  return (
    <div className="app">
      {failing && <SimulatedFailure />}
      <TopBar
        coreVersion={coreVersion}
        diagnostics={diagnostics}
        onOpened={fit}
        simulationOpen={simulationOpen}
        onToggleSimulation={() => setSimulationOpen((value) => !value)}
        assistantOpen={assistantOpen}
        onToggleAssistant={() => setAssistantOpen((value) => !value)}
        onOpenSettings={() => setSettingsOpen(true)}
      />
      <div className="workspace" ref={workspace} style={layoutStyle(layout)}>
        <Palette center={center} onWireHint={() => store.showToast(ptBR.wireHint)} />
        <Splitter panel="left" side="before" {...splitter} />
        <main className="main">
          <div
            ref={schematic}
            className="schematic-area"
            aria-label={ptBR.schematic}
            onPointerDown={() => recorder.pointer(true)}
            onWheel={() => recorder.wheel(performance.now())}
          >
            <Schematic fitRequest={fitRequest} onUserMove={view.moved} />
            <SchematicOverlays onOpened={fit} view={view} />
            <DiagnosticsOverlay
              latency={latency}
              showFps={showFps}
              onCloseLatency={() => setLatency('off')}
              onCloseFps={() => setShowFps(false)}
              onResetFps={() => recorder.reset()}
            />
          </div>
          <Splitter key={simulationOpen ? 'simulation' : 'results'} panel={simulationOpen ? 'simulation' : 'results'} side="after" {...splitter} />
          {simulationOpen ? <SimulationPanel /> : <ResultsPanel />}
        </main>
        <Splitter panel="right" side="after" {...splitter} />
        {assistantOpen ?<AssistantPanel onOpenSettings={() => setSettingsOpen(true)} onOpened={fit} /> : <PropertiesPanel />}
      </div>
      {settingsOpen && <SettingsDialog onClose={closeSettings} />}
    </div>
  );
}

function SchematicOverlays({ onOpened, view }: { onOpened: () => void; view: { moved: () => void; fitted: () => void } }) {
  const { store, actions } = useEditorContext();
  const flow = useReactFlow();
  const loaded = useEditor((state) => state.loaded);
  const empty = useEditor((state) => state.components.size === 0);
  const problems = useEditor((state) => state.problems);
  const blocked = useEditor((state) => state.solveStatus?.state === 'blocked');
  const toast = useEditor((state) => state.toast);

  useEffect(() => {
    if (!toast) {
      return;
    }

    const timer = setTimeout(store.dismissToast, 6000);
    return () => clearTimeout(timer);
  }, [toast, store]);

  return (
    <>
      {!empty && <ProblemBanner problems={problems} />}
      {loaded && empty && (
        <div className="empty-state">
          <svg width="132" height="52" viewBox="-26 -26 132 52" aria-hidden="true">
            <rect className="empty-frame" x="-22" y="-22" width="124" height="44" rx="10" />
            <path className="sym" d="M0 0H22M58 0H80" />
            <rect className="sym" x="22" y="-7" width="36" height="14" rx="1.5" />
          </svg>
          <p className="empty-title">{ptBR.emptyTitle}</p>
          <p className="empty-body">{ptBR.emptyText}</p>
          <div className="actions-row">
            <button type="button" className="button button-primary" onClick={() => void actions.send('openProject', { example: 'REF-1' }).then(onOpened)}>
              {ptBR.openExample}
            </button>
            <button type="button" className="button" onClick={() => void actions.send('openProject', {}).then(onOpened)}>
              {ptBR.openProject}
            </button>
          </div>
        </div>
      )}
      {blocked && !empty && <SuspendedChip />}
      {toast && (
        <div className="toast" role="alert" key={toast.serial}>
          <span>{toast.message}</span>
          <button type="button" className="icon-button" aria-label={ptBR.dismiss} onClick={store.dismissToast}>
            ×
          </button>
        </div>
      )}
      <div className="zoom">
        <button
          type="button"
          className="zoom-button"
          aria-label={ptBR.zoomOut}
          title={ptBR.zoomOut}
          onClick={() => {
            view.moved();
            void flow.zoomOut();
          }}
        >
          −
        </button>
        <button
          type="button"
          className="zoom-button"
          aria-label={ptBR.zoomIn}
          title={ptBR.zoomIn}
          onClick={() => {
            view.moved();
            void flow.zoomIn();
          }}
        >
          +
        </button>
        <div className="zoom-divider" />
        <button
          type="button"
          className="zoom-fit"
          onClick={() => {
            view.fitted();
            void flow.fitView(fitOptions);
          }}
        >
          {ptBR.fit}
        </button>
      </div>
    </>
  );
}

function DiagnosticsOverlay({
  latency,
  showFps,
  onCloseLatency,
  onCloseFps,
  onResetFps,
}: {
  latency: 'off' | 'measuring' | 'done';
  showFps: boolean;
  onCloseLatency: () => void;
  onCloseFps: () => void;
  onResetFps: () => void;
}) {
  const summaries = useEditor((state) => state.diagnostics);
  if (latency === 'off' && !showFps) {
    return null;
  }

  return (
    <div className="diagnostics">
      {latency !== 'off' && (
        <section className="diag-box" aria-label={ptBR.latencyTitle}>
          <div className="diag-head">
            <p className="label">{ptBR.latencyTitle}</p>
            <button type="button" className="icon-button" aria-label={ptBR.dismiss} onClick={onCloseLatency}>
              ×
            </button>
          </div>
          {latency === 'measuring' ? <p className="hint">{ptBR.measuring}</p> : <SummaryList items={summaries.latency} />}
        </section>
      )}
      {showFps && (
        <section className="diag-box" aria-label={ptBR.framesTitle}>
          <div className="diag-head">
            <p className="label">{ptBR.framesTitle}</p>
            <button type="button" className="text-button" onClick={onResetFps}>
              {ptBR.reset}
            </button>
            <button type="button" className="icon-button" aria-label={ptBR.dismiss} onClick={onCloseFps}>
              ×
            </button>
          </div>
          <SummaryList items={summaries.frames} />
          <p className="hint">{ptBR.framesHint}</p>
        </section>
      )}
    </div>
  );
}

function SummaryList({ items }: { items: readonly { id: string; label: string; display: string }[] | undefined }) {
  if (!items) {
    return null;
  }

  return (
    <dl className="diag-list">
      {items.map((item) => (
        <div key={item.id} className="diag-item">
          <dt>{item.label}</dt>
          <dd className="mono">{item.display}</dd>
        </div>
      ))}
    </dl>
  );
}

/** Typing in a field keeps the field's own keys (Delete, Backspace, Ctrl+Z, Ctrl+Y). */
export function isTextField(target: EventTarget | null): boolean {
  if (typeof HTMLElement === 'undefined' || !(target instanceof HTMLElement)) {
    return false;
  }

  return target.isContentEditable || target.tagName === 'INPUT' || target.tagName === 'TEXTAREA' || target.tagName === 'SELECT';
}

/** The window size, for clamping the panels. */
function windowViewport(): Viewport {
  return typeof window === 'undefined' ? { width: 1280, height: 800 } : { width: window.innerWidth, height: window.innerHeight };
}

/** localStorage, or nothing when the page may not use it. */
function browserStorage(): Storage | undefined {
  try {
    return typeof localStorage === 'undefined' ? undefined : localStorage;
  } catch {
    return undefined;
  }
}
