/** What a key press asks the editor to do. */
export type Shortcut = 'save' | 'undo' | 'redo' | 'delete' | 'rotate' | 'clearSelection';

export interface KeyPress {
  key: string;
  ctrlKey: boolean;
  metaKey: boolean;
  shiftKey: boolean;
  altKey: boolean;
}

/**
 * The editor's keyboard shortcuts. Ctrl+S saves anywhere, so the browser never offers to save the
 * page. In a text field every other key stays the field's own: Ctrl+Z and Ctrl+Y undo typing there,
 * and Delete and Backspace erase characters.
 */
export function shortcutFor(press: KeyPress, inTextField: boolean): Shortcut | undefined {
  const key = press.key.toLowerCase();
  const command = press.ctrlKey || press.metaKey;
  if (command && !press.altKey) {
    if (key === 's' && !press.shiftKey) {
      return 'save';
    }

    if (inTextField) {
      return undefined;
    }

    if (key === 'z') {
      return press.shiftKey ? 'redo' : 'undo';
    }

    if (key === 'y' && !press.shiftKey) {
      return 'redo';
    }

    return undefined;
  }

  if (inTextField || command || press.altKey) {
    return undefined;
  }

  switch (key) {
    case 'delete':
    case 'backspace':
      return 'delete';
    case 'r':
      return 'rotate';
    case 'escape':
      return 'clearSelection';
    default:
      return undefined;
  }
}
