import { readFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { renderToStaticMarkup } from 'react-dom/server';
import { describe, expect, it } from 'vitest';
import { resolveLayout } from './layout';
import { Splitter } from './Splitter';

const viewport = { width: 1600, height: 900 };
const noop = () => undefined;

function attributes(markup: string): Record<string, string> {
  return Object.fromEntries([...markup.matchAll(/([\w-]+)="([^"]*)"/g)].map((match) => [match[1], match[2]]));
}

describe('Splitter (UX-RESIZE)', () => {
  it('is a focusable separator with pt-BR label and its range', () => {
    const layout = resolveLayout({ left: 300 }, viewport);
    const left = attributes(
      renderToStaticMarkup(<Splitter panel="left" side="before" layout={layout} viewport={viewport} onPreview={noop} onCommit={noop} onReset={noop} />),
    );

    expect(left).toMatchObject({
      role: 'separator',
      tabindex: '0',
      'aria-orientation': 'vertical',
      'aria-label': 'Redimensionar o painel de componentes',
      'aria-valuemin': '180',
      'aria-valuemax': '420',
      'aria-valuenow': '300',
      class: 'splitter splitter-col',
    });
  });

  it('a dock border is horizontal and its maximum leaves the schematic room', () => {
    const layout = resolveLayout({ simulation: 400 }, viewport);
    const dock = attributes(
      renderToStaticMarkup(<Splitter panel="simulation" side="after" layout={layout} viewport={viewport} onPreview={noop} onCommit={noop} onReset={noop} />),
    );

    expect(dock).toMatchObject({
      'aria-orientation': 'horizontal',
      'aria-label': 'Redimensionar o painel de simulação',
      'aria-valuemin': '120',
      'aria-valuemax': String(Math.min(Math.round(900 * 0.7), 900 - 56 - 200)),
      'aria-valuenow': '400',
      class: 'splitter splitter-row',
    });
  });

  // CLAUDE.md: every panel uses the shared splitter, and its size comes from the layout variables.
  it('every resizable panel is sized from a layout variable', () => {
    const css = readFileSync(path.join(path.dirname(fileURLToPath(import.meta.url)), '..', 'app.css'), 'utf8');
    const panels: [string, string][] = [
      ['.palette', '--panel-left'],
      ['.properties', '--panel-right'],
      ['.results', '--panel-results'],
      ['.simulation', '--panel-simulation'],
    ];
    for (const [selector, variable] of panels) {
      const rule = new RegExp(`\\n${selector.replace('.', '\\.')} \\{[^}]*var\\(${variable}`).exec(css);
      expect(rule, `${selector} uses ${variable}`).not.toBeNull();
    }

    const editor = readFileSync(path.join(path.dirname(fileURLToPath(import.meta.url)), 'Editor.tsx'), 'utf8');
    for (const panel of ['"left"', '"right"', "'simulation'", "'results'"]) {
      expect(editor).toContain(panel);
    }
    expect(editor.match(/<Splitter /g)?.length).toBe(3);
  });
});
