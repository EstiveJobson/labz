import assert from 'node:assert/strict';
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { test } from 'node:test';
import { buildNotices } from './notices.mjs';

function write(folder, file, text) {
  const target = path.join(folder, ...file.split('/'));
  mkdirSync(path.dirname(target), { recursive: true });
  writeFileSync(target, text);
}

// A fake web folder and NuGet cache: two production npm packages, one dev package, and two NuGet packages.
function fixture(t) {
  const root = mkdtempSync(path.join(os.tmpdir(), 'labz-notices-'));
  t.after(() => rmSync(root, { recursive: true, force: true }));
  const web = path.join(root, 'web');
  const nuget = path.join(root, 'nuget');
  write(web, 'package-lock.json', JSON.stringify({
    packages: {
      '': { name: 'labz-web' },
      'node_modules/alpha': { version: '1.2.3', license: 'MIT' },
      'node_modules/react-compiler-runtime': { version: '1.0.0', license: 'MIT' },
      'node_modules/devtool': { version: '9.9.9', dev: true },
    },
  }));
  write(web, 'node_modules/alpha/package.json', JSON.stringify({ name: 'alpha', version: '1.2.3', license: 'MIT' }));
  write(web, 'node_modules/alpha/LICENSE.md', 'Alpha licence text');
  write(web, 'node_modules/react-compiler-runtime/package.json', JSON.stringify({ name: 'react-compiler-runtime', version: '1.0.0', license: 'MIT' }));

  write(nuget, 'filed/2.0.0/filed.nuspec', '<package><metadata><license type="file">EULA.txt</license></metadata></package>');
  write(nuget, 'filed/2.0.0/EULA.txt', 'Filed EULA text');
  write(nuget, 'filed/2.0.0/NOTICE.txt', 'Filed notice text');
  write(nuget, 'plain/3.0.0/plain.nuspec',
    '<package><metadata><license type="expression">MIT</license><copyright>Copyright (c) Plain Authors</copyright></metadata></package>');
  const deps = path.join(root, 'Labz.Host.deps.json');
  write(root, 'Labz.Host.deps.json', JSON.stringify({
    libraries: {
      'Labz.Host/0.1.0': { type: 'project' },
      'Filed/2.0.0': { type: 'package', path: 'filed/2.0.0' },
      'Plain/3.0.0': { type: 'package', path: 'plain/3.0.0' },
    },
  }));
  return { web, nuget, deps };
}

test('the notices hold each shipped package with its version, licence and text (PR15-P2-3)', (t) => {
  const { web, nuget, deps } = fixture(t);

  const text = buildNotices({ webDir: web, depsJson: deps, nugetRoot: nuget });

  assert.match(text, /alpha 1\.2\.3 \(npm\)\nLicense: MIT\n=+\n\nAlpha licence text/);
  assert.match(text, /react-compiler-runtime 1\.0\.0 \(npm\)[\s\S]*Copyright \(c\) Meta Platforms/);
  assert.match(text, /Filed 2\.0\.0 \(NuGet\)\nLicense: see EULA\.txt[\s\S]*Filed EULA text\n\nFiled notice text/);
  assert.match(text, /Plain 3\.0\.0 \(NuGet\)\nLicense: MIT[\s\S]*Copyright \(c\) Plain Authors\n\nPermission is hereby granted/);
  assert.doesNotMatch(text, /devtool/);
});

test('a package with no licence text fails the notices (PR15-P2-3)', (t) => {
  const { web, nuget, deps } = fixture(t);
  rmSync(path.join(web, 'node_modules', 'alpha', 'LICENSE.md'));
  rmSync(path.join(nuget, 'filed', '2.0.0', 'EULA.txt'));
  rmSync(path.join(nuget, 'filed', '2.0.0', 'NOTICE.txt'));

  assert.throws(
    () => buildNotices({ webDir: web, depsJson: deps, nugetRoot: nuget }),
    /No licence text found for: npm alpha@1\.2\.3, NuGet Filed@2\.0\.0/,
  );
});
