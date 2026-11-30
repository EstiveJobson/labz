import { execFileSync } from 'node:child_process';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const web = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const repo = resolve(web, '..');

execFileSync(process.execPath, ['scripts/gen-types.mjs'], { cwd: web, stdio: 'inherit' });
execFileSync(process.execPath, ['scripts/gen-strings.mjs'], { cwd: web, stdio: 'inherit' });
execFileSync(
  'git',
  ['diff', '--exit-code', '--', 'web/src/bridge/generated/bridge.ts', 'web/src/i18n/strings.pt-BR.json'],
  { cwd: repo, stdio: 'inherit' },
);
