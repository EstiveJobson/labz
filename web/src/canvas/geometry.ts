import type { ComponentType, ComponentView, Rotation } from '../../../schemas/generated/bridge.v1';

/**
 * View geometry of the schematic. The core owns where pins are (it sends their absolute
 * positions and snaps every move to the 20 px grid); the web only needs the drawing box around
 * pin 1 so a node can be placed and dragged. Box corners are multiples of the grid, so snapping
 * the node snaps pin 1.
 */
export const gridSize = 20;

export interface Box {
  x: number;
  y: number;
  width: number;
  height: number;
}

export interface XY {
  x: number;
  y: number;
}

/** The box at rotation 0, relative to pin 1: two-pin bodies run 80 px along +x; ground hangs below its pin. */
function baseBox(type: ComponentType): Box {
  return type === 'ground' ? { x: -20, y: -20, width: 40, height: 60 } : { x: -20, y: -40, width: 120, height: 80 };
}

/** Rotates a point clockwise about pin 1, as the core does: 90° maps (x, y) to (-y, x). */
export function rotate(point: XY, rotation: Rotation): XY {
  switch (rotation) {
    case 90:
      return { x: -point.y, y: point.x };
    case 180:
      return { x: -point.x, y: -point.y };
    case 270:
      return { x: point.y, y: -point.x };
    default:
      return point;
  }
}

/** The drawing box relative to pin 1 for a type and rotation. */
export function localBox(type: ComponentType, rotation: Rotation): Box {
  const box = baseBox(type);
  const a = rotate({ x: box.x, y: box.y }, rotation);
  const b = rotate({ x: box.x + box.width, y: box.y + box.height }, rotation);
  const x = Math.min(a.x, b.x);
  const y = Math.min(a.y, b.y);
  return { x, y, width: Math.abs(a.x - b.x), height: Math.abs(a.y - b.y) };
}

/** Where the node sits (its top-left corner) for a component whose pin 1 is at (x, y). */
export function nodePosition(component: Pick<ComponentView, 'type' | 'rotation' | 'x' | 'y'>): XY {
  const box = localBox(component.type, component.rotation);
  return { x: component.x + box.x, y: component.y + box.y };
}

/** Pin 1 for a node placed at `position`: the inverse of nodePosition. */
export function pinOneAt(component: Pick<ComponentView, 'type' | 'rotation'>, position: XY): XY {
  const box = localBox(component.type, component.rotation);
  return { x: position.x - box.x, y: position.y - box.y };
}

/** Where the id and value labels go, relative to pin 1; labels never rotate with the symbol. */
export function labelAnchor(type: ComponentType, rotation: Rotation): { x: number; y: number; vertical: boolean } {
  if (type === 'ground') {
    const tip = rotate({ x: 0, y: 12 }, rotation);
    return { x: tip.x + 18, y: tip.y, vertical: true };
  }

  const middle = rotate({ x: 40, y: 0 }, rotation);
  return { ...middle, vertical: rotation === 90 || rotation === 270 };
}

/** The selection outline around the body, relative to pin 1: 13 px across and 6 px past each end. */
export function outlineBox(type: ComponentType, rotation: Rotation): Box {
  const base: Box = type === 'ground' ? { x: -18, y: -6, width: 36, height: 36 } : { x: -6, y: -13, width: 92, height: 26 };
  const a = rotate({ x: base.x, y: base.y }, rotation);
  const b = rotate({ x: base.x + base.width, y: base.y + base.height }, rotation);
  return { x: Math.min(a.x, b.x), y: Math.min(a.y, b.y), width: Math.abs(a.x - b.x), height: Math.abs(a.y - b.y) };
}

/** Zoom bands for the level of detail, switched only when a threshold is crossed (tokens: 0.75 and 1.5). */
export type Detail = 'far' | 'normal' | 'near';

export function detailFor(zoom: number): Detail {
  if (zoom < 0.75) {
    return 'far';
  }

  return zoom >= 1.5 ? 'near' : 'normal';
}
