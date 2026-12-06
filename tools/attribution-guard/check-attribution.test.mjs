import assert from 'node:assert/strict';
import { test } from 'node:test';
import { findAttribution } from './check-attribution.mjs';

const flagged = [
  'feat: add parser\n\nCo-authored-by: Someone <someone@example.com>',
  'fix: thing\n\n  co-authored-by:bot <bot@example.com>',
  'Generated with [Claude Code](https://claude.ai/code)',
  'This change was written by Claude.',
  'Created using Cursor',
  'Made with ChatGPT',
  'Assisted by an AI assistant',
  'Built with the help of Copilot',
  'Author: x <noreply@anthropic.com>',
  'See https://claude.com/claude-code for details',
  'cursoragent@cursor.com',
  '\u{1F916} Generated',
];

const allowed = [
  'docs: update CLAUDE.md with the part-per-PR rule',
  'No Co-authored-by trailer and no AI attribution anywhere (G10).',
  'Grok only explains numbers that the engine produced.',
  'The cursor stays on the canvas while dragging.',
  'Created with React and Vite.',
  'chore: add attribution guard',
  'Mentions of Claude Code in CLAUDE.md are project notes.',
  '',
];

for (const text of flagged) {
  test(`flags: ${JSON.stringify(text).slice(0, 60)}`, () => {
    assert.notEqual(findAttribution(text).length, 0);
  });
}

for (const text of allowed) {
  test(`allows: ${JSON.stringify(text).slice(0, 60)}`, () => {
    assert.deepEqual(findAttribution(text), []);
  });
}

test('treats a missing body as clean', () => {
  assert.deepEqual(findAttribution(undefined), []);
});
