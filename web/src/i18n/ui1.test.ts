import { readFileSync, readdirSync, statSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import ts from 'typescript';
import { describe, expect, it } from 'vitest';
import { ptBR } from './pt-BR';

/**
 * UI-1: no user-visible text outside the pt-BR catalog. The scan parses every UI module with the
 * TypeScript compiler and flags JSX text, user-facing attributes and toasts written as literals
 * with letters in them. Text from the catalog or from the core arrives through expressions.
 */
const srcDir = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const visibleAttributes = new Set(['aria-label', 'title', 'placeholder', 'alt', 'label', 'aria-description', 'aria-roledescription']);
const hasLetter = /\p{L}/u;

export function findLiteralText(fileName: string, source: string): string[] {
  const file = ts.createSourceFile(fileName, source, ts.ScriptTarget.Latest, true, fileName.endsWith('x') ? ts.ScriptKind.TSX : ts.ScriptKind.TS);
  const found: string[] = [];
  const report = (node: ts.Node, text: string) => {
    const { line } = file.getLineAndCharacterOfPosition(node.getStart(file));
    found.push(`${path.basename(fileName)}:${line + 1}: ${text.trim()}`);
  };
  const literal = (node: ts.Node | undefined): string | undefined =>
    node && (ts.isStringLiteral(node) || ts.isNoSubstitutionTemplateLiteral(node)) ? node.text : undefined;

  const visit = (node: ts.Node) => {
    if (ts.isJsxText(node) && hasLetter.test(node.text)) {
      report(node, node.text);
    } else if (ts.isJsxAttribute(node) && visibleAttributes.has(node.name.getText(file))) {
      const initializer = node.initializer;
      const text = literal(initializer) ?? (initializer && ts.isJsxExpression(initializer) ? literal(initializer.expression) : undefined);
      if (text !== undefined && hasLetter.test(text)) {
        report(node, text);
      }
    } else if (ts.isJsxExpression(node) && (ts.isJsxElement(node.parent) || ts.isJsxFragment(node.parent))) {
      const text = literal(node.expression);
      if (text !== undefined && hasLetter.test(text)) {
        report(node, text);
      }
    } else if (ts.isCallExpression(node) && /showToast$/.test(node.expression.getText(file))) {
      const text = literal(node.arguments[0]);
      if (text !== undefined && hasLetter.test(text)) {
        report(node, text);
      }
    }

    ts.forEachChild(node, visit);
  };

  visit(file);
  return found;
}

function uiModules(dir: string): string[] {
  return readdirSync(dir).flatMap((entry) => {
    const full = path.join(dir, entry);
    if (statSync(full).isDirectory()) {
      return entry === 'test' ? [] : uiModules(full);
    }

    return /\.(ts|tsx)$/.test(entry) && !/\.test\.tsx?$/.test(entry) && entry !== 'pt-BR.ts' ? [full] : [];
  });
}

describe('UI-1: user-visible text comes from the pt-BR catalog', () => {
  it('finds no literal UI text in any module', () => {
    const modules = uiModules(srcDir);
    expect(modules.length).toBeGreaterThan(10);

    const found = modules.flatMap((file) => findLiteralText(file, readFileSync(file, 'utf8')));

    expect(found).toEqual([]);
  });

  it('catches English text, attributes and toasts written in place', () => {
    const source = `
      export const A = () => <p title="Close">Hello {'world'}</p>;
      export const B = () => <input placeholder={'Search'} aria-label="Zoom in" />;
      store.showToast('Saved');
      export const C = () => <p className="row">{ptBR.save} · − {value}</p>;
    `;

    expect(findLiteralText('sample.tsx', source).map((line) => line.split(': ')[1])).toEqual(['Close', 'Hello', 'world', 'Search', 'Zoom in', 'Saved']);
  });

  it('keeps the catalog in pt-BR: no common English UI words', () => {
    const offenders = Object.entries(ptBR).filter(([, text]) => english.test(text));

    expect(offenders).toEqual([]);
  });

  // PR15-P3-9: the core and the host write most of the text people read, so their catalogs are checked too.
  it('keeps the core and host .resx catalogs in pt-BR', () => {
    const files = resxFiles();
    expect(files.map((file) => path.relative(repoDir, file).replaceAll('\\', '/'))).toEqual([
      'core/Labz.Bridge/Strings.resx',
      'core/Labz.Core/Strings.resx',
      'core/Labz.Modules.Circuits/Strings.resx',
      'host/Labz.Host/Strings.resx',
    ]);

    const offenders = files.flatMap((file) =>
      resxValues(readFileSync(file, 'utf8'))
        .filter(([, text]) => english.test(text))
        .map(([name, text]) => `${path.basename(path.dirname(file))}/${name}: ${text}`),
    );

    expect(offenders).toEqual([]);
  });

  // PR17-P3-7: the stored xAI key has one name everywhere, "chave gravada", in Settings and in assistant messages.
  it('names the stored key "chave gravada" in the core, host and web catalogs', () => {
    const texts = [
      ...Object.values(ptBR),
      ...resxFiles().flatMap((file) => resxValues(readFileSync(file, 'utf8')).map(([, text]) => text)),
    ];

    expect(texts.filter((text) => /chave\s+(salva|guardada|armazenada)/i.test(text))).toEqual([]);
    expect(texts.filter((text) => /chave\s+gravada/i.test(text)).length).toBeGreaterThanOrEqual(3);
  });

  it('reads every value of a .resx file and catches English in it', () => {
    const sample = `<root>
      <data name="Saved" xml:space="preserve"><value>Projeto salvo.</value></data>
      <data name="Crash" xml:space="preserve">
        <value>Uma cópia foi guardada no histórico de autosave.</value>
      </data>
    </root>`;

    const values = resxValues(sample);
    expect(values).toEqual([
      ['Saved', 'Projeto salvo.'],
      ['Crash', 'Uma cópia foi guardada no histórico de autosave.'],
    ]);
    expect(values.filter(([, text]) => english.test(text)).map(([name]) => name)).toEqual(['Crash']);
  });
});

const english = /\b(the|and|open|save|close|delete|undo|redo|loading|error|search|settings|results|problems|notes|autosave)\b/i;
const repoDir = path.resolve(srcDir, '..', '..');

function resxFiles(): string[] {
  return ['core', 'host'].flatMap((top) => findResx(path.join(repoDir, top))).sort();
}

function findResx(dir: string): string[] {
  return readdirSync(dir).flatMap((entry) => {
    const full = path.join(dir, entry);
    if (statSync(full).isDirectory()) {
      return entry === 'bin' || entry === 'obj' ? [] : findResx(full);
    }

    return entry.endsWith('.resx') ? [full] : [];
  });
}

/** The name and text of every string in a .resx file. */
export function resxValues(xml: string): [string, string][] {
  return [...xml.matchAll(/<data name="([^"]+)"[^>]*>\s*<value>([\s\S]*?)<\/value>/g)].map((match) => [match[1]!, decodeXml(match[2]!)]);
}

function decodeXml(text: string): string {
  return text.replace(/&lt;/g, '<').replace(/&gt;/g, '>').replace(/&quot;/g, '"').replace(/&apos;/g, "'").replace(/&amp;/g, '&');
}
