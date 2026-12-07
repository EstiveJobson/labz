import type uPlot from 'uplot';
import type { SimulationAxis, SimulationSeries } from '../../../schemas/generated/bridge.v1';
import type { SimulationResult } from '../editor/store';

/**
 * Curve colors on the dark canvas, from docs/design/tokens.css where a token exists (accent, warn,
 * danger, silver). A canvas cannot read CSS variables, so they are repeated here.
 */
export const seriesColors = ['#4d9fff', '#ffb224', '#3ecf8e', '#ff6363', '#c792ea', '#5fd4d4', '#f78c6c', '#b8b8b8'] as const;

const axisText = '#9a9a9a';
const gridLine = 'rgba(232, 232, 232, 0.08)';
const tickFont = "11px 'JetBrains Mono', 'Cascadia Mono', Consolas, monospace";
const labelFont = "12px 'Segoe UI Variable Text', 'Segoe UI', system-ui, sans-serif";

/** One plot: a value axis of the result with its curves, drawn against the shared x axis. */
export interface PlotGroup {
  x: SimulationAxis;
  axis: SimulationAxis;
  series: readonly SimulationSeries[];
  /** Index in each row of every curve in `series`. */
  columns: readonly number[];
}

/**
 * One plot per value axis, all over the same x axis: a Bode result is gain above phase, a sweep is
 * volts above amperes. An operating point has no axes and no plots.
 */
export function plotGroups(result: SimulationResult): PlotGroup[] {
  const x = result.axes.find((axis) => axis.id === 'x');
  if (!x) {
    return [];
  }

  return result.axes
    .filter((axis) => axis.id !== 'x')
    .map((axis) => {
      const columns: number[] = [];
      const series: SimulationSeries[] = [];
      result.series.forEach((item, index) => {
        if (item.axis === axis.id) {
          series.push(item);
          columns.push(index + 1);
        }
      });
      return { x, axis, series, columns };
    })
    .filter((group) => group.series.length > 0);
}

/** The rows as uPlot columns: x first, then each curve of the group. A point ngspice did not give is a gap. */
export function plotData(result: SimulationResult, group: PlotGroup): uPlot.AlignedData {
  const rows = result.rows.filter((row) => typeof row[0] === 'number');
  const xs = rows.map((row) => row[0] as number);
  return [xs, ...group.columns.map((column) => rows.map((row) => row[column] ?? null))];
}

/**
 * uPlot options that show only what the core decided (BRG-2): the ranges are the core's min and
 * max, the ticks sit where the core put them and read the core's labels. The legend and the cursor
 * are off, so uPlot never formats a number of its own.
 */
export function plotOptions(group: PlotGroup, size: { width: number; height: number }): uPlot.Options {
  const { x, axis } = group;
  return {
    width: size.width,
    height: size.height,
    legend: { show: false },
    cursor: { show: false },
    scales: {
      x: { time: false, distr: x.scale === 'log' ? 3 : 1, log: 10, range: () => [x.min, x.max] },
      y: { distr: axis.scale === 'log' ? 3 : 1, log: 10, range: () => [axis.min, axis.max] },
    },
    axes: [axisOptions('x', x), axisOptions('y', axis)],
    series: [
      {},
      ...group.series.map((item, index) => ({
        label: item.label,
        stroke: seriesColor(index),
        width: 1.5,
        points: { show: false },
        spanGaps: false,
      })),
    ],
  };
}

export function seriesColor(index: number): string {
  return seriesColors[index % seriesColors.length]!;
}

// Closest two tick labels may sit, in CSS pixels, before every other one is dropped.
const minTickSpace = { x: 80, y: 22 } as const;

/**
 * The core's ticks that fit: on a short plot every second (or third…) tick is dropped so labels do
 * not overlap. Which ticks to draw is a layout choice; their positions and labels stay the core's.
 */
export function ticksThatFit(values: readonly number[], lengthPx: number | undefined, minSpace: number): number[] {
  if (values.length < 2 || lengthPx === undefined || lengthPx <= 0) {
    return [...values];
  }

  const spacing = lengthPx / (values.length - 1);
  const step = Math.max(1, Math.ceil(minSpace / spacing));
  return values.filter((_, index) => index % step === 0);
}

function axisOptions(scale: 'x' | 'y', axis: SimulationAxis): uPlot.Axis {
  const ticks = axis.ticks.map((tick) => tick.value);
  const labels = new Map(axis.ticks.map((tick) => [tick.value, tick.display]));
  return {
    scale,
    label: axis.label,
    labelFont,
    font: tickFont,
    stroke: axisText,
    size: scale === 'y' ? 76 : 44,
    grid: { stroke: gridLine, width: 1 },
    ticks: { stroke: gridLine, width: 1, size: 4 },
    splits: (self) => {
      // bbox is in canvas pixels; the spacing rule is in CSS pixels.
      const box = (self as Partial<uPlot>).bbox;
      const length = box === undefined ? undefined : (scale === 'y' ? box.height : box.width) / (globalThis.devicePixelRatio || 1);
      return ticksThatFit(ticks, length, minTickSpace[scale]);
    },
    values: (_self, splits) => splits.map((value) => labels.get(value) ?? ''),
  };
}
