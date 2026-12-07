import { useState } from 'react';
import type { ComponentType } from '../../../schemas/generated/bridge.v1';
import { paletteDragType } from '../canvas/Schematic';
import { TileArt } from '../canvas/symbols';
import { useEditorContext } from '../editor/context';
import { ptBR } from '../i18n/pt-BR';
import { SearchIcon, WireArt } from './icons';

const groups: { label: string; types: { type: ComponentType; label: string }[] }[] = [
  {
    label: ptBR.groupSources,
    types: [
      { type: 'battery', label: ptBR.typeBattery },
      { type: 'solar_panel', label: ptBR.typeSolarPanel },
      { type: 'dc_voltage_source', label: ptBR.typeVoltageSource },
    ],
  },
  {
    label: ptBR.groupPassive,
    types: [
      { type: 'resistor', label: ptBR.typeResistor },
      { type: 'capacitor', label: ptBR.typeCapacitor },
      { type: 'inductor', label: ptBR.typeInductor },
    ],
  },
  {
    label: ptBR.groupSemiconductors,
    types: [
      { type: 'diode', label: ptBR.typeDiode },
      { type: 'led', label: ptBR.typeLed },
    ],
  },
  {
    label: ptBR.groupControl,
    types: [
      { type: 'switch', label: ptBR.typeSwitch },
      { type: 'ground', label: ptBR.typeGround },
    ],
  },
];

/** The 10 component types. Drag a tile to the schematic, or focus it and press Enter to place it in the middle. */
export function Palette({ center, onWireHint }: { center: () => { x: number; y: number }; onWireHint: () => void }) {
  const { actions } = useEditorContext();
  const [query, setQuery] = useState('');
  const needle = query.trim().toLocaleLowerCase('pt-BR');
  const shown = groups
    .map((group) => ({ ...group, types: group.types.filter((item) => needle === '' || item.label.toLocaleLowerCase('pt-BR').includes(needle)) }))
    .filter((group) => group.types.length > 0);

  return (
    <aside className="palette" aria-label={ptBR.paletteLabel}>
      <label className="search">
        <SearchIcon />
        <input placeholder={ptBR.search} aria-label={ptBR.search} value={query} onChange={(event) => setQuery(event.target.value)} />
      </label>
      {shown.map((group) => (
        <section key={group.label} className="palette-group">
          <p className="label">{group.label}</p>
          <div className="tiles">
            {group.types.map((item) => (
              <button
                key={item.type}
                type="button"
                className="tile"
                draggable
                onDragStart={(event) => {
                  event.dataTransfer.setData(paletteDragType, item.type);
                  event.dataTransfer.effectAllowed = 'copy';
                }}
                onClick={() => {
                  const at = center();
                  void actions.addComponent(item.type, at.x, at.y);
                }}
              >
                <TileArt type={item.type} />
                {item.label}
              </button>
            ))}
            {group.label === ptBR.groupControl && (
              <button type="button" className="tile tile-wire" onClick={onWireHint}>
                <WireArt />
                <span>
                  {ptBR.wire} <span className="mono key">{ptBR.wireKey}</span>
                </span>
              </button>
            )}
          </div>
        </section>
      ))}
      {shown.length === 0 && <p className="hint">{ptBR.noMatch}</p>}
      <p className="hint palette-hint">{ptBR.paletteHint}</p>
    </aside>
  );
}
