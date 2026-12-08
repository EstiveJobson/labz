import { describe, expect, it } from 'vitest';
import type { SimulationSeries } from '../../../schemas/generated/bridge.v1';
import { curvesKey, filterCurves, hasMainCurves, mainOnlyHidden, toggleCurve } from './legend';

const curve = (id: string, label: string, main = false): SimulationSeries => ({ id, resultId: id, label, axis: 'V', ...(main ? { default: true } : {}) });

describe('.dc legend (UX-DC)', () => {
  const series = [curve('node.N_BAT.V', 'V(N_BAT)', true), curve('node.N1AB.V', 'V(N1AB)'), curve('node.N_LOAD.V', 'V(N_LOAD)', true)];

  it('hides every curve the core did not mark, and nothing when none is marked', () => {
    expect(hasMainCurves(series)).toBe(true);
    expect([...mainOnlyHidden(series)]).toEqual(['node.N1AB.V']);

    const unmarked = series.map(({ id, label }) => curve(id, label));
    expect(hasMainCurves(unmarked)).toBe(false);
    expect(mainOnlyHidden(unmarked).size).toBe(0);
  });

  it('filters by label ignoring case and accents, and keeps all with an empty filter', () => {
    const named = [curve('a', 'Tensão de V1'), curve('b', 'I(R1)'), curve('c', 'V(LOAD)')];
    expect(filterCurves(named, 'TENSAO').map((item) => item.id)).toEqual(['a']);
    expect(filterCurves(named, ' r1 ').map((item) => item.id)).toEqual(['b']);
    expect(filterCurves(named, '  ')).toHaveLength(3);
    expect(filterCurves(named, 'nada')).toEqual([]);
  });

  it('toggles one curve without touching the others', () => {
    const hidden = toggleCurve(new Set(['x']), 'y');
    expect([...hidden].sort()).toEqual(['x', 'y']);
    expect([...toggleCurve(hidden, 'x')]).toEqual(['y']);
  });

  it('starts over when the curves or their marks change', () => {
    expect(curvesKey(series)).toBe(curvesKey([...series]));
    expect(curvesKey(series)).not.toBe(curvesKey(series.map(({ id, label }) => curve(id, label))));
    expect(curvesKey(series)).not.toBe(curvesKey(series.slice(1)));
  });
});
