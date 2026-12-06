import { useState } from 'react';
import type { CoreEvent } from '../bridge/client';

/**
 * A text field for a value the core parses. It shows the core's display string; Enter sends what
 * was typed, Esc (or leaving the field) puts the core's value back. The parent keys the field on
 * the display string, so a new value from the core resets the draft.
 */
export function Field({
  label,
  value,
  onCommit,
  mono = true,
}: {
  label: string;
  value: string;
  onCommit: (text: string) => Promise<CoreEvent | undefined>;
  mono?: boolean;
}) {
  const [draft, setDraft] = useState(value);
  const [refused, setRefused] = useState(false);

  return (
    <label className="field">
      {label}
      <input
        className={mono ? 'mono' : undefined}
        value={draft}
        aria-invalid={refused}
        spellCheck={false}
        onChange={(event) => {
          setDraft(event.target.value);
          setRefused(false);
        }}
        onKeyDown={(event) => {
          if (event.key === 'Enter') {
            event.preventDefault();
            if (draft === value) {
              return;
            }
            void onCommit(draft).then((reply) => setRefused(reply === undefined));
          } else if (event.key === 'Escape') {
            event.preventDefault();
            setDraft(value);
            setRefused(false);
          }
        }}
        onBlur={() => {
          if (!refused) {
            setDraft(value);
          }
        }}
      />
    </label>
  );
}
