// Builds the LABZ release zip (PKG-1): a framework-dependent publish of the WPF host with the web
// build in wwwroot/, plus the font licenses and the third-party notices. No installer and no auto-update.
// Usage: node tools/package/package.mjs [--out <folder>]   (run "npm run build" in web/ first)
// Prints the zip path; on GitHub Actions it also sets the "name" and "zip" step outputs.
import { execFileSync } from 'node:child_process';
import { appendFileSync, cpSync, existsSync, mkdirSync, mkdtempSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { checkPackage } from './check-package.mjs';
import { buildNotices } from './notices.mjs';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const host = path.join(root, 'host', 'Labz.Host', 'Labz.Host.csproj');
const fonts = path.join(root, 'web', 'src', 'assets', 'fonts');

export const runtime = 'win-x64';

// Windows' own bsdtar writes zip files; a GNU tar earlier in PATH (Git Bash) cannot.
const tar = path.join(process.env.SystemRoot ?? String.raw`C:\Windows`, 'System32', 'tar.exe');

export function packageName(version) {
  return `LABZ-${version}-${runtime}`;
}

function run(command, args) {
  return execFileSync(command, args, { cwd: root, encoding: 'utf8', stdio: ['ignore', 'pipe', 'inherit'] }).trim();
}

function fail(message, problems = []) {
  console.error(message);
  for (const problem of problems) {
    console.error(`  ${problem}`);
  }
  process.exit(1);
}

/**
 * Drops what the publish copies but the app never uses (PR15-P3-8): the WebView2 API docs (*.xml, about 820 kB),
 * the WinForms control (LABZ is WPF) and the second copy of WebView2Loader.dll. WebView2 loads the loader next to
 * Labz.Host.exe; a start with only runtimes/win-x64/native/WebView2Loader.dll fails with DllNotFoundException.
 */
export function trimPublish(folder) {
  for (const entry of readdirSync(folder)) {
    if (/^Microsoft\.Web\.WebView2\..*\.xml$/i.test(entry) || entry === 'Microsoft.Web.WebView2.WinForms.dll') {
      rmSync(path.join(folder, entry));
    }
  }

  const runtimes = path.join(folder, 'runtimes');
  if (!existsSync(path.join(folder, 'WebView2Loader.dll')) || !existsSync(runtimes)) {
    return;
  }

  for (const rid of readdirSync(runtimes)) {
    const native = path.join(runtimes, rid, 'native');
    rmSync(path.join(native, 'WebView2Loader.dll'), { force: true });
    for (const empty of [native, path.join(runtimes, rid)]) {
      if (existsSync(empty) && readdirSync(empty).length === 0) {
        rmSync(empty, { recursive: true });
      }
    }
  }

  if (readdirSync(runtimes).length === 0) {
    rmSync(runtimes, { recursive: true });
  }
}

function main(args) {
  const outIndex = args.indexOf('--out');
  const out = path.resolve(root, outIndex >= 0 ? args[outIndex + 1] : 'artifacts');
  if (!existsSync(path.join(root, 'web', 'dist', 'index.html'))) {
    fail('web/dist/index.html is missing. Run "npm ci" and "npm run build" in web/ first.');
  }

  const version = run('dotnet', ['msbuild', host, '-getProperty:Version']);
  const name = packageName(version);
  const folder = path.join(out, name);
  const zip = path.join(out, `${name}.zip`);
  rmSync(folder, { recursive: true, force: true });
  rmSync(zip, { force: true });
  mkdirSync(out, { recursive: true });

  execFileSync('dotnet', ['publish', host, '-c', 'Release', '-r', runtime, '--self-contained', 'false', '-o', folder], {
    cwd: root,
    stdio: 'inherit',
  });

  trimPublish(folder);

  // The fonts ship inside the web build; their licenses ship next to them (SIL OFL 1.1).
  for (const family of readdirSync(fonts, { withFileTypes: true }).filter((entry) => entry.isDirectory())) {
    cpSync(path.join(fonts, family.name, 'OFL.txt'), path.join(folder, 'licenses', 'fonts', family.name, 'OFL.txt'));
  }

  // The licence texts of the npm and NuGet packages the app ships (PR15-P2-3). It throws when one is missing.
  try {
    writeFileSync(
      path.join(folder, 'licenses', 'THIRD-PARTY-NOTICES.txt'),
      buildNotices({ webDir: path.join(root, 'web'), depsJson: path.join(folder, 'Labz.Host.deps.json') }),
    );
  } catch (error) {
    fail(error.message);
  }

  let problems = checkPackage(folder);
  if (problems.length > 0) {
    fail(`The published folder ${folder} is not complete:`, problems);
  }

  // -a picks the zip format from the extension; the folder is the zip's top level.
  run(tar, ['-a', '-c', '-f', zip, '-C', out, name]);

  // Check what people will actually unzip.
  const unzipped = mkdtempSync(path.join(os.tmpdir(), 'labz-package-'));
  try {
    run(tar, ['-x', '-f', zip, '-C', unzipped]);
    problems = checkPackage(path.join(unzipped, name));
  } finally {
    rmSync(unzipped, { recursive: true, force: true });
  }

  if (problems.length > 0) {
    fail(`The zip ${zip} is not complete:`, problems);
  }

  if (process.env.GITHUB_OUTPUT) {
    appendFileSync(process.env.GITHUB_OUTPUT, `name=${name}\nzip=${zip}\n`);
  }

  console.log(zip);
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  main(process.argv.slice(2));
}
