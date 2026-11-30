export interface FrameSummary {
  avg: number;
  p5: number;
  atLeast30: number;
  worstMs: number;
}

export interface LatencySummary {
  avg: number;
  p50: number;
  p95: number;
  max: number;
}

export function mean(samples: number[]): number {
  if (samples.length === 0) {
    return 0;
  }

  return samples.reduce((sum, value) => sum + value, 0) / samples.length;
}

export function summarizeFrames(frameMs: number[], elapsedMs: number): FrameSummary {
  const elapsedSeconds = elapsedMs / 1000;
  const rates = frameMs.filter((ms) => ms > 0).map((ms) => 1000 / ms);
  const atLeast30 = rates.length === 0 ? 0 : (100 * rates.filter((fps) => fps >= 30).length) / rates.length;
  return {
    avg: elapsedSeconds > 0 ? frameMs.length / elapsedSeconds : 0,
    p5: percentile(rates, 5),
    atLeast30,
    worstMs: frameMs.length === 0 ? 0 : Math.max(...frameMs),
  };
}

export function summarizeLatency(samples: number[]): LatencySummary {
  return {
    avg: mean(samples),
    p50: percentile(samples, 50),
    p95: percentile(samples, 95),
    max: samples.length === 0 ? 0 : Math.max(...samples),
  };
}

export function percentile(samples: number[], percent: number): number {
  if (samples.length === 0) {
    return 0;
  }

  const sorted = [...samples].sort((left, right) => left - right);
  const rank = Math.ceil((percent / 100) * sorted.length);
  const index = Math.min(sorted.length - 1, Math.max(0, rank - 1));
  return sorted[index];
}

export function formatTemplate(template: string, ...values: Array<string | number>): string {
  return template.replace(/\{(\d+)\}/g, (_, index: string) => String(values[Number(index)] ?? ''));
}
