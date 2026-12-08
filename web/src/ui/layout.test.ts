import { describe, expect, it } from 'vitest';
import {
  bounds,
  defaultSize,
  dragSize,
  keyAction,
  layoutStyle,
  minSchematic,
  readLayout,
  resetPanel,
  resolveLayout,
  storageKey,
  topBarHeight,
  writeLayout,
  type LayoutSizes,
} from './layout';

const desktop = { width: 1600, height: 900 };

class MemoryStorage {
  readonly items = new Map<string, string>();

  getItem(key: string): string | null {
    return this.items.get(key) ?? null;
  }

  setItem(key: string, value: string): void {
    this.items.set(key, value);
  }

  removeItem(key: string): void {
    this.items.delete(key);
  }
}

describe('panel sizes (UX-RESIZE)', () => {
  it('uses the defaults when nothing is stored', () => {
    expect(resolveLayout({}, desktop)).toEqual({
      left: 232,
      right: 304,
      results: undefined,
      simulation: Math.round((desktop.height - topBarHeight) * 0.62),
    });
    expect(defaultSize('results', desktop)).toBeUndefined();
  });

  it('clamps each panel to its minimum and maximum', () => {
    expect(resolveLayout({ left: 40, right: 100, results: 10, simulation: 5 }, desktop)).toMatchObject({
      left: 180,
      right: 260,
      results: 120,
      simulation: 120,
    });

    const big = resolveLayout({ left: 5000, right: 5000, results: 5000, simulation: 5000 }, desktop);
    expect(big.left).toBe(420);
    expect(big.right).toBe(560);
    // A dock stops at 70% of the window, and leaves the schematic its 200 px.
    const dockMax = Math.min(Math.round(desktop.height * 0.7), desktop.height - topBarHeight - minSchematic.height);
    expect(big.results).toBe(dockMax);
    expect(big.simulation).toBe(dockMax);
  });

  it('narrows the side panels, the right one first, so a small window keeps the schematic', () => {
    const small = { width: 900, height: 500 };
    const layout = resolveLayout({ left: 400, right: 500 }, small);
    expect(layout.right).toBe(260);
    expect(layout.left).toBe(small.width - minSchematic.width - 260);
    expect(small.width - layout.left - layout.right).toBeGreaterThanOrEqual(minSchematic.width);

    const tiny = resolveLayout({}, { width: 700, height: 300 });
    expect(tiny).toMatchObject({ left: 180, right: 260 });
    expect(300 - topBarHeight - tiny.simulation).toBeLessThan(minSchematic.height);
    expect(tiny.simulation).toBe(120);
  });

  it('keeps a dragged border within the bounds next to the other panels', () => {
    const layout = resolveLayout({}, desktop);
    expect(dragSize('left', 232, 50, layout, desktop)).toBe(282);
    expect(dragSize('left', 232, -500, layout, desktop)).toBe(180);
    expect(dragSize('right', 304, -100, layout, desktop)).toBe(404);
    expect(dragSize('right', 304, 400, layout, desktop)).toBe(260);
    expect(dragSize('results', 200, -60, layout, desktop)).toBe(260);
    expect(dragSize('simulation', 300, 1000, layout, desktop)).toBe(120);

    const narrow = { width: 1000, height: 900 };
    const squeezed = resolveLayout({}, narrow);
    expect(bounds('left', squeezed, narrow).max).toBe(narrow.width - minSchematic.width - squeezed.right);
  });

  it('stores and reads the sizes under labz.layout.v1', () => {
    const storage = new MemoryStorage();
    const sizes: LayoutSizes = { left: 300, results: 240 };
    writeLayout(storage, sizes);
    expect(JSON.parse(storage.getItem(storageKey)!)).toEqual(sizes);
    expect(readLayout(storage)).toEqual(sizes);

    writeLayout(storage, {});
    expect(storage.getItem(storageKey)).toBeNull();
  });

  it('ignores corrupted or unknown stored values and clamps out-of-range ones', () => {
    const storage = new MemoryStorage();
    for (const text of ['{not json', '[1,2]', 'null', '"left"', '42']) {
      storage.setItem(storageKey, text);
      expect(readLayout(storage)).toEqual({});
    }

    storage.setItem(storageKey, JSON.stringify({ left: 'wide', right: -4, results: null, simulation: Infinity, other: 9, v: 2 }));
    expect(readLayout(storage)).toEqual({});

    storage.setItem(storageKey, JSON.stringify({ left: 9999, right: 1 }));
    expect(resolveLayout(readLayout(storage), desktop)).toMatchObject({ left: 420, right: 260 });
    expect(readLayout(undefined)).toEqual({});
    expect(readLayout({ getItem: () => { throw new Error('denied'); } })).toEqual({});
    expect(() => writeLayout({ setItem: () => { throw new Error('full'); }, removeItem: () => undefined }, { left: 200 })).not.toThrow();
  });

  it('resets one panel to its default and keeps the others', () => {
    const sizes = resetPanel({ left: 300, right: 400 }, 'left');
    expect(sizes).toEqual({ right: 400 });
    expect(resolveLayout(sizes, desktop).left).toBe(232);
  });

  it('moves a border by 16 px with the arrows, 64 px with Shift, and resets with Home', () => {
    expect(keyAction('left', 'ArrowRight', false)).toEqual({ grow: 16 });
    expect(keyAction('left', 'ArrowLeft', true)).toEqual({ grow: -64 });
    expect(keyAction('right', 'ArrowLeft', false)).toEqual({ grow: 16 });
    expect(keyAction('results', 'ArrowUp', false)).toEqual({ grow: 16 });
    expect(keyAction('simulation', 'ArrowDown', true)).toEqual({ grow: -64 });
    expect(keyAction('left', 'ArrowUp', false)).toBeUndefined();
    expect(keyAction('results', 'Home', false)).toBe('reset');
  });

  it('turns the sizes into CSS variables; a sized Resultados dock drops its natural cap', () => {
    expect(layoutStyle(resolveLayout({}, desktop))).toEqual({
      '--panel-left': '232px',
      '--panel-right': '304px',
      '--panel-simulation': `${Math.round((desktop.height - topBarHeight) * 0.62)}px`,
    });
    expect(layoutStyle(resolveLayout({ results: 250 }, desktop))).toMatchObject({ '--panel-results': '250px', '--panel-results-max': 'none' });
  });
});
