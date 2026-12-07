import type { ComponentType } from '../../../schemas/generated/bridge.v1';

/**
 * Symbol bodies at rotation 0 with pin 1 at (0, 0) and pin 2 at (80, 0), drawn from
 * docs/design/mockups/Symbols.dc.html. Strokes come from CSS classes so the level of detail can
 * change them without re-rendering.
 */
export function SymbolBody({ type, state, ledOff }: { type: ComponentType; state?: string | undefined; ledOff?: boolean }) {
  switch (type) {
    case 'resistor':
      return (
        <>
          <path className="sym" d="M0 0H22M58 0H80" />
          <rect className="sym" x="22" y="-7" width="36" height="14" rx="1.5" />
        </>
      );
    case 'capacitor':
      return <path className="sym" d="M0 0H36M44 0H80M36-12V12M44-12V12" />;
    case 'inductor':
      return <path className="sym" d="M0 0H16a6 6 0 0112 0a6 6 0 0112 0a6 6 0 0112 0a6 6 0 0112 0H80" />;
    case 'diode':
      return <path className="sym" d="M0 0H30M50 0H80M50-10V10M30-10L50 0L30 10Z" />;
    case 'led':
      return ledOff ? (
        <>
          <path className="sym" d="M0 0H30M50 0H80M50-10V10" />
          <path className="sym-off" d="M30-10L50 0L30 10Z" />
        </>
      ) : (
        <>
          <path className="sym" d="M0 0H30M50 0H80M50-10V10M30-10L50 0L30 10Z" />
          <path className="sym" d="M38-14l6-6M44-20h-3M44-20v3M46-12l6-6M52-18h-3M52-18v3" />
        </>
      );
    case 'dc_voltage_source':
      return (
        <>
          <path className="sym" d="M0 0H22M58 0H80" />
          <circle className="sym" cx="40" cy="0" r="18" />
          <path className="sym" d="M28 0h7M31.5-3.5v7M45 0h7" />
        </>
      );
    case 'solar_panel':
      return (
        <>
          <path className="sym" d="M0 0H22M58 0H80M36-8V8" />
          <circle className="sym" cx="40" cy="0" r="18" />
          <path className="sym sym-thick" d="M44-4V4" />
          <path className="sym" d="M10-26l8 8M15-18h3v-3" />
        </>
      );
    case 'battery':
      return (
        <>
          <path className="sym" d="M0 0H32M48 0H80M32-12V12M42-12V12" />
          <path className="sym sym-thick" d="M37-6V6M47-6V6" />
          <path className="sym" d="M22-14h6M25-17v6" />
        </>
      );
    case 'switch':
      return (
        <>
          <path className="sym" d={state === 'closed' ? 'M0 0H24M56 0H80M26 0H54' : 'M0 0H24M56 0H80M26-1L54-15'} />
          <circle className="sym-contact" cx="24" cy="0" r="2.5" />
          <circle className="sym-contact" cx="56" cy="0" r="2.5" />
        </>
      );
    case 'ground':
      return <path className="sym" d="M0 0V12M-14 12H14M-9 18H9M-4 24H4" />;
  }
}

/** Palette tile art: the same symbols in a small box. */
export function TileArt({ type }: { type: ComponentType }) {
  const viewBox = type === 'ground' ? '-24 -2 48 32' : type === 'solar_panel' || type === 'dc_voltage_source' ? '-4 -28 88 48' : '-4 -20 88 34';
  return (
    <svg viewBox={viewBox} aria-hidden="true">
      <SymbolBody type={type} />
    </svg>
  );
}
