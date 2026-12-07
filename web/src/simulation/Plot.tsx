import { useEffect, useRef } from 'react';
import type uPlot from 'uplot';
import 'uplot/dist/uPlot.min.css';
import type { SimulationResult } from '../editor/store';
import { plotData, plotOptions, type PlotGroup } from './plotOptions';

/**
 * One uPlot canvas. It draws when a result arrives, when its box is resized and when a curve is
 * hidden or shown, never during schematic edits, so the plots do not cost frames while dragging.
 * uPlot loads on first use, in its own chunk, so the editor starts without it.
 */
export function Plot({ result, group, hidden, label }: { result: SimulationResult; group: PlotGroup; hidden: ReadonlySet<string>; label: string }) {
  const box = useRef<HTMLDivElement>(null);
  const plot = useRef<uPlot | undefined>(undefined);
  const hiddenNow = useRef(hidden);

  useEffect(() => {
    const element = box.current;
    if (!element) {
      return;
    }

    let disposed = false;
    const size = () => ({ width: Math.max(element.clientWidth, 1), height: Math.max(element.clientHeight, 1) });
    const observer = new ResizeObserver(() => plot.current?.setSize(size()));
    void import('uplot').then(({ default: UPlot }) => {
      if (disposed) {
        return;
      }

      plot.current = new UPlot(plotOptions(group, size()), plotData(result, group), element);
      showSeries(plot.current, group, hiddenNow.current);
      observer.observe(element);
    });

    return () => {
      disposed = true;
      observer.disconnect();
      plot.current?.destroy();
      plot.current = undefined;
    };
  }, [result, group]);

  // A plot still loading picks the hidden curves up from the ref when it is created.
  useEffect(() => {
    hiddenNow.current = hidden;
    if (plot.current) {
      showSeries(plot.current, group, hidden);
    }
  }, [group, hidden]);

  return <div ref={box} className="plot" role="img" aria-label={label} />;
}

function showSeries(plot: uPlot, group: PlotGroup, hidden: ReadonlySet<string>): void {
  plot.batch(() => {
    group.series.forEach((series, index) => {
      const show = !hidden.has(series.id);
      if (plot.series[index + 1]?.show !== show) {
        plot.setSeries(index + 1, { show });
      }
    });
  });
}
