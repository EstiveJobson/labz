import { Handle, Position, type NodeProps } from '@xyflow/react';
import { memo } from 'react';
import { ptBR } from '../i18n/pt-BR';
import { labelAnchor, localBox, outlineBox } from './geometry';
import type { SymbolNode as SymbolNodeType } from './nodes';
import { SymbolBody } from './symbols';

/**
 * One component on the schematic. Everything it shows comes from the core's view: the id, the
 * value summary (already formatted) and the problem numbers. Pins are React Flow handles placed
 * at the core's pin positions, with no size, so wires end exactly on them.
 */
function SymbolNodeView({ data, selected }: NodeProps<SymbolNodeType>) {
  const component = data.component;
  const box = localBox(component.type, component.rotation);
  const outline = outlineBox(component.type, component.rotation);
  const anchor = labelAnchor(component.type, component.rotation);
  const state = component.type === 'switch' ? component.params.find((param) => param.name === 'state')?.display : undefined;

  // Labels clear the widest part of the body: LED arrows and source circles reach further out.
  const side = component.type === 'led' ? 28 : component.type === 'solar_panel' || component.type === 'dc_voltage_source' ? 26 : 16;
  const idAt = component.type === 'ground'
    ? { x: anchor.x, y: anchor.y + 4, anchor: 'start' as const }
    : anchor.vertical
      ? { x: anchor.x + side, y: anchor.y - 6, anchor: 'start' as const }
      : { x: anchor.x, y: anchor.y - 6 - side, anchor: 'middle' as const };
  const valueAt = anchor.vertical
    ? { x: anchor.x + side, y: anchor.y + 8, anchor: 'start' as const }
    : { x: anchor.x, y: anchor.y + 12 + side, anchor: 'middle' as const };

  return (
    <>
      <svg className="symbol" width={box.width} height={box.height} viewBox={`${box.x} ${box.y} ${box.width} ${box.height}`} aria-hidden="true">
        <rect
          className={selected ? 'outline outline-selected' : 'outline'}
          x={outline.x}
          y={outline.y}
          width={outline.width}
          height={outline.height}
          rx="6"
        />
        <g transform={component.rotation === 0 ? undefined : `rotate(${component.rotation})`}>
          <SymbolBody type={component.type} state={state} ledOff={data.ledOff} />
        </g>
        <text className={selected ? 'label-id label-selected' : 'label-id'} x={idAt.x} y={idAt.y} textAnchor={idAt.anchor}>
          {component.id}
        </text>
        {component.type !== 'ground' && component.summary !== '' && (
          <text className="label-value" x={valueAt.x} y={valueAt.y} textAnchor={valueAt.anchor}>
            {component.summary}
          </text>
        )}
        {data.ledOff && (
          <text className="label-value label-off" x={valueAt.x} y={valueAt.y + 14} textAnchor={valueAt.anchor}>
            {ptBR.ledOff}
          </text>
        )}
        {data.badges.map((number, index) => (
          <g key={number} className="badge" transform={`translate(${outline.x - 10 + index * 22} ${outline.y - 10})`}>
            <rect width="20" height="20" rx="5" />
            <text x="10" y="14" textAnchor="middle">
              {number}
            </text>
          </g>
        ))}
      </svg>
      {component.pins.map((pin) => (
        <Handle
          key={pin.name}
          id={pin.name}
          type="source"
          position={Position.Left}
          className="pin"
          title={pin.label}
          style={{ left: pin.x - component.x - box.x, top: pin.y - component.y - box.y }}
        />
      ))}
    </>
  );
}

export const SymbolNode = memo(SymbolNodeView);
