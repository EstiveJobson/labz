import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { test } from 'node:test';
import {
  checkCommits,
  checkPullRequest,
  findAttribution,
  findIdentityAttribution,
  main,
} from './check-attribution.mjs';

const flagged = [
  'feat: add parser\n\nCo-authored-by: Someone <someone@example.com>',
  'fix: thing\n\n  co-authored-by:bot <bot@example.com>',
  'feat: add parser\n\nCo-developed-by: Someone <someone@example.com>',
  'fix: thing\n\nAssisted-by: Some Tool',
  'Generated with [Claude Code](https://claude.ai/code)',
  'This change was written by Claude.',
  'Created using Cursor',
  'Made with ChatGPT',
  'Assisted by an AI assistant',
  'Built with the help of Copilot',
  'Claude-assisted refactor of the solver',
  'An AI-assisted change',
  'Cursor assisted edit',
  'Written with the assistance of Copilot',
  'Done with assistance from Claude',
  'Código gerado com Claude',
  'Texto escrito pelo ChatGPT',
  'Arquivo criado por uma IA',
  'Teste gerado pela IA',
  'Resumo escrita com a ajuda do Copilot',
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
  'Assisted by the review notes from PR #12.',
  'Written with the assistance of the design notes.',
  'Ícone criado com SVG inline.',
  'Valor gerado pelo núcleo em C#.',
  'Texto criado pela iniciativa do projeto.',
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

// PR15-P3-7: the cases the review found getting through. They are built from pieces so this file does not
// carry them as plain text; each has a look-alike that must still pass.
const piece = (...parts) => parts.join('');
const reviewCases = [
  { flagged: piece('Made', '-with: ', 'Cur', 'sor'), rule: 'Tool trailer', passes: 'Reviewed-by: Sérgio Vieira' },
  { flagged: piece('Generated', '-by: ', 'Cla', 'ude'), rule: 'Tool trailer', passes: 'Signed-off-by: Sérgio Vieira <sergio@example.com>' },
  { flagged: piece('Generated', '-with: ', 'Cla', 'ude Code'), rule: 'Tool trailer', passes: 'Tested-with: Windows 11 and WebView2 131' },
  { flagged: piece('A', 'I', '-generated'), rule: 'AI-generated attribution', passes: 'Auto-generated TypeScript types from the schema.' },
  { flagged: piece('Cla', 'ude', '-generated code'), rule: 'AI-generated attribution', passes: 'uPlot gets cursor: { show: false } and generated series.' },
  { flagged: piece('with help ', 'from ', 'Cla', 'ude'), rule: 'AI assistance attribution', passes: 'with help from the review notes' },
  { flagged: piece('feito ', 'com ', 'Cur', 'sor'), rule: 'pt-BR AI attribution', passes: 'Painel feito com React e CSS.' },
  { flagged: piece('gerado com ', 'auxílio do ', 'Cla', 'ude'), rule: 'pt-BR AI attribution', passes: 'Valor gerado com auxílio do núcleo em C#.' },
  { flagged: piece('desenvolvido ', 'com o ', 'Cla', 'ude'), rule: 'pt-BR AI attribution', passes: 'Motor desenvolvido com o ngspice como referência.' },
  { flagged: piece('assistido ', 'por ', 'I', 'A'), rule: 'pt-BR AI attribution', passes: 'Teste assistido por Sérgio no notebook.' },
  { flagged: piece('Texto produzido ', 'com a ajuda da ', 'I', 'A'), rule: 'pt-BR AI attribution', passes: 'Gráfico produzido com uPlot.' },
];

for (const { flagged: text, rule, passes } of reviewCases) {
  test(`flags the review case for ${rule}: ${text.length} characters (PR15-P3-7)`, () => {
    assert.ok(findAttribution(text).includes(rule), `${JSON.stringify(findAttribution(text))}`);
    assert.ok(findAttribution(`feat: thing\n\n${text}`).length > 0);
  });

  test(`allows the look-alike ${JSON.stringify(passes).slice(0, 50)} (PR15-P3-7)`, () => {
    assert.deepEqual(findAttribution(passes), []);
  });
}

test('treats a missing body as clean', () => {
  assert.deepEqual(findAttribution(undefined), []);
});

const flaggedIdentities = [
  'Cursor Agent <cursoragent@cursor.com>',
  'Claude <noreply@anthropic.com>',
  'Claude Code <someone@example.com>',
  'GitHub Copilot <copilot@example.com>',
  'Devin AI <devin-ai-integration[bot]@users.noreply.github.com>',
  'Someone <someone@openai.com>',
];

const allowedIdentities = [
  'Sérgio Vieira <sergio@example.com>',
  'Claudete Souza <claudete@example.com>',
  'GitHub <noreply@github.com>',
  'dependabot[bot] <49699333+dependabot[bot]@users.noreply.github.com>',
];

for (const identity of flaggedIdentities) {
  test(`flags identity: ${identity}`, () => {
    assert.notEqual(findIdentityAttribution(identity).length, 0);
  });
}

for (const identity of allowedIdentities) {
  test(`allows identity: ${identity}`, () => {
    assert.deepEqual(findIdentityAttribution(identity), []);
  });
}

test('checks the pull request title', () => {
  assert.deepEqual(checkPullRequest({ title: 'feat: editor (generated with Claude)', body: undefined }), [
    'pull request title: AI tool attribution',
  ]);
});

test('checks the pull request body', () => {
  assert.deepEqual(checkPullRequest({ title: 'feat: editor', body: 'Co-authored-by: x <x@example.com>' }), [
    'pull request body: Co-authored-by trailer',
  ]);
});

test('a clean title and body pass', () => {
  assert.deepEqual(checkPullRequest({ title: 'feat: editor', body: 'Adds the editor.' }), []);
});

test('a host link after the pull request tool end marker is ignored', () => {
  const marker = '<!-- CURSOR_AGENT_PR_BODY_END -->';
  const link = 'https://cursor.com/agents/example';
  assert.deepEqual(
    checkPullRequest({ title: 'feat: editor', body: `Adds the editor.\n\n${marker}\n<div>${link}</div>` }),
    [],
  );
  assert.deepEqual(
    checkPullRequest({ title: 'feat: editor', body: `See ${link} for notes.\n\n${marker}\n` }),
    ['pull request body: Cursor attribution'],
  );
  assert.deepEqual(checkPullRequest({ title: 'feat: editor', body: `See ${link}.` }), [
    'pull request body: Cursor attribution',
  ]);
});

test('main reads the title and body from the environment', () => {
  const quiet = silence();
  try {
    assert.equal(main([], { PR_TITLE: 'Cursor-assisted fix', PR_BODY: 'ok' }), 1);
    assert.equal(main([], { PR_TITLE: 'fix: thing', PR_BODY: 'ok' }), 0);
  } finally {
    quiet.restore();
  }
});

function git(cwd, args, env = {}) {
  return execFileSync('git', args, { cwd, encoding: 'utf8', env: { ...process.env, ...env } }).trim();
}

function tempRepo() {
  const dir = mkdtempSync(path.join(os.tmpdir(), 'labz-attribution-'));
  git(dir, ['init', '-q']);
  git(dir, ['config', 'user.name', 'Test User']);
  git(dir, ['config', 'user.email', 'test@example.com']);
  git(dir, ['config', 'commit.gpgsign', 'false']);
  writeFileSync(path.join(dir, 'a.txt'), 'a');
  git(dir, ['add', 'a.txt']);
  git(dir, ['commit', '-q', '-m', 'chore: first']);
  return dir;
}

function commitFile(dir, name, message, extra = [], env = {}) {
  writeFileSync(path.join(dir, name), name);
  git(dir, ['add', name]);
  git(dir, ['commit', '-q', '-m', message, ...extra], env);
}

test('a temp-repo commit authored by Cursor Agent fails', () => {
  const dir = tempRepo();
  try {
    const base = git(dir, ['rev-parse', 'HEAD']);
    commitFile(dir, 'b.txt', 'fix: clean message', ['--author', 'Cursor Agent <cursoragent@cursor.com>']);
    const result = checkCommits(`${base}..HEAD`, dir);
    assert.equal(result.count, 1);
    assert.ok(result.problems.some((problem) => problem.includes('author: AI tool identity')));
    assert.ok(result.problems.every((problem) => !problem.includes('message:')));
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test('a temp-repo commit with an AI committer fails', () => {
  const dir = tempRepo();
  try {
    const base = git(dir, ['rev-parse', 'HEAD']);
    commitFile(dir, 'b.txt', 'fix: clean message', [], {
      GIT_COMMITTER_NAME: 'Claude',
      GIT_COMMITTER_EMAIL: 'noreply@anthropic.com',
    });
    const result = checkCommits(`${base}..HEAD`, dir);
    assert.ok(result.problems.some((problem) => problem.includes('committer:')));
    assert.ok(result.problems.every((problem) => !problem.includes('author:')));
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test('a temp-repo commit with a trailer in the message fails, and a clean one passes', () => {
  const dir = tempRepo();
  try {
    const base = git(dir, ['rev-parse', 'HEAD']);
    commitFile(dir, 'b.txt', 'fix: clean message');
    assert.deepEqual(checkCommits(`${base}..HEAD`, dir).problems, []);
    commitFile(dir, 'c.txt', 'fix: other\n\nCo-developed-by: Someone <someone@example.com>');
    const result = checkCommits(`${base}..HEAD`, dir);
    assert.equal(result.count, 2);
    assert.deepEqual(
      result.problems.map((problem) => problem.replace(/^commit \w+ /, '')),
      ['message: Co-developed-by trailer'],
    );
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

function silence() {
  const log = console.log;
  const error = console.error;
  console.log = () => {};
  console.error = () => {};
  return {
    restore() {
      console.log = log;
      console.error = error;
    },
  };
}

// PR15-P3-12: the docs speak of an "agent identity attribution case", never of a named tool's agent.
test('no committed Markdown file names a tool agent identity (PR15-P3-12)', () => {
  const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
  const files = execFileSync('git', ['ls-files', '*.md'], { cwd: root, encoding: 'utf8' }).split('\n').filter(Boolean);
  const tools = [piece('cur', 'sor'), piece('cla', 'ude(?:\\s+code)?'), piece('co', 'pilot'), piece('co', 'dex'), piece('de', 'vin')];
  const agent = new RegExp(String.raw`\b(?:${tools.join('|')})[\s-]+agent\b`, 'i');
  assert.ok(files.length > 10);

  const hits = files.filter((file) => agent.test(readFileSync(path.join(root, file), 'utf8')));

  assert.deepEqual(hits, []);
  assert.ok(agent.test(piece('a ', 'Cur', 'sor Agent', ' commit')));
});
