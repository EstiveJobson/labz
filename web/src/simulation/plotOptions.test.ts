import { describe, expect, it } from 'vitest';
import type { SimulationResult } from '../editor/store';
import { simulationResult } from '../test/fixtures';
import { plotData, plotGroups, plotOptions, ticksThatFit } from './plotOptions';

function result(): SimulationResult {
  const payload = { ...simulationResult().payload };
  delete payload.part;
  return payload;
}

describe('plot options', () => {
  // SIM-5: a Bode result is two plots over the same log frequency axis, gain above phase.
  it('splits a Bode result into a gain plot and a phase plot over a log x axis', () => {
    const groups = plotGroups(result());

    expect(groups.map((group) => group.axis.id)).toEqual(['dB', '°']);
    expect(groups.map((group) => group.series.map((series) => series.label))).toEqual([['Ganho de V(OUT)'], ['Fase de V(OUT)']]);
    expect(groups.map((group) => group.columns)).toEqual([[1], [2]]);

    const options = plotOptions(groups[0]!, { width: 600, height: 200 });
    expect(options.scales!.x!.distr).toBe(3);
    expect(options.scales!.y!.distr).toBe(1);
  });

  // BRG-2: tick positions and labels are the core's; the ranges are the core's; uPlot shows no number of its own.
  it('uses the core ticks, labels and ranges, with the legend and cursor off', () => {
    const data = result();
    const [gain] = plotGroups(data);
    const options = plotOptions(gain!, { width: 600, height: 200 });
    const [xAxis, yAxis] = options.axes!;
    const self = {} as never;

    expect(options.legend!.show).toBe(false);
    expect(options.cursor!.show).toBe(false);
    expect(typeof xAxis!.splits === 'function' && xAxis!.splits(self, 0, 0, 0, 0, 0)).toEqual([10, 1000, 100000]);
    expect(typeof xAxis!.values === 'function' && xAxis!.values(self, [10, 1000, 100000], 0, 0, 0)).toEqual(['10 Hz', '1 kHz', '100 kHz']);
    expect(typeof yAxis!.values === 'function' && yAxis!.values(self, [-40, -20, 0], 1, 0, 0)).toEqual(['-40 dB', '-20 dB', '0 dB']);
    expect(xAxis!.label).toBe('Frequência (Hz)');
    expect(yAxis!.label).toBe('Ganho (dB)');
    const xRange = options.scales!.x!.range;
    const yRange = options.scales!.y!.range;
    expect(typeof xRange === 'function' && xRange(self, 1, 2, 'x')).toEqual([10, 100000]);
    expect(typeof yRange === 'function' && yRange(self, 1, 2, 'y')).toEqual([-40, 0]);
    expect(options.series.slice(1).map((series) => series.label)).toEqual(['Ganho de V(OUT)']);
  });

  // PR16-P3-3 (W04): a tick the core did not label shows no text, never a number uPlot made up.
  it('leaves a tick with no core label empty', () => {
    const [gain] = plotGroups(result());
    const xAxis = plotOptions(gain!, { width: 600, height: 200 }).axes![0]!;
    const self = {} as never;

    expect(typeof xAxis.values === 'function' && xAxis.values(self, [10, 50, 1000], 0, 0, 0)).toEqual(['10 Hz', '', '1 kHz']);
  });

  it('drops ticks that would overlap on a short plot and keeps the core labels for the rest', () => {
    expect(ticksThatFit([0, 5, 10, 15, 20], 200, 22)).toEqual([0, 5, 10, 15, 20]);
    expect(ticksThatFit([0, 5, 10, 15, 20], 60, 22)).toEqual([0, 10, 20]);
    expect(ticksThatFit([0, 5, 10, 15, 20], undefined, 22)).toEqual([0, 5, 10, 15, 20]);

    const [gain] = plotGroups(result());
    const yAxis = plotOptions(gain!, { width: 600, height: 60 }).axes![1]!;
    const short = { bbox: { left: 0, top: 0, width: 600, height: 30 } } as never;
    expect(typeof yAxis.splits === 'function' && yAxis.splits(short, 1, 0, 0, 0, 0)).toEqual([-40, 0]);
    expect(typeof yAxis.values === 'function' && yAxis.values(short, [-40, 0], 1, 0, 0)).toEqual(['-40 dB', '0 dB']);
  });

  it('turns rows into columns and leaves gaps where ngspice gave no number', () => {
    const rows: SimulationResult['rows'] = [[10, -0.1, -0.5], [100, null, -5], [null, 1, 1], [1000, -3, -45]];
    const data = { ...result(), rows };
    const [gain, phase] = plotGroups(data);

    expect(plotData(data, gain!)).toEqual([[10, 100, 1000], [-0.1, null, -3]]);
    expect(plotData(data, phase!)).toEqual([[10, 100, 1000], [-0.5, -5, -45]]);
  });

  it('draws nothing for an operating point', () => {
    expect(plotGroups({ ...result(), analysis: 'op', axes: [], series: [], rows: [] })).toEqual([]);
  });
});
