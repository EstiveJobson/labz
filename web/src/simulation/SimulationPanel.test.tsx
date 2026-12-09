import { renderToStaticMarkup } from 'react-dom/server';
import { describe, expect, it } from 'vitest';
import type { SimulationResultEvent } from '../../../schemas/generated/bridge.v1';
import { EditorStore } from '../editor/store';
import { ptBR } from '../i18n/pt-BR';
import { simulationDcResult, simulationProgress, simulationResult, stringsOf } from '../test/fixtures';
import { initialForm, settingsFor, SimulationView, sourcesOf, type SimulationData, type SimulationForm } from './SimulationPanel';

const noop = () => undefined;

function textNodes(markup: string): string[] {
  return [...markup.matchAll(/>([^<]+)</g)].map((match) => decode(match[1]!).trim()).filter((text) => text !== '');
}

function decode(text: string): string {
  return text.replace(/&amp;/g, '&').replace(/&lt;/g, '<').replace(/&gt;/g, '>').replace(/&quot;/g, '"').replace(/&#x27;/g, "'");
}

function render(state: SimulationData, form: SimulationForm = initialForm, showLog = false): string {
  return renderToStaticMarkup(
    <SimulationView
      state={state}
      form={form}
      sources={['BAT1', 'PV1']}
      nets={['0', 'IN', 'OUT']}
      showLog={showLog}
      onForm={noop}
      onSimulate={noop}
      onCancel={noop}
      onToggleLog={noop}
    />,
  );
}

function stateWith(result: SimulationResultEvent): SimulationData {
  const store = new EditorStore();
  store.apply(result);
  store.apply(simulationProgress());
  return { ...store.getState(), revision: result.payload.revision };
}

describe('Simulação screen', () => {
  const core = stringsOf([simulationResult(), simulationProgress()]);
  const catalog = new Set<string>(Object.values(ptBR));
  // Typed setting texts are the person's own words, not numbers the web made.
  const typed = new Set<string>(stringsOf(initialForm));
  const allowed = (text: string) => core.has(text) || catalog.has(text) || typed.has(text) || /^\.(op|dc|ac|tran)$/.test(text);

  // BRG-2: every number on the screen is a display string from the core.
  it('shows the core values with their source and no number of its own', () => {
    const markup = render(stateWith(simulationResult()));

    const numeric = textNodes(markup).filter((text) => /\d/.test(text));
    expect(numeric).toEqual(expect.arrayContaining(['1,592 kHz', '-3,01 dB', '-45°', '45 %']));
    expect(numeric.filter((text) => !allowed(text))).toEqual([]);
    expect(markup).toContain('Frequência de corte (−3 dB) de V(OUT)');
    expect(markup).toContain(`sim-source-ngspice">${ptBR.simNgspice}`);
    expect(markup).toContain('aria-label="Ganho (dB)"');
    expect(markup).toContain('aria-label="Fase (°)"');
    expect(markup).toContain('Ganho de V(OUT)');
  });

  // SIM-8 (web): a failed run shows the core's message as an alert, and the raw log on request.
  it('shows Erro na simulação and the raw log', () => {
    const failed = simulationResult();
    failed.payload = {
      ...failed.payload,
      status: 'failed',
      message: 'Erro na simulação: o ngspice não encontrou uma solução. Veja o log da simulação.',
      axes: [],
      series: [],
      rows: [],
      values: [],
      log: ['stderr Error: singular matrix'],
    };

    const markup = render(stateWith(failed), initialForm, true);

    expect(markup).toContain('role="alert"><svg');
    expect(markup).toContain('Erro na simulação: o ngspice não encontrou uma solução. Veja o log da simulação.');
    expect(markup).toContain('stderr Error: singular matrix');
    expect(markup).toContain(ptBR.simHideLog);
  });

  // UX-AC: a finished .ac with nothing to plot shows the core's explanation in place of the plot, and the log.
  it('shows the core explanation in place of an empty .ac plot', () => {
    const silent = simulationResult();
    const message = 'A fonte PV1 está desligada do circuito (por exemplo, por uma chave aberta), então nada chega à saída. Feche o caminho e simule de novo.';
    silent.payload = { ...silent.payload, status: 'done', message, axes: [], series: [], rows: [], values: [], log: ['stdout Doing analysis at TEMP = 27.000000'] };

    const markup = render(stateWith(silent), initialForm, true);

    expect(markup).toContain(`<li class="sim-note-message">${message}</li>`);
    expect(markup).not.toContain('sim-plot');
    expect(markup).not.toContain('role="alert"');
    expect(markup).toContain('sim-side sim-side-wide');
    expect(markup).toContain('stdout Doing analysis at TEMP = 27.000000');

    // A flat response keeps its plot and adds the note next to it.
    const flat = simulationResult();
    const note = 'O circuito não tem capacitor nem indutor, então a resposta é plana em todas as frequências. Adicione um C ou um L para ver uma curva.';
    flat.payload = { ...flat.payload, message: note };
    const both = render(stateWith(flat));
    expect(both).toContain('sim-plot');
    expect(both).toContain(note);
  });

  // UX-DC: the legend lists every curve, but only the core's main curves are plotted at first.
  it('lists every .dc curve and checks only the main ones at first', () => {
    const markup = render(stateWith(simulationDcResult()));

    expect(markup).toMatch(/<input type="checkbox" checked=""\/><span class="sim-swatch"[^>]*><\/span>V\(IN\)/);
    expect(markup).toMatch(/<input type="checkbox"\/><span class="sim-swatch"[^>]*><\/span>V\(MID\)/);
    expect(markup).toContain(`>${ptBR.simMainCurves}</button>`);
    expect(markup).toContain(`>${ptBR.simAllCurves}</button>`);
    expect(markup).not.toContain('sim-legend-filter');

    // With no curve marked (.ac here), every curve is plotted and there is nothing to go back to.
    const ac = render(stateWith(simulationResult()));
    expect(ac).not.toContain('<input type="checkbox"/>');
    expect(ac).not.toContain(ptBR.simMainCurves);
  });

  it('adds a filter box to a legend with more than 8 curves', () => {
    const many = simulationDcResult();
    const series = Array.from({ length: 9 }, (_, index) => ({ id: `node.N${index}.V`, resultId: `node.N${index}.V`, label: `V(N${index})`, axis: 'V', ...(index < 2 ? { default: true } : {}) }));
    many.payload = { ...many.payload, series, rows: many.payload.rows.map((row) => [row[0]!, ...series.map(() => row[1]!)]) };

    const markup = render(stateWith(many));

    expect(markup).toContain(`aria-label="${ptBR.simFilterCurves}"`);
    expect(markup).toContain(`placeholder="${ptBR.simFilterPlaceholder}"`);
    expect(markup.match(/type="checkbox"/g)).toHaveLength(9);
    expect(markup.match(/type="checkbox" checked=""/g)).toHaveLength(2);
  });

  it('marks a result from an older revision as out of date', () => {
    const state = { ...stateWith(simulationResult()), revision: 9 };

    expect(EditorStore.simulationCurrent(state)).toBe(false);
    expect(render(state)).toContain(ptBR.simStale);
    expect(render(stateWith(simulationResult()))).not.toContain(ptBR.simStale);
  });

  it('shows the progress bar with the core percentage and a cancel button while running', () => {
    const markup = render({ simulation: undefined, simulationProgress: simulationProgress().payload, revision: 4 });

    expect(markup).toContain('role="progressbar"');
    expect(markup).toContain('aria-valuetext="45 %"');
    expect(markup).toContain(`>${ptBR.cancelSimulation}<`);
    expect(markup).toContain(ptBR.simNoResult);
  });

  // PR16-P2-crash: while the previous run still finishes, the core says so in pt-BR in place of "Simulando…".
  it('shows the core waiting status while the previous simulation finishes', () => {
    const { fraction: _unused, ...running } = simulationProgress().payload;
    void _unused;
    const waiting = { ...running, state: 'running' as const, display: 'Aguardando a simulação anterior terminar…' };
    const markup = render({ simulation: undefined, simulationProgress: waiting, revision: 4 });

    expect(textNodes(markup)).toContain('Aguardando a simulação anterior terminar…');
    expect(markup).not.toContain(ptBR.simRunning);
    expect(markup).not.toContain('role="progressbar"');
    expect(markup).toContain(`>${ptBR.cancelSimulation}<`);
  });

  it('sends the typed settings of the chosen analysis, with the first source and the OUT net by default', () => {
    expect(settingsFor({ ...initialForm, analysis: 'op' }, ['BAT1'], ['OUT'])).toEqual({});
    expect(settingsFor({ ...initialForm, analysis: 'dc' }, ['BAT1', 'PV1'], [])).toEqual({ source: 'BAT1', start: '9 V', stop: '13 V', step: '10 mV' });
    expect(settingsFor({ ...initialForm, analysis: 'ac' }, ['V1'], ['0', 'IN', 'OUT'])).toEqual({
      source: 'V1',
      output: 'OUT',
      fStart: '10 Hz',
      fStop: '100 kHz',
      pointsPerDecade: '100',
    });
    expect(settingsFor({ ...initialForm, analysis: 'tran', tran: { step: '1 ms', stop: ' ' } }, [], [])).toEqual({ step: '1 ms' });
  });

  it('lists only voltage sources as sweep sources', () => {
    const components = new Map(
      (['dc_voltage_source', 'resistor', 'battery', 'solar_panel', 'led'] as const).map((type, index) => [
        `C${index}`,
        { id: `C${index}`, type, typeLabel: type, x: 0, y: 0, rotation: 0 as const, summary: '', params: [], pins: [] },
      ]),
    );

    expect(sourcesOf(components)).toEqual(['C0', 'C2', 'C3']);
  });
});
