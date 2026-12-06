import { describe, expect, it } from 'vitest';
import { flowProps } from './Schematic';

describe('schematic settings carried from the spike', () => {
  it('renders only visible elements and keeps React Flow off the system color mode', () => {
    expect(flowProps.onlyRenderVisibleElements).toBe(true);
    expect(flowProps.forceColorMode).toBe('light');
    expect(flowProps.elevateNodesOnSelect).toBe(false);
  });

  it('snaps to the 20 px grid and leaves deleting to the core', () => {
    expect(flowProps.snapGrid).toEqual([20, 20]);
    expect(flowProps.snapToGrid).toBe(true);
    expect(flowProps.deleteKeyCode).toBeNull();
  });
});
