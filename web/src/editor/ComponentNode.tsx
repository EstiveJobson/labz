import { Handle, Position, type Node, type NodeProps } from '@xyflow/react';
import type { FlowComponentData } from './flowGraph';
import { SymbolShape } from './symbols';

export interface ComponentNodeData extends FlowComponentData, Record<string, unknown> {
  voltage?: string;
  current?: string;
}

export function ComponentCaption({
  label,
  params,
  voltage,
  current,
}: {
  label: string;
  params: string[];
  voltage?: string;
  current?: string;
}) {
  return (
    <div className="part-caption">
      <div>{label}</div>
      {params.map((text, index) => (
        <div key={`${index}:${text}`}>{text}</div>
      ))}
      {voltage ? <div>{voltage}</div> : null}
      {current ? <div>{current}</div> : null}
    </div>
  );
}

export function ComponentNode({ data }: NodeProps<Node<ComponentNodeData>>) {
  return (
    <div className="part">
      <svg className="symbol" viewBox="-80 -60 160 120" style={{ transform: `rotate(${data.rotation}deg)` }}>
        <g fill="none" stroke="currentColor" strokeWidth="2">
          <SymbolShape type={data.componentType} />
        </g>
      </svg>
      {data.pins.map((pin) => (
        <Handle
          key={pin.name}
          id={pin.name}
          type="source"
          position={Position.Left}
          style={{
            left: `calc(50% + ${pin.dx}px)`,
            top: `calc(50% + ${pin.dy}px)`,
            right: 'auto',
            bottom: 'auto',
            transform: 'translate(-50%, -50%)',
          }}
        />
      ))}
      <ComponentCaption label={data.label} params={data.params} voltage={data.voltage} current={data.current} />
    </div>
  );
}
