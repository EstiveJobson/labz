import { renderToStaticMarkup } from 'react-dom/server';
import { describe, expect, it } from 'vitest';
import type { ProblemView } from '../../../schemas/generated/bridge.v1';
import { ptBR } from '../i18n/pt-BR';
import { circuitWideProblem, ProblemBanner, SuspendedChip } from './ProblemBanner';

// The problems the core sends after deleting the Terra from REF-1 (PR15-P2-1): the missing ground
// names every component, and the floating parts are listed too.
const noGround: ProblemView[] = [
  { number: 1, code: 'unconnected_pin', message: 'O pino g de GND não está ligado.', componentIds: ['GND'], blocking: true },
  {
    number: 2,
    code: 'missing_ground',
    message: 'O circuito não tem terra. Ligue um componente Terra ao circuito.',
    componentIds: ['PV1', 'S1', 'BAT1', 'R1'],
    blocking: true,
  },
];

describe('the no-ground banner (PR15-P2-1)', () => {
  it('shows the missing ground across the schematic even though it names every component', () => {
    expect(circuitWideProblem(noGround)?.code).toBe('missing_ground');

    const markup = renderToStaticMarkup(<ProblemBanner problems={noGround} />);
    expect(markup).toContain('não tem terra');
    expect(markup).toContain('>2<');
  });

  it('still shows a problem that names no component, and nothing when every problem is local', () => {
    const wide: ProblemView = { number: 3, code: 'other', message: 'Problema do circuito', componentIds: [], blocking: true };
    expect(circuitWideProblem([noGround[0]!, wide])).toBe(wide);
    expect(renderToStaticMarkup(<ProblemBanner problems={[noGround[0]!]} />)).toBe('');
  });

  it('shows the suspended chip', () => {
    expect(renderToStaticMarkup(<SuspendedChip />)).toContain(ptBR.suspended);
  });
});
