import type { ComponentType } from '../bridge/generated/bridge';

export function SymbolShape({ type }: { type: ComponentType }) {
  switch (type) {
    case 'resistor':
      return <polyline points="-40,0 -24,0 -16,12 -8,-12 0,12 8,-12 16,12 24,0 40,0" />;
    case 'capacitor':
      return (
        <>
          <polyline points="-40,0 -8,0" />
          <polyline points="-8,-16 -8,16" />
          <polyline points="8,-16 8,16" />
          <polyline points="8,0 40,0" />
        </>
      );
    case 'inductor':
      return (
        <polyline points="-40,0 -24,0 -21,-10 -15,-10 -12,0 -9,-10 -3,-10 0,0 3,-10 9,-10 12,0 15,-10 21,-10 24,0 40,0" />
      );
    case 'diode':
      return <Diode arrows={false} />;
    case 'led':
      return <Diode arrows />;
    case 'dc_voltage_source':
      return <Source rays={false} />;
    case 'solar_panel':
      return <Source rays />;
    case 'battery':
      return (
        <>
          <polyline points="-40,0 -10,0" />
          <polyline points="-10,-8 -10,8" />
          <polyline points="8,-18 8,18" />
          <polyline points="8,0 40,0" />
        </>
      );
    case 'switch':
      return (
        <>
          <polyline points="-40,0 -14,0" />
          <polyline points="-14,0 18,-16" />
          <polyline points="22,-3 22,3" />
          <polyline points="22,0 40,0" />
        </>
      );
    case 'ground':
      return (
        <>
          <polyline points="0,-36 0,-8" />
          <polyline points="-18,-8 18,-8" />
          <polyline points="-12,0 12,0" />
          <polyline points="-6,8 6,8" />
        </>
      );
    default: {
      const unexpected: never = type;
      throw new Error(`Unknown symbol ${String(unexpected)}`);
    }
  }
}

function Diode({ arrows }: { arrows: boolean }) {
  return (
    <>
      <polyline points="-40,0 -12,0" />
      <polygon points="-12,-14 14,0 -12,14" />
      <polyline points="14,-16 14,16" />
      <polyline points="14,0 40,0" />
      {arrows ? (
        <>
          <polyline points="6,-18 18,-28" />
          <polyline points="14,-28 18,-28 18,-24" />
          <polyline points="14,-14 26,-24" />
          <polyline points="22,-24 26,-24 26,-20" />
        </>
      ) : null}
    </>
  );
}

function Source({ rays }: { rays: boolean }) {
  return (
    <>
      <polyline points="-40,0 -18,0" />
      <circle cx="0" cy="0" r="18" />
      <polyline points="18,0 40,0" />
      <polyline points="-12,-4 -4,-4" />
      <polyline points="4,-6 12,-6" />
      <polyline points="8,-10 8,-2" />
      {rays ? (
        <>
          <polyline points="0,-28 0,-22" />
          <polyline points="0,22 0,28" />
          <polyline points="-28,0 -22,0" />
          <polyline points="22,0 28,0" />
        </>
      ) : null}
    </>
  );
}
