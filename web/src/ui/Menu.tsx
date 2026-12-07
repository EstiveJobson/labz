import { useEffect, useId, useRef, useState, type ReactNode } from 'react';
import { ChevronIcon } from './icons';

export interface MenuItem {
  label: string;
  onSelect: () => void;
  checked?: boolean;
  disabled?: boolean;
}

/** A button that opens a small menu. Escape or a click outside closes it. */
export function Menu({ label, items, footer }: { label: string; items: MenuItem[]; footer?: ReactNode }) {
  const [open, setOpen] = useState(false);
  const root = useRef<HTMLDivElement>(null);
  const id = useId();

  useEffect(() => {
    if (!open) {
      return;
    }

    const onPointer = (event: PointerEvent) => {
      if (!root.current?.contains(event.target as globalThis.Node)) {
        setOpen(false);
      }
    };
    const onKey = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        setOpen(false);
      }
    };
    window.addEventListener('pointerdown', onPointer);
    window.addEventListener('keydown', onKey);
    return () => {
      window.removeEventListener('pointerdown', onPointer);
      window.removeEventListener('keydown', onKey);
    };
  }, [open]);

  return (
    <div className="menu-root" ref={root}>
      <button
        type="button"
        className={open ? 'menu-trigger menu-trigger-open' : 'menu-trigger'}
        aria-haspopup="menu"
        aria-expanded={open}
        aria-controls={id}
        onClick={() => setOpen((value) => !value)}
      >
        {label}
        <ChevronIcon />
      </button>
      {open && (
        <div className="menu" role="menu" id={id}>
          {items.map((item) => (
            <button
              key={item.label}
              type="button"
              role={item.checked === undefined ? 'menuitem' : 'menuitemcheckbox'}
              aria-checked={item.checked}
              disabled={item.disabled}
              className="menu-item"
              onClick={() => {
                setOpen(false);
                item.onSelect();
              }}
            >
              {item.label}
              {item.checked && <span className="menu-check" aria-hidden="true" />}
            </button>
          ))}
          {footer && <div className="menu-footer">{footer}</div>}
        </div>
      )}
    </div>
  );
}
