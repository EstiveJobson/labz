// Pre-PR check: secret scan of the files this branch changes, then the web lint and
// typecheck scripts. Node only, so the same file runs on Windows PowerShell and on Linux.
//
//   node tools/pre-pr/check.mjs                 secrets, then npm run lint and npm run typecheck
//   node tools/pre-pr/check.mjs --secrets-only  secrets of the changed files
//   node tools/pre-pr/check.mjs --secrets-only path/to/file
//
// On Windows, npm is a `.cmd` shim. Node 26 warns (DEP0190) if that shim is spawned
// with `shell: true` and an argument list. `cmd.exe /d /s /c` runs the fixed script
// name instead. Linux and macOS spawn `npm` directly. Hooks call tools/pre-pr/hook.mjs,
// which only secret-scans the action in front of it.
import { execFileSync } from 'node:child_process';
import { existsSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { listChangedFiles, scanFile, shouldSkipPath } from './secrets.mjs';

const here = path.dirname(fileURLToPath(import.meta.url));
export const repoRoot = path.resolve(here, '..', '..');

const WEB_SCRIPTS = new Set(['lint', 'typecheck']);

export function runNpmScript(script, root, platform, exec) {
  if (!WEB_SCRIPTS.has(script)) throw new Error(`Unsupported npm script: ${script}`);
  const cwd = path.join(root, 'web');
  if (platform === 'win32') {
    exec('cmd.exe', ['/d', '/s', '/c', `npm run ${script}`], {
      cwd,
      stdio: 'inherit',
      shell: false,
      env: process.env,
    });
    return;
  }
  exec('npm', ['run', script], {
    cwd,
    stdio: 'inherit',
    shell: false,
    env: process.env,
  });
}

function displayPath(root, file) {
  const relative = path.relative(root, file);
  if (relative.startsWith('..') || path.isAbsolute(relative)) return file;
  return relative;
}

/**
 * @param {string[]} args
 * @param {{ root?: string, log?: Function, error?: Function, exec?: Function, platform?: string }} [options]
 * @returns {number}
 */
export function main(args, options = {}) {
  const root = options.root ?? repoRoot;
  const log = options.log ?? console.log;
  const error = options.error ?? console.error;
  const exec = options.exec ?? execFileSync;
  const platform = options.platform ?? process.platform;
  const secretsOnly = args.includes('--secrets-only');
  const explicit = args.filter((arg) => !arg.startsWith('--'));

  let files;
  if (explicit.length > 0) {
    files = explicit;
  } else {
    files = listChangedFiles(root, exec);
    if (files === null) {
      error('Could not list changed files with git. Run this from the repository, or pass file paths.');
      return 2;
    }
  }

  const findings = [];
  for (const file of files) {
    const absolute = path.resolve(root, file);
    if (!existsSync(absolute)) {
      if (explicit.length > 0) {
        error(`No such file: ${file}`);
        return 2;
      }
      continue;
    }
    if (shouldSkipPath(file)) continue;
    findings.push(...scanFile(absolute));
  }

  if (findings.length > 0) {
    for (const finding of findings) {
      error(`${displayPath(root, finding.file)}:${finding.line}: ${finding.name}`);
    }
    error(`Secret check failed (${findings.length}). Matching text was not printed.`);
    return 1;
  }

  log(`Secret check clean (${files.length} file(s)).`);
  if (secretsOnly) return 0;

  for (const script of ['lint', 'typecheck']) {
    log(`web: npm run ${script}`);
    try {
      runNpmScript(script, root, platform, exec);
    } catch {
      error(`npm run ${script} failed in web/.`);
      return 1;
    }
  }
  return 0;
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  process.exitCode = main(process.argv.slice(2));
}
