import { createContext, useContext, useSyncExternalStore } from 'react';
import type { EditorActions } from './actions';
import type { EditorState, EditorStore } from './store';

export interface Editor {
  store: EditorStore;
  actions: EditorActions;
}

export const EditorContext = createContext<Editor | undefined>(undefined);

export function useEditorContext(): Editor {
  const editor = useContext(EditorContext);
  if (!editor) {
    throw new Error('EditorContext is missing.');
  }

  return editor;
}

/** Reads a slice of the editor state. The selector must return stored values, not new objects. */
export function useEditor<T>(selector: (state: EditorState) => T): T {
  const { store } = useEditorContext();
  return useSyncExternalStore(store.subscribe, () => selector(store.getState()));
}
