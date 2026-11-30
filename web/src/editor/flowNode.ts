import type { Node } from '@xyflow/react';
import type { ComponentNodeData } from './ComponentNode';
import { flowPosition, nodeHeight, nodeWidth, type FlowNode, type Readout } from './flowGraph';

export function toFlowNode(node: FlowNode, reading: Readout): Node<ComponentNodeData> {
  const position = flowPosition(node);
  return {
    id: node.id,
    type: 'component',
    position,
    selected: node.selected,
    width: nodeWidth,
    height: nodeHeight,
    measured: { width: nodeWidth, height: nodeHeight },
    data: {
      ...node.data,
      voltage: reading.voltage,
      current: reading.current,
    },
    style: { width: nodeWidth, height: nodeHeight },
  };
}
