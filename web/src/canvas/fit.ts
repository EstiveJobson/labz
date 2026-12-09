import { getNodesBounds, getViewportForBounds, type Node, type Viewport } from '@xyflow/react';

/** How "Ajustar" frames the drawing: 15% padding, and never zoomed in past 150%. */
export const fitOptions = { padding: 0.15, maxZoom: 1.5 } as const;

export interface PaneSize {
  width: number;
  height: number;
}

/**
 * The viewport that shows every node of the drawing in a pane of this size, or undefined while
 * there is nothing to frame or the pane has no size yet (PR15-P3-3). It uses each node's own box,
 * which the core's geometry gives up front, so a node never drawn on screen still counts.
 */
export function drawingViewport(nodes: readonly Node[], pane: PaneSize, minZoom: number): Viewport | undefined {
  if (nodes.length === 0 || !(pane.width > 0) || !(pane.height > 0)) {
    return undefined;
  }

  return getViewportForBounds(getNodesBounds([...nodes]), pane.width, pane.height, minZoom, fitOptions.maxZoom, fitOptions.padding);
}

/**
 * Whether the pane changed size in a way that should refit a drawing the person has not moved:
 * the dock under the schematic grows when the first results arrive, and panels and the window resize.
 */
export function paneResized(previous: PaneSize, next: PaneSize): boolean {
  return next.width > 0 && next.height > 0 && (previous.width !== next.width || previous.height !== next.height);
}
