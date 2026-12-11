import assert from 'node:assert/strict';
import { execFileSync, spawnSync } from 'node:child_process';
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { main, repoRoot } from './check.mjs';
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
  assert.equal(forbiddenFileReason('id_rsa.pem')?.name, 'private key file');
  assert.equal(forbiddenFileReason('certs/lab.pem'), null);
  assert.equal(forbiddenFileReason('ca.pem'), null);
  assert.equal(forbiddenFileReason('store.p12')?.name, 'certificate or key file');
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

test('windows runs npm through cmd.exe without a node shell', (t) => {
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
  assert.equal(calls[0].cmd, 'cmd.exe');
  assert.deepEqual(calls[0].args, ['/d', '/s', '/c', 'npm run lint']);
  assert.equal(calls[0].shell, false);
  assert.equal(calls[1].args[3], 'npm run typecheck');
});

test('a failed lint stops the check', (t) => {
  const dir = tempDir();
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  writeFileSync(path.join(dir, 'ok.txt'), 'hello\n');
  for (const platform of ['linux', 'win32']) {
    const calls = [];
    const code = main(['ok.txt'], {
      root: dir,
      platform,
      ...quiet,
      exec(cmd, args) {
        calls.push([cmd, ...args].join(' '));
        throw new Error('lint failed');
      },
    });
    assert.equal(code, 1, platform);
    assert.equal(calls.length, 1, platform);
    assert.match(calls[0], /npm run lint/, platform);
    assert.equal(calls[0].includes('typecheck'), false, platform);
  }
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

function gitIn(cwd, args) {
  execFileSync('git', args, {
    cwd,
    stdio: 'ignore',
    env: {
      ...process.env,
      GIT_AUTHOR_NAME: 'Test User',
      GIT_AUTHOR_EMAIL: 'test@example.com',
      GIT_COMMITTER_NAME: 'Test User',
      GIT_COMMITTER_EMAIL: 'test@example.com',
    },
  });
}

test('changed files prefer origin/main and otherwise list tracked files', (t) => {
  const preferred = tempDir();
  const fallback = tempDir();
  t.after(() => {
    rmSync(preferred, { recursive: true, force: true });
    rmSync(fallback, { recursive: true, force: true });
  });

  gitIn(fallback, ['init', '-b', 'feature']);
  writeFileSync(path.join(fallback, 'tracked.txt'), 'tracked\n');
  gitIn(fallback, ['add', 'tracked.txt']);
  gitIn(fallback, ['commit', '-m', 'tracked']);
  writeFileSync(path.join(fallback, 'scratch.txt'), 'scratch\n');
  const trackedFallback = listChangedFiles(fallback);
  assert.ok(trackedFallback.includes('tracked.txt'));
  assert.ok(trackedFallback.includes('scratch.txt'));

  gitIn(preferred, ['init', '-b', 'feature']);
  writeFileSync(path.join(preferred, 'base.txt'), 'base\n');
  gitIn(preferred, ['add', 'base.txt']);
  gitIn(preferred, ['commit', '-m', 'base']);
  gitIn(preferred, ['update-ref', 'refs/remotes/origin/main', 'HEAD']);
  writeFileSync(path.join(preferred, 'feature.txt'), 'feature\n');
  gitIn(preferred, ['add', 'feature.txt']);
  gitIn(preferred, ['commit', '-m', 'feature']);
  gitIn(preferred, ['branch', '-f', 'main', 'HEAD']);
  const compared = listChangedFiles(preferred);
  assert.ok(compared.includes('feature.txt'));
  assert.equal(compared.includes('base.txt'), false);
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
  assert.equal(isGitCommit('git -C sub commit -m "save"'), true);
  assert.equal(isGitCommit('git -c user.name=Ada commit -m "save"'), true);
  assert.equal(isGitCommit('git -C sub -c user.email=ada@example.com commit'), true);
  assert.equal(isGitCommit('git commit-tree HEAD'), false);
  assert.equal(isGitCommit('git -C sub commit-tree HEAD'), false);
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

  let scannedDir = '';
  decide(
    { hook_event_name: 'beforeShellExecution', command: 'git -C sub commit -m "save"', cwd: '/work/labz' },
    { scanStaged: (dir) => { scannedDir = dir; return []; } },
  );
  assert.equal(scannedDir, path.resolve('/work/labz', 'sub'));

  scannedDir = '';
  decide(
    { hook_event_name: 'beforeShellExecution', command: 'git -c user.name=Ada commit -m "save"', cwd: '/work/labz' },
    { scanStaged: (dir) => { scannedDir = dir; return []; } },
  );
  assert.equal(scannedDir, path.resolve('/work/labz'));
});

test('ordinary commands may mention .env or a public pem', () => {
  const allow = (command) => decide(
    { hook_event_name: 'beforeShellExecution', command },
    { scanStaged: () => [] },
  );
  for (const command of [
    'git commit -m "docs: never commit .env files"',
    String.raw`rg "\.env" docs`,
    'grep -n .env .gitignore',
    'openssl x509 -in ca.pem',
    String.raw`Remove-Item web\.env`,
  ]) {
    assert.deepEqual(allow(command), { permission: 'allow' }, command);
  }

  for (const command of ['git add .env', 'cat .env', 'Get-Content .env', 'cp .env saved.env', 'echo x > .env']) {
    assert.equal(allow(command).permission, 'deny', command);
  }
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

test('a PreToolUse edit that removes a secret is allowed', (t) => {
  const dir = tempDir();
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  const token = key('xai-', 20);
  writeFileSync(path.join(dir, 'secret.ts'), `export const key = "${token}";\n`);
  let reads = 0;
  const decision = decide({
    hook_event_name: 'PreToolUse',
    tool_name: 'Edit',
    tool_input: {
      file_path: 'secret.ts',
      old_string: `export const key = "${token}";`,
      new_string: 'export const key = process.env.XAI_API_KEY;',
    },
  }, {
    readFile() {
      reads += 1;
      return `export const key = "${token}";\n`;
    },
  });
  assert.equal(decision, null);
  assert.equal(reads, 0);

  const result = spawnSync(process.execPath, [hookScript], {
    cwd: dir,
    input: JSON.stringify({
      hook_event_name: 'PreToolUse',
      tool_name: 'Edit',
      tool_input: {
        file_path: 'secret.ts',
        old_string: `export const key = "${token}";`,
        new_string: 'export const key = process.env.XAI_API_KEY;',
      },
    }),
    encoding: 'utf8',
  });
  assert.equal(result.status, 0);
  assert.equal(result.stdout, '');
  assert.equal(result.stdout.includes(token), false);
  assert.equal(result.stderr.includes(token), false);
});

test('the claude hook command uses the project directory placeholder', () => {
  const settings = JSON.parse(readFileSync(path.join(repoRoot, '.claude', 'settings.json'), 'utf8'));
  const hook = settings.hooks.PreToolUse[0].hooks[0];
  const text = [hook.command, ...(hook.args ?? [])].join(' ');
  assert.equal(hook.command, 'node');
  assert.match(text, /\$\{CLAUDE_PROJECT_DIR\}[/\\]tools[/\\]pre-pr[/\\]hook\.mjs/);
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

  const bom = spawnSync(process.execPath, [hookScript], {
    input: `\uFEFF${JSON.stringify({ hook_event_name: 'beforeShellExecution', command: 'npm test' })}`,
    encoding: 'utf8',
  });
  assert.equal(bom.status, 0);
  assert.deepEqual(JSON.parse(bom.stdout), { permission: 'allow' });

  const malformed = spawnSync(process.execPath, [hookScript], {
    input: '{',
    encoding: 'utf8',
  });
  assert.equal(malformed.status, 0);
  assert.deepEqual(JSON.parse(malformed.stdout), { permission: 'allow' });
});

test('tracked files in this repository have no high-confidence secret', () => {
  // git ls-files, not the untracked worktree. A local scratch file must not fail this suite.
  const tracked = execFileSync('git', ['ls-files', '-z'], { cwd: repoRoot, encoding: 'utf8' })
    .split('\0')
    .filter(Boolean);
  const findings = [];
  for (const file of tracked) {
    if (shouldSkipPath(file)) continue;
    findings.push(...scanFile(path.join(repoRoot, file)));
  }
  assert.deepEqual(findings.map((finding) => `${finding.file}:${finding.line}:${finding.name}`), []);
});
