import limits from '../../../schemas/bridge.limits.json';
import { ptBR } from '../i18n/pt-BR';

/** Largest message, in UTF-8 bytes, either side of the bridge accepts (schemas/bridge.limits.json). */
export const maxMessageBytes: number = limits.maxMessageBytes;

const encoder = new TextEncoder();

/** The size of a message as the core measures it: UTF-8 bytes, not UTF-16 code units. */
export function utf8Length(text: string): number {
  return encoder.encode(text).length;
}

/**
 * Returns the pt-BR refusal when a message is over the cap, or undefined when it fits.
 * `direction` says whether the web was about to send it or received it from the core.
 */
export function checkMessageSize(text: string, direction: 'outbound' | 'inbound'): string | undefined {
  // A UTF-16 string never has more UTF-8 bytes than three times its length, so short text skips encoding.
  if (text.length * 3 <= maxMessageBytes || utf8Length(text) <= maxMessageBytes) {
    return undefined;
  }

  return direction === 'outbound' ? ptBR.messageTooLargeOutbound : ptBR.messageTooLargeInbound;
}
