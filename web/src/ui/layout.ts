// Panel sizes of the editor screen (UX-RESIZE). Layout is UI-only state: it lives in localStorage and never
// goes to the core. Every panel resizes through the shared Splitter and the rules below.

/** The resizable panels: the component library, the right slot (Propriedades or Assistente) and the two docks. */
export type PanelId = 'left' | 'right' | 'results' | 'simulation';

/** Stored sizes in CSS pixels. A missing size means the panel's default. */
export type LayoutSizes = Partial<Record<PanelId, number>>;

export interface Viewport {
  width: number;
  height: number;
}

/** The sizes on screen. `results` is undefined while the Resultados dock keeps its natural height. */
export interface ResolvedLayout {
  left: number;
  right: number;
  results: number | undefined;
  simulation: number;
}

export const storageKey = 'labz.layout.v1';
export const panelIds: readonly PanelId[] = ['left', 'right', 'results', 'simulation'];

/** The schematic always keeps at least this much room. */
export const minSchematic = { width: 320, height: 200 } as const;

/** The top bar's height (app.css .topbar), above the workspace. */
export const topBarHeight = 56;

/** Arrow keys move a border this far; with Shift, `bigStep`. */
export const keyStep = 16;
export const bigStep = 64;

const fixed = {
  left: { min: 180, max: 420, initial: 232 },
  right: { min: 260, max: 560, initial: 304 },
} as const;

const dockMin = 120;
const dockMaxShare = 0.7;
const simulationShare = 0.62;

/** Whether the panel's border moves left and right (a vertical separator) or up and down. */
export function isColumn(panel: PanelId): boolean {
  return panel === 'left' || panel === 'right';
}

/** The default size, or undefined for the Resultados dock, which keeps its natural height. */
export function defaultSize(panel: PanelId, viewport: Viewport): number | undefined {
  switch (panel) {
    case 'left':
    case 'right':
      return fixed[panel].initial;
    case 'simulation':
      return Math.round(workspaceHeight(viewport) * simulationShare);
    default:
      return undefined;
  }
}

/** The smallest and largest size of a panel in this window, next to the other panels as laid out. */
export function bounds(panel: PanelId, layout: ResolvedLayout, viewport: Viewport): { min: number; max: number } {
  if (panel === 'left' || panel === 'right') {
    const other = panel === 'left' ? layout.right : layout.left;
    const { min, max } = fixed[panel];
    return { min, max: Math.max(min, Math.min(max, viewport.width - minSchematic.width - other)) };
  }

  const max = Math.min(viewport.height * dockMaxShare, workspaceHeight(viewport) - minSchematic.height);
  return { min: dockMin, max: Math.max(dockMin, Math.round(max)) };
}

/**
 * The sizes to show: stored sizes clamped to each panel's range, defaults for the rest, and the side panels
 * narrowed (the right one first) when the window is too small to leave the schematic its minimum width.
 */
export function resolveLayout(sizes: LayoutSizes, viewport: Viewport): ResolvedLayout {
  let left = clamp(sizes.left ?? fixed.left.initial, fixed.left.min, fixed.left.max);
  let right = clamp(sizes.right ?? fixed.right.initial, fixed.right.min, fixed.right.max);
  let excess = left + right + minSchematic.width - viewport.width;
  if (excess > 0) {
    const fromRight = Math.min(excess, right - fixed.right.min);
    right -= fromRight;
    excess -= fromRight;
    left -= Math.min(excess, left - fixed.left.min);
  }

  const partial = { left, right, results: undefined, simulation: 0 };
  const dock = bounds('results', partial, viewport);
  const results = sizes.results === undefined ? undefined : clamp(sizes.results, dock.min, dock.max);
  const simulation = clamp(sizes.simulation ?? defaultSize('simulation', viewport)!, dock.min, dock.max);
  return { left, right, results, simulation };
}

/** The size after dragging the border `delta` pixels (right and down are positive), within the panel's bounds. */
export function dragSize(panel: PanelId, start: number, delta: number, layout: ResolvedLayout, viewport: Viewport): number {
  // The left panel grows to the right; the right panel and the docks grow toward the schematic.
  const grown = panel === 'left' ? start + delta : start - delta;
  const { min, max } = bounds(panel, layout, viewport);
  return clamp(Math.round(grown), min, max);
}

/** What a key does on a focused border: grow or shrink by a step, reset, or nothing. */
export function keyAction(panel: PanelId, key: string, shift: boolean): { grow: number } | 'reset' | undefined {
  if (key === 'Home') {
    return 'reset';
  }

  const step = shift ? bigStep : keyStep;
  const [grow, shrink] =
    panel === 'left' ? ['ArrowRight', 'ArrowLeft'] : panel === 'right' ? ['ArrowLeft', 'ArrowRight'] : ['ArrowUp', 'ArrowDown'];
  return key === grow ? { grow: step } : key === shrink ? { grow: -step } : undefined;
}

/** The stored sizes with one panel back to its default. */
export function resetPanel(sizes: LayoutSizes, panel: PanelId): LayoutSizes {
  const next = { ...sizes };
  delete next[panel];
  return next;
}

/** Reads the stored sizes; missing, corrupted or unknown values are ignored, out-of-range ones are clamped later. */
export function readLayout(storage: Pick<Storage, 'getItem'> | undefined): LayoutSizes {
  let parsed: unknown;
  try {
    const text = storage?.getItem(storageKey);
    parsed = text ? JSON.parse(text) : undefined;
  } catch {
    return {};
  }

  if (typeof parsed !== 'object' || parsed === null || Array.isArray(parsed)) {
    return {};
  }

  const sizes: LayoutSizes = {};
  for (const panel of panelIds) {
    const value = (parsed as Record<string, unknown>)[panel];
    if (typeof value === 'number' && Number.isFinite(value) && value > 0) {
      sizes[panel] = value;
    }
  }

  return sizes;
}

/** Stores the sizes; a storage that refuses (full, disabled) keeps the sizes for this session only. */
export function writeLayout(storage: Pick<Storage, 'setItem' | 'removeItem'> | undefined, sizes: LayoutSizes): void {
  try {
    if (Object.keys(sizes).length === 0) {
      storage?.removeItem(storageKey);
    } else {
      storage?.setItem(storageKey, JSON.stringify(sizes));
    }
  } catch {
    // Layout is a convenience; losing it is fine.
  }
}

/** The CSS custom properties that size the panels (app.css). */
export function layoutStyle(layout: ResolvedLayout): Record<string, string> {
  return Object.assign(
    {},
    ...panelIds.map((panel) => {
      const size = layout[panel];
      return size === undefined ? {} : panelStyle(panel, size);
    }),
  ) as Record<string, string>;
}

/** The CSS custom properties of one panel at one size. A sized Resultados dock drops its natural 42% cap. */
export function panelStyle(panel: PanelId, size: number): Record<string, string> {
  const style: Record<string, string> = { [`--panel-${panel}`]: `${size}px` };
  if (panel === 'results') {
    style['--panel-results-max'] = 'none';
  }

  return style;
}

function workspaceHeight(viewport: Viewport): number {
  return Math.max(0, viewport.height - topBarHeight);
}

function clamp(value: number, min: number, max: number): number {
  return Math.min(max, Math.max(min, value));
}
