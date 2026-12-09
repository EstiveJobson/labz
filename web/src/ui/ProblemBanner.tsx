import type { ProblemView as Problem } from '../../../schemas/generated/bridge.v1';
import { ptBR } from '../i18n/pt-BR';
import { WarningIcon } from './icons';

/**
 * The problem shown across the top of the schematic: one that names no component, or the missing
 * ground. The core lists every component on a missing ground (they all lack it), but it is a problem
 * of the whole circuit, so it also gets the banner (PR15-P2-1).
 */
export function circuitWideProblem(problems: readonly Problem[]): Problem | undefined {
  return problems.find((problem) => problem.code === 'missing_ground') ?? problems.find((problem) => problem.componentIds.length === 0);
}

export function ProblemBanner({ problems }: { problems: readonly Problem[] }) {
  const problem = circuitWideProblem(problems);
  if (!problem) {
    return null;
  }

  return (
    <div className="banner" role="status">
      <span className="mono banner-number">{problem.number}</span>
      {problem.message}
    </div>
  );
}

/** "Cálculo suspenso" over the schematic while a blocking problem stops the engine. */
export function SuspendedChip() {
  return (
    <div className="suspended" role="status">
      <WarningIcon />
      {ptBR.suspended}
    </div>
  );
}
