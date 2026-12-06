// Inline stroke icons at 1.5 px, drawn like the symbols (docs/design/README.md). No text inside.

/** The dot-matrix LABZ wordmark from the top bar mockup. */
export function Wordmark({ label }: { label: string }) {
  const dots: [number, number][] = [
    [2, 2], [2, 5], [2, 8], [2, 11], [2, 14], [5, 14], [8, 14],
    [17, 2], [14, 5], [20, 5], [14, 8], [17, 8], [20, 8], [14, 11], [20, 11], [14, 14], [20, 14],
    [28, 2], [31, 2], [28, 5], [34, 5], [28, 8], [31, 8], [28, 11], [34, 11], [28, 14], [31, 14],
    [42, 2], [45, 2], [48, 2], [48, 5], [45, 8], [42, 11], [42, 14], [45, 14], [48, 14],
  ];
  return (
    <svg className="wordmark" width="58" height="16" viewBox="0 0 58 16" role="img" aria-label={label}>
      <g>
        {dots.map(([x, y]) => (
          <circle key={`${x}-${y}`} cx={x} cy={y} r="1.3" />
        ))}
      </g>
      <circle className="wordmark-dot" cx="55" cy="14" r="1.6" />
    </svg>
  );
}

export function UndoIcon() {
  return (
    <svg width="16" height="16" viewBox="0 0 16 16" aria-hidden="true">
      <path className="icon" d="M5 4L2 7l3 3M2.5 7H10a3.5 3.5 0 010 7H8" />
    </svg>
  );
}

export function RedoIcon() {
  return (
    <svg width="16" height="16" viewBox="0 0 16 16" aria-hidden="true">
      <path className="icon" d="M11 4l3 3-3 3M13.5 7H6a3.5 3.5 0 000 7h2" />
    </svg>
  );
}

export function CheckIcon({ size = 10 }: { size?: number }) {
  return (
    <svg width={size} height={size} viewBox="0 0 10 10" aria-hidden="true">
      <path className="icon" d="M2 5.2l2 2 4-4.4" />
    </svg>
  );
}

export function ChevronIcon() {
  return (
    <svg width="10" height="10" viewBox="0 0 10 10" aria-hidden="true">
      <path className="icon" d="M2 3.5l3 3 3-3" />
    </svg>
  );
}

export function WarningIcon({ size = 12 }: { size?: number }) {
  return (
    <svg width={size} height={size} viewBox="0 0 11 11" aria-hidden="true">
      <path className="icon-danger" d="M3.5 1h4L10 3.5v4L7.5 10h-4L1 7.5v-4Z" />
      <path className="icon-danger" d="M5.5 3.2v2.8M5.5 7.6v.1" />
    </svg>
  );
}

export function SearchIcon() {
  return (
    <svg width="14" height="14" viewBox="0 0 14 14" aria-hidden="true">
      <circle className="icon-muted" cx="6" cy="6" r="4.2" />
      <path className="icon-muted" d="M9.2 9.2L12.5 12.5" />
    </svg>
  );
}

export function WireArt() {
  return (
    <svg viewBox="-4 -14 88 28" aria-hidden="true">
      <path className="wire-art" d="M4 8H40V-8H76" />
      <circle className="wire-art-end" cx="4" cy="8" r="3" />
      <circle className="wire-art-end" cx="76" cy="-8" r="3" />
    </svg>
  );
}
