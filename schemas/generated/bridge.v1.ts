/* Generated from schemas/bridge.v1.json by web/scripts/gen-types.mjs. Do not edit. */

/**
 * LABZ message contract v1 between the web UI and the C# core. Commands go from the web UI to the core; events go from the core to the web UI.
 */
export type BridgeMessage = PingCommand | PongEvent | CoreErrorEvent;
export type MessageId = string;

/**
 * Command. Health check; the core answers with pong.
 */
export interface PingCommand {
  v: 1;
  type: 'ping';
  id: MessageId;
  replyTo?: MessageId;
  payload: {};
}
/**
 * Event. Reply to ping with the core and contract versions.
 */
export interface PongEvent {
  v: 1;
  type: 'pong';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    coreVersion: string;
    contractVersion: 1;
  };
}
/**
 * Event. The core refused a message. The message text is pt-BR and ready to show.
 */
export interface CoreErrorEvent {
  v: 1;
  type: 'error';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    code: 'malformed_json' | 'unknown_type' | 'wrong_version' | 'schema_invalid' | 'invalid_action';
    message: string;
  };
}
