import type { SimulationSeries } from '../../../schemas/generated/bridge.v1';

/** Above this many curves in one plot, the legend gets a filter box (UX-DC). */
export const filterAbove = 8;

/** True when the core marked some curves as the main ones (a .dc sweep). */
export function hasMainCurves(series: readonly SimulationSeries[]): boolean {
  return series.some((item) => item.default === true);
}

/**
 * The curves hidden at first: every curve the core did not mark as a main one. With no curve
 * marked (.ac, .tran, or an older core) nothing is hidden, so the plot shows everything.
 */
export function mainOnlyHidden(series: readonly SimulationSeries[]): ReadonlySet<string> {
  return hasMainCurves(series) ? new Set(series.filter((item) => item.default !== true).map((item) => item.id)) : new Set();
}

/** The curves whose label holds the typed text, ignoring case and accents. An empty filter keeps them all. */
export function filterCurves(series: readonly SimulationSeries[], text: string): SimulationSeries[] {
  const wanted = fold(text.trim());
  return wanted === '' ? [...series] : series.filter((item) => fold(item.label).includes(wanted));
}

/** Shows or hides one curve. */
export function toggleCurve(hidden: ReadonlySet<string>, id: string): ReadonlySet<string> {
  const next = new Set(hidden);
  if (!next.delete(id)) {
    next.add(id);
  }

  return next;
}

/** A key that changes when the plot's curves change, so the legend starts again from the main curves. */
export function curvesKey(series: readonly SimulationSeries[]): string {
  return series.map((item) => `${item.id}${item.default === true ? '*' : ''}`).join('\n');
}

function fold(text: string): string {
  return text.normalize('NFD').replace(/\p{M}/gu, '').toLocaleLowerCase('pt-BR');
}
