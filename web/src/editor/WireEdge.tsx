import { type Edge, type EdgeProps } from '@xyflow/react';

export interface WireEdgeData extends Record<string, unknown> {
  points: { x: number; y: number }[];
}

export function WireEdge({ data }: EdgeProps<Edge<WireEdgeData>>) {
  const points = data?.points ?? [];
  if (points.length < 2) {
    return null;
  }

  const path = points.map((point, index) => `${index === 0 ? 'M' : 'L'} ${point.x} ${point.y}`).join(' ');
  return (
    <>
      <path d={path} fill="none" stroke="transparent" strokeWidth={12} />
      <path d={path} className="wire-path" fill="none" />
    </>
  );
}
