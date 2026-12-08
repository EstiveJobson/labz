import assert from 'node:assert/strict';
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { test } from 'node:test';
import { checkPackage, main, noticePackages, requiredFiles } from './check-package.mjs';
import { packageName } from './package.mjs';

const quiet = { log() {}, error() {} };

function write(folder, file, text = 'x') {
  const target = path.join(folder, ...file.split('/'));
  mkdirSync(path.dirname(target), { recursive: true });
  writeFileSync(target, text);
}

function completePackage(t) {
  const folder = mkdtempSync(path.join(os.tmpdir(), 'labz-check-'));
  t.after(() => rmSync(folder, { recursive: true, force: true }));
  for (const file of requiredFiles) {
    write(folder, file);
  }

  write(folder, 'Labz.Host.runtimeconfig.json', JSON.stringify({
    runtimeOptions: { tfm: 'net10.0', frameworks: [{ name: 'Microsoft.NETCore.App' }, { name: 'Microsoft.WindowsDesktop.App' }] },
  }));
  write(folder, 'licenses/THIRD-PARTY-NOTICES.txt', noticePackages.map((name) => `${name} 1.0.0\nLicense: MIT\n`).join('\n'));
  write(folder, 'wwwroot/assets/index-abc.js');
  write(folder, 'wwwroot/assets/index-abc.css');
  write(folder, 'wwwroot/assets/jetbrains-mono-latin-400-normal-abc.woff2');
  write(folder, 'wwwroot/assets/doto-latin-700-normal-abc.woff2');
  return folder;
}

test('a complete framework-dependent package passes', (t) => {
  const folder = completePackage(t);
  assert.deepEqual(checkPackage(folder), []);
  assert.equal(main([folder], quiet), 0);
});

test('missing files are reported', (t) => {
  const folder = completePackage(t);
  rmSync(path.join(folder, 'wwwroot', 'index.html'));
  rmSync(path.join(folder, 'wwwroot', 'assets', 'doto-latin-700-normal-abc.woff2'));
  rmSync(path.join(folder, 'licenses'), { recursive: true });
  rmSync(path.join(folder, 'native', 'ngspice', 'x64', 'sndfile.dll'));

  const problems = checkPackage(folder);

  assert.ok(problems.includes('missing wwwroot/index.html'));
  assert.ok(problems.includes('missing the doto font in wwwroot/assets'));
  assert.ok(problems.includes('missing licenses/fonts/doto/OFL.txt'));
  assert.ok(problems.includes('missing licenses/ngspice/ngspice-COPYING.txt'));
  assert.ok(problems.includes('missing native/ngspice/x64/sndfile.dll'));
  assert.equal(main([folder], quiet), 1);
});

test('a self-contained publish is refused', (t) => {
  const folder = completePackage(t);
  write(folder, 'coreclr.dll');
  write(folder, 'Labz.Host.runtimeconfig.json', JSON.stringify({ runtimeOptions: { includedFrameworks: [] } }));

  const problems = checkPackage(folder);

  assert.ok(problems.some((problem) => problem.startsWith('coreclr.dll is part of the .NET runtime')));
  assert.ok(problems.includes('Labz.Host.runtimeconfig.json does not ask for the Windows Desktop runtime'));
});

test('logs, settings, projects, keys and env files must not ship', (t) => {
  const folder = completePackage(t);
  for (const file of ['logs/labz-20261206.log', 'settings.json', 'wwwroot/.env', 'a/meu.labz.json', 'signing.pfx']) {
    write(folder, file);
  }

  const problems = checkPackage(folder);

  assert.equal(problems.length, 5, problems.join('\n'));
  assert.ok(problems.includes('logs/labz-20261206.log must not ship (log file)'));
});

test('a missing folder or argument fails', () => {
  assert.deepEqual(checkPackage(path.join(os.tmpdir(), 'labz-does-not-exist-123')).length, 1);
  assert.equal(main([], quiet), 2);
});

test('the zip is named after the version and runtime', () => {
  assert.equal(packageName('0.1.0'), 'LABZ-0.1.0-win-x64');
});

test('the third-party notices must ship and name every bundled package (PR15-P2-3)', (t) => {
  const missing = completePackage(t);
  rmSync(path.join(missing, 'licenses', 'THIRD-PARTY-NOTICES.txt'));
  assert.ok(checkPackage(missing).includes('missing licenses/THIRD-PARTY-NOTICES.txt'));

  const empty = completePackage(t);
  write(empty, 'licenses/THIRD-PARTY-NOTICES.txt', '  \n');
  assert.deepEqual(checkPackage(empty), ['licenses/THIRD-PARTY-NOTICES.txt is empty']);

  const partial = completePackage(t);
  write(partial, 'licenses/THIRD-PARTY-NOTICES.txt', noticePackages.filter((name) => name !== 'Humanizer').join('\n'));
  assert.deepEqual(checkPackage(partial), ['licenses/THIRD-PARTY-NOTICES.txt does not name Humanizer']);
});

test('the libomp licence must ship next to the ngspice licences (PR16-P3-1)', (t) => {
  const folder = completePackage(t);
  rmSync(path.join(folder, 'licenses', 'ngspice', 'llvm-openmp-LICENSE.txt'));

  assert.deepEqual(checkPackage(folder), ['missing licenses/ngspice/llvm-openmp-LICENSE.txt']);
});
