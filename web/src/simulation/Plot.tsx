import { useEffect, useRef } from 'react';
import type uPlot from 'uplot';
import 'uplot/dist/uPlot.min.css';
import type { SimulationResult } from '../editor/store';
import { plotData, plotOptions, type PlotGroup } from './plotOptions';

/**
 * One uPlot canvas. It draws when a result arrives and when its box is resized, never during
 * schematic edits, so the plots do not cost frames while dragging. uPlot loads on first use, in its
 * own chunk, so the editor starts without it.
 */
export function Plot({ result, group, label }: { result: SimulationResult; group: PlotGroup; label: string }) {
  const box = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const element = box.current;
    if (!element) {
      return;
    }

    let plot: uPlot | undefined;
    let disposed = false;
    const size = () => ({ width: Math.max(element.clientWidth, 1), height: Math.max(element.clientHeight, 1) });
    const observer = new ResizeObserver(() => plot?.setSize(size()));
    void import('uplot').then(({ default: UPlot }) => {
      if (disposed) {
        return;
      }

      plot = new UPlot(plotOptions(group, size()), plotData(result, group), element);
      observer.observe(element);
    });

    return () => {
      disposed = true;
      observer.disconnect();
      plot?.destroy();
    };
  }, [result, group]);

  return <div ref={box} className="plot" role="img" aria-label={label} />;
}
