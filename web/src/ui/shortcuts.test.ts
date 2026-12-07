import { describe, expect, it } from 'vitest';
import { shortcutFor, type KeyPress } from './shortcuts';

const press = (key: string, extra: Partial<KeyPress> = {}): KeyPress => ({
  key,
  ctrlKey: false,
  metaKey: false,
  shiftKey: false,
  altKey: false,
  ...extra,
});

describe('shortcutFor', () => {
  it('maps Ctrl+S, Ctrl+Z and Ctrl+Y on the schematic', () => {
    expect(shortcutFor(press('s', { ctrlKey: true }), false)).toBe('save');
    expect(shortcutFor(press('z', { ctrlKey: true }), false)).toBe('undo');
    expect(shortcutFor(press('y', { ctrlKey: true }), false)).toBe('redo');
    expect(shortcutFor(press('Z', { ctrlKey: true, shiftKey: true }), false)).toBe('redo');
    expect(shortcutFor(press('S', { ctrlKey: true }), false)).toBe('save');
  });

  it('saves from a text field but leaves undo and redo to the field', () => {
    expect(shortcutFor(press('s', { ctrlKey: true }), true)).toBe('save');
    expect(shortcutFor(press('z', { ctrlKey: true }), true)).toBeUndefined();
    expect(shortcutFor(press('y', { ctrlKey: true }), true)).toBeUndefined();
  });

  it('keeps Delete, Backspace, R and Esc for the schematic only', () => {
    expect(shortcutFor(press('Delete'), false)).toBe('delete');
    expect(shortcutFor(press('Backspace'), false)).toBe('delete');
    expect(shortcutFor(press('r'), false)).toBe('rotate');
    expect(shortcutFor(press('R'), false)).toBe('rotate');
    expect(shortcutFor(press('Escape'), false)).toBe('clearSelection');
    expect(shortcutFor(press('Delete'), true)).toBeUndefined();
    expect(shortcutFor(press('r'), true)).toBeUndefined();
  });

  it('ignores other combinations', () => {
    expect(shortcutFor(press('s', { ctrlKey: true, shiftKey: true }), false)).toBeUndefined();
    expect(shortcutFor(press('z', { ctrlKey: true, altKey: true }), false)).toBeUndefined();
    expect(shortcutFor(press('r', { ctrlKey: true }), false)).toBeUndefined();
    expect(shortcutFor(press('r', { altKey: true }), false)).toBeUndefined();
    expect(shortcutFor(press('a'), false)).toBeUndefined();
  });
});
