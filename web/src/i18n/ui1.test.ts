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
    const english = /\b(the|and|open|save|close|delete|undo|redo|loading|error|search|settings|results|problems|notes)\b/i;
    const offenders = Object.entries(ptBR).filter(([, text]) => english.test(text));

    expect(offenders).toEqual([]);
  });
});
