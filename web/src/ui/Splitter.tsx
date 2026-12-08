import { useLayoutEffect, useRef, useState, type KeyboardEvent, type PointerEvent } from 'react';
import { ptBR } from '../i18n/pt-BR';
import { bounds, dragSize, isColumn, keyAction, type PanelId, type ResolvedLayout, type Viewport } from './layout';

const labels: Record<PanelId, string> = {
  left: ptBR.resizeLeft,
  right: ptBR.resizeRight,
  results: ptBR.resizeResults,
  simulation: ptBR.resizeSimulation,
};

export interface SplitterProps {
  panel: PanelId;
  /** Which sibling element is the panel: the one before the border or the one after it. */
  side: 'before' | 'after';
  layout: ResolvedLayout;
  viewport: Viewport;
  /** Called while dragging; the size goes straight to the DOM, without a React render of the screen. */
  onPreview: (panel: PanelId, size: number) => void;
  /** Called once a drag or a key press ends with a new size, to store it. */
  onCommit: (panel: PanelId, size: number) => void;
  /** Called on a double click or Home: back to the default size. */
  onReset: (panel: PanelId) => void;
}

interface Drag {
  pointerId: number;
  from: number;
  start: number;
  size: number;
}

/**
 * The border of a resizable panel (UX-RESIZE): drag it with a mouse, pen or finger, move it with the arrow
 * keys (Shift for bigger steps), or double-click it (Home) to go back to the default size. Every panel uses
 * this one piece.
 */
export function Splitter({ panel, side, layout, viewport, onPreview, onCommit, onReset }: SplitterProps) {
  const ref = useRef<HTMLDivElement>(null);
  const drag = useRef<Drag | undefined>(undefined);
  const [dragging, setDragging] = useState(false);
  const column = isColumn(panel);
  const stated = layout[panel];
  const [measured, setMeasured] = useState<number | undefined>(undefined);
  const { min, max } = bounds(panel, layout, viewport);

  // The Resultados dock has no stated size until it is resized: read what it shows.
  useLayoutEffect(() => {
    if (stated === undefined) {
      setMeasured(panelSize(ref.current, side, column));
    }
  }, [stated, side, column, layout, viewport]);

  const current = () => stated ?? panelSize(ref.current, side, column) ?? min;

  const end = (commit: boolean) => {
    const active = drag.current;
    drag.current = undefined;
    setDragging(false);
    document.body.classList.remove('resizing', 'resizing-col', 'resizing-row');
    if (commit && active && active.size !== active.start) {
      onCommit(panel, active.size);
    }
  };

  const onPointerDown = (event: PointerEvent<HTMLDivElement>) => {
    if (event.button !== 0) {
      return;
    }

    event.preventDefault();
    event.currentTarget.setPointerCapture(event.pointerId);
    const start = current();
    drag.current = { pointerId: event.pointerId, from: column ? event.clientX : event.clientY, start, size: start };
    setDragging(true);
    document.body.classList.add('resizing', column ? 'resizing-col' : 'resizing-row');
  };

  const onPointerMove = (event: PointerEvent<HTMLDivElement>) => {
    const active = drag.current;
    if (!active || active.pointerId !== event.pointerId) {
      return;
    }

    const size = dragSize(panel, active.start, (column ? event.clientX : event.clientY) - active.from, layout, viewport);
    if (size !== active.size) {
      active.size = size;
      onPreview(panel, size);
    }
  };

  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    const action = keyAction(panel, event.key, event.shiftKey);
    if (!action) {
      return;
    }

    event.preventDefault();
    if (action === 'reset') {
      onReset(panel);
      return;
    }

    const size = Math.min(max, Math.max(min, current() + action.grow));
    onCommit(panel, size);
  };

  const now = Math.round(stated ?? measured ?? min);
  return (
    <div
      ref={ref}
      role="separator"
      tabIndex={0}
      aria-orientation={column ? 'vertical' : 'horizontal'}
      aria-label={labels[panel]}
      aria-valuemin={min}
      aria-valuemax={max}
      aria-valuenow={Math.min(max, Math.max(min, now))}
      title={ptBR.resizeHint}
      className={`splitter ${column ? 'splitter-col' : 'splitter-row'}${dragging ? ' dragging' : ''}`}
      onPointerDown={onPointerDown}
      onPointerMove={onPointerMove}
      onPointerUp={() => end(true)}
      onPointerCancel={() => end(true)}
      onLostPointerCapture={() => end(true)}
      onDoubleClick={() => onReset(panel)}
      onKeyDown={onKeyDown}
    />
  );
}

function panelSize(element: HTMLElement | null, side: 'before' | 'after', column: boolean): number | undefined {
  const target = side === 'before' ? element?.previousElementSibling : element?.nextElementSibling;
  if (!target) {
    return undefined;
  }

  const rect = target.getBoundingClientRect();
  return Math.round(column ? rect.width : rect.height);
}
