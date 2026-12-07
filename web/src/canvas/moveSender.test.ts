import { describe, expect, it } from 'vitest';
import { MoveSender } from './moveSender';

function deferredCore() {
  const calls: { at: { x: number; y: number }; dragging: boolean; settle: (ok: boolean) => void }[] = [];
  const send = (at: { x: number; y: number }, dragging: boolean) =>
    new Promise<boolean>((resolve) => {
      calls.push({ at, dragging, settle: resolve });
    });
  return { calls, send };
}

const tick = () => new Promise((resolve) => setTimeout(resolve, 0));

describe('MoveSender', () => {
  it('keeps one move in flight and sends only the newest position next', async () => {
    const core = deferredCore();
    const sender = new MoveSender(core.send);

    sender.update({ x: 20, y: 0 });
    sender.update({ x: 40, y: 0 });
    sender.update({ x: 60, y: 0 });
    expect(core.calls).toHaveLength(1);

    core.calls[0]!.settle(true);
    await tick();

    expect(core.calls.map((call) => call.at.x)).toEqual([20, 60]);
    expect(core.calls.every((call) => call.dragging)).toBe(true);
  });

  it('sends the final move only after the one in flight returns', async () => {
    const core = deferredCore();
    const sender = new MoveSender(core.send);
    sender.update({ x: 20, y: 0 });

    const done = sender.finish({ x: 80, y: 0 });
    await tick();
    expect(core.calls).toHaveLength(1);

    core.calls[0]!.settle(true);
    await tick();
    expect(core.calls[1]).toMatchObject({ at: { x: 80, y: 0 }, dragging: false });
    core.calls[1]!.settle(true);

    await expect(done).resolves.toBe(true);
  });

  it('reports a drag the core refused, so the canvas goes back to the core state', async () => {
    const core = deferredCore();
    const sender = new MoveSender(core.send);
    sender.update({ x: 20, y: 0 });
    core.calls[0]!.settle(false);
    await tick();

    const done = sender.finish({ x: 20, y: 0 });
    await tick();
    core.calls[1]!.settle(true);

    await expect(done).resolves.toBe(false);
  });
});
