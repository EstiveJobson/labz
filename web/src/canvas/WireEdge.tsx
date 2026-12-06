import { BaseEdge, type EdgeProps } from '@xyflow/react';
import { memo } from 'react';
import { wirePath, type WireEdge as WireEdgeType } from './nodes';

/** A wire as the core routed it, with its ends following the pins while a component is dragged. */
function WireEdgeView({ data, sourceX, sourceY, targetX, targetY, selected }: EdgeProps<WireEdgeType>) {
  if (!data) {
    return null;
  }

  const path = wirePath(data.wire.points, { x: sourceX, y: sourceY }, { x: targetX, y: targetY });
  return <BaseEdge path={path} className={selected ? 'wire wire-selected' : 'wire'} interactionWidth={12} />;
}

export const WireEdge = memo(WireEdgeView);
