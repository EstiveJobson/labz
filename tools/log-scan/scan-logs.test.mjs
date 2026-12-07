import assert from 'node:assert/strict';
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { test } from 'node:test';
import { main, scanText } from './scan-logs.mjs';

const quiet = { log() {}, error() {} };

test('flags every forbidden pattern', () => {
  const lines = [
    'key xai-abc123',
    'token sk-live123',
    'Authorization: Bearer abc.def',
    'PASSWORD=hunter2',
    'api_key=1',
    'apikey 2',
    'API-KEY 3',
    String.raw`   at Labz.X() in C:\Users\someone\labz\X.cs:line 3`,
    'at d:/users/someone/file.cs',
  ];
  for (const line of lines) {
    assert.equal(scanText(line).length, 1, line);
  }
});

test('lets a clean log through', () => {
  const log = [
    '2026-12-06T10:00:00.000-03:00 INFO project.saved',
    '2026-12-06T10:00:01.000-03:00 ERROR dispatcher.failed',
    'System.InvalidOperationException',
    String.raw`   at Labz.Bridge.BridgeDispatcher.HandleLocked(String text) in %USERPROFILE%\Desktop\labz\core\Labz.Bridge\BridgeDispatcher.cs:line 130`,
    String.raw`   at System.Threading.Tasks.Task-like.Run() in D:\a\labz\labz\core\X.cs:line 1`,
  ].join('\r\n');
  assert.deepEqual(scanText(log), []);
});

test('reports the line of each finding', () => {
  assert.deepEqual(scanText('ok\nok\npassword'), [{ name: 'password', line: 3 }]);
});

test('scans log files in nested folders and fails on a finding', (t) => {
  const folder = mkdtempSync(path.join(os.tmpdir(), 'labz-scan-'));
  t.after(() => rmSync(folder, { recursive: true, force: true }));
  mkdirSync(path.join(folder, 'a', 'b'), { recursive: true });
  writeFileSync(path.join(folder, 'a', 'clean.log'), 'INFO project.saved\n');
  assert.equal(main([folder], quiet), 0);

  writeFileSync(path.join(folder, 'a', 'b', 'leak.log'), 'Bearer abc\n');
  writeFileSync(path.join(folder, 'a', 'b', 'notes.txt'), 'password\n');
  assert.equal(main([folder], quiet), 1);
});

test('with --require-logs an empty folder fails', (t) => {
  const folder = mkdtempSync(path.join(os.tmpdir(), 'labz-scan-'));
  t.after(() => rmSync(folder, { recursive: true, force: true }));
  assert.equal(main([folder], quiet), 0);
  assert.equal(main([folder, '--require-logs'], quiet), 1);
  assert.equal(main([], quiet), 2);
});
