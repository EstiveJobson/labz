import assert from 'node:assert/strict';
import { execFileSync, spawnSync } from 'node:child_process';
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { main, npmExecutable, npmNeedsShell, repoRoot } from './check.mjs';
import { decide, isGitCommit } from './hook.mjs';
import { forbiddenFileReason, listChangedFiles, scanFile, scanText, shouldSkipPath } from './secrets.mjs';

const hookScript = fileURLToPath(new URL('./hook.mjs', import.meta.url));
const quiet = { log() {}, error() {} };

function key(prefix, length) {
  return prefix + 'a'.repeat(length);
}

function tempDir() {
  return mkdtempSync(path.join(os.tmpdir(), 'labz-pre-pr-'));
}

test('flags long tokens and ignores the short fixtures this repo already commits', () => {
  const samples = [
    key('xai-', 20),
    key('sk-', 20),
    key('ghp_', 20),
    `github_pat_${'a'.repeat(22)}`,
    `AKIA${'A'.repeat(16)}`,
    `xoxb-${'a'.repeat(10)}`,
    `Bearer ${'a'.repeat(24)}`,
    `-----BEGIN ${'PRIVATE KEY-----'}`,
    `-----BEGIN ${'OPENSSH PRIVATE KEY-----'}`,
  ];
  for (const sample of samples) {
    assert.equal(scanText(sample).length, 1, sample.slice(0, 12));
  }

  for (const line of [
    'key xai-abc123',
    'token sk-live123',
    'sk-segredo123 password',
    'Authorization: Bearer abc.def',
    'PASSWORD=hunter2',
    'api_key=1',
    'type="password"',
    'See .env.example',
    'git commit-tree HEAD',
  ]) {
    assert.deepEqual(scanText(line), [], line);
  }
});

test('dotenv names are forbidden and .env.example is not', () => {
  assert.equal(forbiddenFileReason('.env.example'), null);
  assert.equal(forbiddenFileReason('docs/.env.example'), null);
  assert.equal(forbiddenFileReason('web/.env')?.name, 'dotenv file');
  assert.equal(forbiddenFileReason('WEB\\.ENV')?.name, 'dotenv file');
  assert.equal(forbiddenFileReason('web\\.env.local')?.name, 'dotenv file');
  assert.equal(forbiddenFileReason('assistant.credential')?.name, 'assistant credential');
  assert.equal(forbiddenFileReason('id_ed25519')?.name, 'private key file');
  assert.equal(forbiddenFileReason('certs/lab.pem')?.name, 'certificate or key file');
  assert.equal(forbiddenFileReason('web/src/i18n/pt-BR.ts'), null);
});

test('a secret file fails before lint and the output omits the token', (t) => {
  const dir = tempDir();
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  const token = key('xai-', 20);
  writeFileSync(path.join(dir, 'leak.txt'), `token=${token}\n`);
  const errors = [];
  let ran = false;
  const code = main(['leak.txt'], {
    root: dir,
    ...quiet,
    error: (line) => errors.push(String(line)),
    exec() {
      ran = true;
    },
  });
  assert.equal(code, 1);
  assert.equal(ran, false);
  const text = errors.join('\n');
  assert.match(text, /leak\.txt:1: xAI key/);
  assert.equal(text.includes(token), false);
});

test('--secrets-only does not run npm, and a clean file does', (t) => {
  const dir = tempDir();
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  writeFileSync(path.join(dir, 'ok.txt'), 'hello\n');
  let ran = false;
  assert.equal(main(['--secrets-only', 'ok.txt'], { root: dir, ...quiet, exec() { ran = true; } }), 0);
  assert.equal(ran, false);

  const calls = [];
  assert.equal(main(['ok.txt'], {
    root: dir,
    platform: 'linux',
    ...quiet,
    exec(cmd, args, options) {
      calls.push({ cmd, args, shell: options.shell, cwd: options.cwd });
    },
  }), 0);
  assert.deepEqual(calls.map((call) => call.cmd), ['npm', 'npm']);
  assert.deepEqual(calls.map((call) => call.args), [['run', 'lint'], ['run', 'typecheck']]);
  assert.equal(calls[0].shell, false);
  assert.equal(calls[0].cwd, path.join(dir, 'web'));
});

test('windows launches npm.cmd through a shell', (t) => {
  const dir = tempDir();
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  writeFileSync(path.join(dir, 'ok.txt'), 'hello\n');
  const calls = [];
  assert.equal(main(['ok.txt'], {
    root: dir,
    platform: 'win32',
    ...quiet,
    exec(cmd, args, options) {
      calls.push({ cmd, shell: options.shell, args });
    },
  }), 0);
  assert.equal(calls[0].cmd, 'npm.cmd');
  assert.equal(calls[0].shell, true);
  assert.equal(npmExecutable('win32'), 'npm.cmd');
  assert.equal(npmNeedsShell('linux'), false);
});

test('a failed lint stops the check', (t) => {
  const dir = tempDir();
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  writeFileSync(path.join(dir, 'ok.txt'), 'hello\n');
  const scripts = [];
  const code = main(['ok.txt'], {
    root: dir,
    ...quiet,
    exec(_cmd, args) {
      scripts.push(args[1]);
      throw new Error('lint failed');
    },
  });
  assert.equal(code, 1);
  assert.deepEqual(scripts, ['lint']);
});

test('changed files include an untracked file, and a missing git repo is an error', (t) => {
  const dir = tempDir();
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  execFileSync('git', ['init', '-b', 'main'], { cwd: dir, stdio: 'ignore' });
  writeFileSync(path.join(dir, 'note.txt'), 'hi\n');
  assert.deepEqual(listChangedFiles(dir), ['note.txt']);
  assert.equal(main(['--secrets-only'], { root: dir, ...quiet }), 0);

  writeFileSync(path.join(dir, 'leak.txt'), `${key('sk-', 20)}\n`);
  const errors = [];
  assert.equal(main(['--secrets-only'], {
    root: dir,
    log() {},
    error: (line) => errors.push(String(line)),
  }), 1);
  assert.equal(errors.join('\n').includes(key('sk-', 20)), false);

  const notRepo = tempDir();
  t.after(() => rmSync(notRepo, { recursive: true, force: true }));
  assert.equal(listChangedFiles(notRepo), null);
  assert.equal(main(['--secrets-only'], { root: notRepo, ...quiet }), 2);
  assert.equal(main(['missing.txt'], { root: dir, ...quiet }), 2);
  assert.equal(shouldSkipPath('web/node_modules/left-pad/index.js'), true);
});

test('cursor allows a normal command and denies a dotenv add or a long token', () => {
  assert.deepEqual(
    decide({ hook_event_name: 'beforeShellExecution', command: 'npm test' }),
    { permission: 'allow' },
  );
  assert.deepEqual(
    decide({ hook_event_name: 'beforeShellExecution', command: 'git add .env.example' }),
    { permission: 'allow' },
  );

  const denied = decide({ hook_event_name: 'beforeShellExecution', command: 'git add .env .env.example' });
  assert.equal(denied.permission, 'deny');
  assert.match(denied.agent_message, /dotenv file/);
  assert.equal(denied.agent_message.includes('.env.example'), false);

  const token = key('ghp_', 20);
  const leaked = decide({ hook_event_name: 'beforeShellExecution', command: `echo ${token}` });
  assert.equal(leaked.permission, 'deny');
  assert.equal(JSON.stringify(leaked).includes(token), false);
});

test('git commit scans staged files and commit-tree does not', () => {
  assert.equal(isGitCommit('git commit -m "save"'), true);
  assert.equal(isGitCommit('npm test && git commit -m "save"'), true);
  assert.equal(isGitCommit('git commit-tree HEAD'), false);
  assert.equal(isGitCommit('git status'), false);

  let scanned = 0;
  const clean = decide(
    { hook_event_name: 'beforeShellExecution', command: 'git commit -m "save"', cwd: 'D:\\labz' },
    { scanStaged: () => { scanned += 1; return []; } },
  );
  assert.equal(scanned, 1);
  assert.deepEqual(clean, { permission: 'allow' });

  const dirty = decide(
    { hook_event_name: 'preToolUse', command: 'git commit -m "save"' },
    { scanStaged: () => [{ name: 'xAI key', line: 4, file: 'notes.txt' }] },
  );
  assert.equal(dirty.permission, 'deny');
  assert.match(dirty.agent_message, /notes\.txt:4: xAI key/);
  assert.equal(JSON.stringify(dirty).includes(key('xai-', 20)), false);

  scanned = 0;
  decide(
    { hook_event_name: 'beforeShellExecution', command: 'git commit-tree HEAD' },
    { scanStaged: () => { scanned += 1; return []; } },
  );
  assert.equal(scanned, 0);
});

test('claude blocks a write that contains a secret and stays silent when it does not', () => {
  const token = key('xai-', 20);
  const denied = decide({
    hook_event_name: 'PreToolUse',
    tool_name: 'Write',
    tool_input: { file_path: 'web/src/secret.ts', content: `export const key = "${token}";\n` },
  });
  assert.equal(denied.hookSpecificOutput.permissionDecision, 'deny');
  assert.equal(denied.hookSpecificOutput.hookEventName, 'PreToolUse');
  assert.equal(JSON.stringify(denied).includes(token), false);

  assert.equal(decide({
    hook_event_name: 'PreToolUse',
    tool_name: 'Write',
    tool_input: { file_path: 'web/src/ok.ts', content: 'export const label = "ok";\n' },
  }), null);

  const edited = decide({
    hook_event_name: 'afterFileEdit',
    file_path: 'web/src/ok.ts',
    edits: [{ old_string: 'a', new_string: `Bearer ${'b'.repeat(24)}` }],
  });
  assert.match(edited.additional_context, /bearer token/);
  assert.equal(edited.additional_context.includes('b'.repeat(24)), false);
});

test('the hook command speaks each host dialect and omits the token', () => {
  const allow = spawnSync(process.execPath, [hookScript], {
    input: JSON.stringify({ hook_event_name: 'beforeShellExecution', command: 'npm run lint' }),
    encoding: 'utf8',
  });
  assert.equal(allow.status, 0);
  assert.deepEqual(JSON.parse(allow.stdout), { permission: 'allow' });

  const token = key('sk-', 24);
  const deny = spawnSync(process.execPath, [hookScript], {
    input: JSON.stringify({
      hook_event_name: 'PreToolUse',
      tool_name: 'Bash',
      tool_input: { command: `echo ${token}` },
    }),
    encoding: 'utf8',
  });
  assert.equal(deny.status, 0);
  assert.equal(JSON.parse(deny.stdout).hookSpecificOutput.permissionDecision, 'deny');
  assert.equal(deny.stdout.includes(token), false);
  assert.equal(deny.stderr.includes(token), false);

  const cleanWrite = spawnSync(process.execPath, [hookScript], {
    input: JSON.stringify({
      hook_event_name: 'PreToolUse',
      tool_name: 'Edit',
      tool_input: { file_path: 'web/src/a.ts', new_string: 'const n = 1;\n' },
    }),
    encoding: 'utf8',
  });
  assert.equal(cleanWrite.status, 0);
  assert.equal(cleanWrite.stdout, '');
});

test('tracked and changed files in this repository have no high-confidence secret', () => {
  const tracked = execFileSync('git', ['ls-files', '-z'], { cwd: repoRoot, encoding: 'utf8' })
    .split('\0')
    .filter(Boolean);
  const changed = listChangedFiles(repoRoot) ?? [];
  const findings = [];
  for (const file of new Set([...tracked, ...changed])) {
    if (shouldSkipPath(file)) continue;
    findings.push(...scanFile(path.join(repoRoot, file)));
  }
  assert.deepEqual(findings.map((finding) => `${finding.file}:${finding.line}:${finding.name}`), []);
});
