import { readFileSync, readdirSync, statSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { renderToStaticMarkup } from 'react-dom/server';
import { describe, expect, it } from 'vitest';
import { EditorStore } from '../editor/store';
import { ptBR } from '../i18n/pt-BR';
import { fixture, solveResult, stateChanged, stringsOf } from '../test/fixtures';
import { PropertiesView } from './PropertiesPanel';
import { ResultsView } from './ResultsPanel';

/**
 * BRG-2: the web shows only display strings from the core. The panels are rendered from contract
 * fixtures and every text with a digit must be a string the core sent (or catalog text, such as
 * the typing hint). A source scan forbids number formatting and parsing in the canvas and panels.
 */
const srcDir = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');

function textNodes(markup: string): string[] {
  return [...markup.matchAll(/>([^<]+)</g)].map((match) => decode(match[1]!).trim()).filter((text) => text !== '');
}

function decode(text: string): string {
  return text.replace(/&amp;/g, '&').replace(/&lt;/g, '<').replace(/&gt;/g, '>').replace(/&quot;/g, '"').replace(/&#x27;/g, "'");
}

function loadedStore(): EditorStore {
  const store = new EditorStore();
  store.apply(stateChanged());
  const result = solveResult();
  store.apply({ ...result, payload: { ...result.payload, revision: 3 } });
  return store;
}

const noop = () => Promise.resolve(undefined);
const actions = { setParam: noop, setUsage: noop, setAutosaveInterval: noop, rotate: () => undefined, remove: () => undefined, removeWire: () => undefined };

describe('BRG-2: panels show only core display strings', () => {
  const core = stringsOf([stateChanged(), solveResult(), fixture('diagnostics-summary.json')]);
  const catalog = new Set<string>(Object.values(ptBR));
  const allowed = (text: string) => core.has(text) || catalog.has(text) || /^\d+$/.test(text);

  it('the results table, energy cards and balance line', () => {
    const state = loadedStore().getState();
    const markup = renderToStaticMarkup(<ResultsView state={state} tab="results" onTab={() => undefined} onSelect={() => undefined} />);

    const numeric = textNodes(markup).filter((text) => /\d/.test(text));
    expect(numeric).toEqual(expect.arrayContaining(['2,98 V', '19,87 mA', '59,21 mW', '14,3 Wh/dia', '0 W']));
    expect(numeric.filter((text) => !allowed(text))).toEqual([]);
  });

  it('the problem list keeps the core numbering and message', () => {
    const state = loadedStore().getState();
    const markup = renderToStaticMarkup(<ResultsView state={state} tab="problems" onTab={() => undefined} onSelect={() => undefined} />);

    expect(markup).toContain('O circuito não tem terra.');
    expect(textNodes(markup).filter((text) => /\d/.test(text) && !allowed(text))).toEqual([]);
  });

  it('the properties panel of a selected component', () => {
    const state = loadedStore().getState();
    const component = state.components.get('R1');
    const row = state.solve!.components.find((item) => item.componentId === 'R1');
    const markup = renderToStaticMarkup(
      <PropertiesView actions={actions} component={component} wire={undefined} row={row} usage={state.usage} document={state.document} />,
    );

    expect(markup).toContain('value="150 Ω"');
    expect(markup).toContain('23,68 %');
    expect(textNodes(markup).filter((text) => /\d/.test(text) && !allowed(text))).toEqual([]);
  });

  it('no number formatting or parsing in the canvas and panel modules', () => {
    const forbidden = [/\.toFixed\(/, /\.toPrecision\(/, /\.toLocaleString\(/, /Intl\.NumberFormat/, /\bparseFloat\(/, /\bparseInt\(/, /\bNumber\(/];
    const files = ['canvas', 'ui', 'editor', 'diagnostics', 'simulation', 'assistant', 'settings'].flatMap((dir) => sources(path.join(srcDir, dir)));
    expect(files.length).toBeGreaterThan(10);

    const offenders = files.flatMap((file) => {
      const text = readFileSync(file, 'utf8');
      return forbidden.filter((pattern) => pattern.test(text)).map((pattern) => `${path.basename(file)}: ${pattern}`);
    });

    expect(offenders).toEqual([]);
  });
});

function sources(dir: string): string[] {
  return readdirSync(dir).flatMap((entry) => {
    const full = path.join(dir, entry);
    if (statSync(full).isDirectory()) {
      return sources(full);
    }

    return /\.tsx?$/.test(entry) && !/\.test\.tsx?$/.test(entry) ? [full] : [];
  });
}
