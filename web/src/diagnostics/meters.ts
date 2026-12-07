import type { XY } from '../canvas/geometry';

/** The contract caps samplesMs at 2000 items. */
export const maxSamples = 2000;

/** How long a wheel turn counts as interaction, for zoom. */
const wheelWindowMs = 300;

/**
 * Collects frame times while the person interacts with the schematic (pointer down for a drag or
 * pan, or a recent wheel turn for zoom), so idle frames do not hide slow ones (PRF-2). It keeps
 * only raw times; the core computes and formats the summary (G1).
 */
export class FrameRecorder {
  private samples: number[] = [];
  private last: number | undefined;
  private pointerDown = false;
  private wheelUntil = -Infinity;
  private changed = false;

  /** Called on every animation frame with its timestamp. */
  frame(now: number): void {
    if (this.last !== undefined && this.interacting(now)) {
      this.samples.push(now - this.last);
      if (this.samples.length > maxSamples) {
        this.samples.splice(0, this.samples.length - maxSamples);
      }
      this.changed = true;
    }

    this.last = now;
  }

  pointer(down: boolean): void {
    this.pointerDown = down;
  }

  wheel(now: number): void {
    this.wheelUntil = now + wheelWindowMs;
  }

  /** The samples to summarize, or undefined when nothing new arrived since the last call. */
  takeIfChanged(): number[] | undefined {
    if (!this.changed) {
      return undefined;
    }

    this.changed = false;
    return [...this.samples];
  }

  reset(): void {
    this.samples = [];
    this.last = undefined;
    this.changed = false;
  }

  private interacting(now: number): boolean {
    return this.pointerDown || now <= this.wheelUntil;
  }
}

/**
 * PRF-1: round trips of `count` moves of one component, alternating one grid step right and
 * back, so it ends where it started. Each move waits for the core's reply before the next. The
 * last move ends the drag, so the run is one undo step. Returns the raw times in milliseconds.
 */
export async function measureLatency(
  move: (at: XY, dragging: boolean) => Promise<boolean>,
  start: XY,
  count = 100,
  now: () => number = () => performance.now(),
): Promise<number[]> {
  const samples: number[] = [];
  for (let index = 0; index < count; index++) {
    const last = index === count - 1;
    const at = index % 2 === 0 && !last ? { x: start.x + 20, y: start.y } : start;
    const began = now();
    const ok = await move(at, !last);
    if (ok) {
      samples.push(now() - began);
    }
  }

  return samples;
}
