/* generated, do not edit */

/**
 * LABZ editor bridge envelope v1. C# is the source of truth. The web only renders events and sends commands.
 */
export type BridgeMessage =
  | AddComponent
  | MoveComponent
  | DeleteComponent
  | ConnectPins
  | DeleteWire
  | RequestSolve
  | StateChanged
  | StatePatch
  | SolveResult
  | Error;
export type MessageId = string;
export type ComponentType =
  | "resistor"
  | "capacitor"
  | "inductor"
  | "diode"
  | "led"
  | "dc_voltage_source"
  | "solar_panel"
  | "battery"
  | "switch"
  | "ground";
export type Coordinate = number;

export interface AddComponent {
  v: 1;
  type: "addComponent";
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    componentType: ComponentType;
    x: Coordinate;
    y: Coordinate;
  };
}
export interface MoveComponent {
  v: 1;
  type: "moveComponent";
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    componentId: string;
    x: Coordinate;
    y: Coordinate;
  };
}
export interface DeleteComponent {
  v: 1;
  type: "deleteComponent";
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    componentId: string;
  };
}
export interface ConnectPins {
  v: 1;
  type: "connectPins";
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    from: PinRef;
    to: PinRef;
  };
}
export interface PinRef {
  componentId: string;
  pin: string;
}
export interface DeleteWire {
  v: 1;
  type: "deleteWire";
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    wireId: string;
  };
}
export interface RequestSolve {
  v: 1;
  type: "requestSolve";
  id: MessageId;
  replyTo?: MessageId;
  payload: {};
}
export interface StateChanged {
  v: 1;
  type: "stateChanged";
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    components: ComponentView[];
    wires: WireView[];
    nets: NetView[];
    problems: ProblemView[];
  };
}
export interface ComponentView {
  id: string;
  type: ComponentType;
  x: number;
  y: number;
  rotation: 0 | 90 | 180 | 270;
  label: string;
  params: ParamView[];
  pins: PinView[];
}
export interface ParamView {
  name: string;
  display: string;
}
export interface PinView {
  name: string;
  x: number;
  y: number;
}
export interface WireView {
  id: string;
  netId: string;
  endpoints: PinRef[];
  /**
   * @minItems 2
   */
  points: [Point, Point, ...Point[]];
}
export interface Point {
  x: Coordinate;
  y: Coordinate;
}
export interface NetView {
  id: string;
  connections: PinRef[];
}
export interface ProblemView {
  message: string;
  componentIds: string[];
}
export interface StatePatch {
  v: 1;
  type: "statePatch";
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    components?: ComponentView[];
    removedComponentIds?: string[];
    wires?: WireView[];
    removedWireIds?: string[];
    nets?: NetView[];
    removedNetIds?: string[];
    problems?: ProblemView[];
  };
}
export interface SolveResult {
  v: 1;
  type: "solveResult";
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    nodes: QuantityView[];
    components: QuantityView[];
  };
}
export interface QuantityView {
  id: string;
  value: number;
  unit: string;
  resultId: string;
  display: string;
}
export interface Error {
  v: 1;
  type: "error";
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    message: string;
    code: "malformed_json" | "unknown_type" | "wrong_version" | "schema_invalid" | "invalid_action";
  };
}
