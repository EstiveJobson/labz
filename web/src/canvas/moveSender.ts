import type { XY } from './geometry';

/** Sends one move to the core and resolves true when the core accepted it. */
export type SendMove = (at: XY, dragging: boolean) => Promise<boolean>;

/**
 * Streams a drag to the core with at most one move in flight (a spike lesson: a queue of stale
 * moves makes the canvas lag). While a move is in flight only the newest position is kept; when
 * it returns, that position goes next. The final move (dragging false) waits for the move in
 * flight, because the host may hand messages to the core on different threads.
 */
export class MoveSender {
  private inFlight: Promise<boolean> | undefined;
  private waiting: XY | undefined;
  private lastSent: XY | undefined;
  private failed = false;

  constructor(private readonly sendMove: SendMove) {}

  /** The pointer moved to a new pin 1 position. */
  update(at: XY): void {
    if (this.lastSent && this.lastSent.x === at.x && this.lastSent.y === at.y && !this.inFlight) {
      return;
    }

    if (this.inFlight) {
      this.waiting = at;
      return;
    }

    this.dispatch(at);
  }

  /** The drag ended at `at`. Resolves false if the core refused any move of this drag. */
  async finish(at: XY): Promise<boolean> {
    this.waiting = undefined;
    while (this.inFlight) {
      await this.inFlight;
    }

    const ok = await this.sendMove(at, false);
    return ok && !this.failed;
  }

  private dispatch(at: XY): void {
    this.lastSent = at;
    const flight = this.sendMove(at, true).then((ok) => {
      if (!ok) {
        this.failed = true;
      }
      this.inFlight = undefined;
      const next = this.waiting;
      this.waiting = undefined;
      if (next && (next.x !== at.x || next.y !== at.y)) {
        this.dispatch(next);
      }
      return ok;
    });
    this.inFlight = flight;
  }
}
