import { describe, expect, it } from 'vitest';
import { resistor } from '../test/fixtures';
import { drawingViewport, fitOptions, paneResized } from './fit';
import { flowProps } from './Schematic';
import { reconcileNodes, type NodeContext, type SymbolNode } from './nodes';

const context: NodeContext = { selectedId: undefined, badges: new Map(), ledsOff: new Set(), drag: undefined };

/** Where a node's box lands on screen for a viewport. */
function onScreen(node: SymbolNode, viewport: { x: number; y: number; zoom: number }) {
  return {
    left: node.position.x * viewport.zoom + viewport.x,
    top: node.position.y * viewport.zoom + viewport.y,
    right: (node.position.x + node.width!) * viewport.zoom + viewport.x,
    bottom: (node.position.y + node.height!) * viewport.zoom + viewport.y,
  };
}

// PR15-P3-3: the first fit on REF-1 cut the last row.
describe('fitting the drawing', () => {
  // Three rows of ten, like REF-1's LED strings; nothing has been drawn or measured by React Flow yet.
  const rows = [0, 1, 2].flatMap((row) => Array.from({ length: 10 }, (_, column) => resistor(`R${row * 10 + column}`, 100 + column * 200, 100 + row * 300)));
  const nodes = reconcileNodes([], rows, context);

  it('keeps every node, the last row included, inside a short pane', () => {
    // The Resultados dock took the lower half of the window, so the pane is wide and short.
    const pane = { width: 900, height: 260 };
    const viewport = drawingViewport(nodes, pane, flowProps.minZoom)!;

    for (const node of nodes) {
      const box = onScreen(node, viewport);
      expect(box.left, node.id).toBeGreaterThanOrEqual(0);
      expect(box.top, node.id).toBeGreaterThanOrEqual(0);
      expect(box.right, node.id).toBeLessThanOrEqual(pane.width);
      expect(box.bottom, node.id).toBeLessThanOrEqual(pane.height);
    }
  });

  it('never zooms a small drawing in past the fit limit', () => {
    const viewport = drawingViewport(nodes.slice(0, 1), { width: 1600, height: 900 }, flowProps.minZoom)!;

    expect(viewport.zoom).toBe(fitOptions.maxZoom);
  });

  it('waits for nodes and a pane with a size', () => {
    expect(drawingViewport([], { width: 900, height: 600 }, flowProps.minZoom)).toBeUndefined();
    expect(drawingViewport(nodes, { width: 0, height: 0 }, flowProps.minZoom)).toBeUndefined();
    expect(drawingViewport(nodes, { width: 900, height: 0 }, flowProps.minZoom)).toBeUndefined();
  });

  it('refits only when the pane really changed size', () => {
    expect(paneResized({ width: 900, height: 600 }, { width: 900, height: 260 })).toBe(true);
    expect(paneResized({ width: 900, height: 600 }, { width: 700, height: 600 })).toBe(true);
    expect(paneResized({ width: 900, height: 600 }, { width: 900, height: 600 })).toBe(false);
    expect(paneResized({ width: 900, height: 600 }, { width: 0, height: 0 })).toBe(false);
  });
});
