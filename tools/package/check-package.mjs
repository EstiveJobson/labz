// Checks a published LABZ folder before and after it is zipped (PKG-1, PKG-2).
// Usage: node tools/package/check-package.mjs <folder>
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

/** Files the app needs to start from the folder, with only the .NET 10 and WebView2 runtimes installed. */
export const requiredFiles = [
  'Labz.Host.exe',
  'Labz.Host.dll',
  'Labz.Host.runtimeconfig.json',
  'Labz.Host.deps.json',
  'Labz.Core.dll',
  'Labz.Bridge.dll',
  'Labz.Assistant.dll',
  'Labz.Modules.Circuits.dll',
  'Labz.Spice.dll',
  'Microsoft.Web.WebView2.Core.dll',
  'Microsoft.Web.WebView2.Wpf.dll',
  'WebView2Loader.dll',
  'wwwroot/index.html',
  'licenses/fonts/jetbrains-mono/OFL.txt',
  'licenses/fonts/doto/OFL.txt',
  // ngspice and the libraries it loads (R5), with their licence texts (BSD-3 with exceptions, LGPL-2.1, BSD-2, Apache-2.0).
  'native/ngspice/x64/ngspice.dll',
  'native/ngspice/x64/libomp140.x86_64.dll',
  'native/ngspice/x64/sndfile.dll',
  'native/ngspice/x64/samplerate.dll',
  'licenses/ngspice/ngspice-COPYING.txt',
  'licenses/ngspice/libsndfile-COPYING.txt',
  'licenses/ngspice/libsamplerate-COPYING.txt',
  // libomp140 is the LLVM OpenMP runtime: Apache-2.0 with LLVM Exceptions (PR16-P3-1).
  'licenses/ngspice/llvm-openmp-LICENSE.txt',
  'licenses/ngspice/README.md',
  // The licence texts of the npm and NuGet packages (PR15-P2-3), built by notices.mjs.
  'licenses/THIRD-PARTY-NOTICES.txt',
];

/** Packages whose licence text the notices must hold (PR15-P2-3), matched case-insensitively. */
export const noticePackages = ['react', '@xyflow/react', 'd3-', 'zustand', 'uplot', 'JsonSchema.Net', 'Humanizer', 'Microsoft.Web.WebView2'];

// A framework-dependent publish carries none of the runtime itself.
const runtimeFiles = ['hostfxr.dll', 'hostpolicy.dll', 'coreclr.dll', 'System.Private.CoreLib.dll'];

// Nothing from a developer's machine or a run of the app may ship, nor what the publish copies but the app
// never uses (PR15-P3-8).
const forbidden = [
  { test: (name) => name.toLowerCase().endsWith('.xml'), why: 'API documentation, not used at run time' },
  { test: (name) => name.toLowerCase() === 'microsoft.web.webview2.winforms.dll', why: 'WinForms control; LABZ is WPF' },
  { test: (name) => name.toLowerCase().endsWith('.log'), why: 'log file' },
  { test: (name) => /^\.env(\..*)?$/i.test(name), why: 'environment file' },
  { test: (name) => name.toLowerCase() === 'settings.json', why: 'app settings file' },
  { test: (name) => name.toLowerCase().endsWith('.labz.json'), why: 'project file' },
  { test: (name) => /\.(pfx|snk|pem|key)$/i.test(name), why: 'key or certificate' },
];

function listFiles(folder) {
  return readdirSync(folder, { recursive: true, withFileTypes: true })
    .filter((entry) => entry.isFile())
    .map((entry) => path.relative(folder, path.join(entry.parentPath, entry.name)).split(path.sep).join('/'));
}

/** Returns the problems found in a published folder; an empty list means it is fine to ship. */
export function checkPackage(folder) {
  if (!existsSync(folder)) {
    return [`${folder} does not exist.`];
  }

  const files = listFiles(folder);
  const present = new Set(files.map((file) => file.toLowerCase()));
  const problems = [];

  for (const file of requiredFiles) {
    if (!present.has(file.toLowerCase())) {
      problems.push(`missing ${file}`);
    }
  }

  const assets = files.filter((file) => file.startsWith('wwwroot/assets/'));
  if (!assets.some((file) => file.endsWith('.js'))) {
    problems.push('missing the web script in wwwroot/assets');
  }

  if (!assets.some((file) => file.endsWith('.css'))) {
    problems.push('missing the web styles in wwwroot/assets');
  }

  for (const family of ['jetbrains-mono', 'doto']) {
    if (!assets.some((file) => path.posix.basename(file).startsWith(family) && file.endsWith('.woff2'))) {
      problems.push(`missing the ${family} font in wwwroot/assets`);
    }
  }

  const notices = path.join(folder, 'licenses', 'THIRD-PARTY-NOTICES.txt');
  if (existsSync(notices)) {
    const text = readFileSync(notices, 'utf8').toLowerCase();
    if (text.trim() === '') {
      problems.push('licenses/THIRD-PARTY-NOTICES.txt is empty');
    } else {
      for (const name of noticePackages.filter((candidate) => !text.includes(candidate.toLowerCase()))) {
        problems.push(`licenses/THIRD-PARTY-NOTICES.txt does not name ${name}`);
      }
    }
  }

  for (const file of runtimeFiles) {
    if (present.has(file.toLowerCase())) {
      problems.push(`${file} is part of the .NET runtime; the package must be framework-dependent`);
    }
  }

  const config = path.join(folder, 'Labz.Host.runtimeconfig.json');
  if (existsSync(config)) {
    const options = JSON.parse(readFileSync(config, 'utf8')).runtimeOptions ?? {};
    const frameworks = [options.framework, ...(options.frameworks ?? [])].filter(Boolean).map((framework) => framework.name);
    if (!frameworks.includes('Microsoft.WindowsDesktop.App')) {
      problems.push('Labz.Host.runtimeconfig.json does not ask for the Windows Desktop runtime');
    }
  }

  // WebView2 loads the loader next to the exe; a second copy under runtimes/ is dead weight.
  for (const file of files.filter((candidate) => candidate.includes('/') && path.posix.basename(candidate).toLowerCase() === 'webview2loader.dll')) {
    problems.push(`${file} must not ship (second copy of WebView2Loader.dll)`);
  }

  problems.push(...versionProblems(folder));

  for (const file of files) {
    const name = path.posix.basename(file);
    const rule = forbidden.find((candidate) => candidate.test(name));
    if (rule) {
      problems.push(`${file} must not ship (${rule.why})`);
    }
  }

  return problems;
}

/**
 * The version inside the package, the one of Labz.Host in Labz.Host.deps.json, must be the version in the
 * folder's name, LABZ-<version>-win-x64, which is also the zip's name (PR15-P3-8).
 */
function versionProblems(folder) {
  const deps = path.join(folder, 'Labz.Host.deps.json');
  if (!existsSync(deps)) {
    return [];
  }

  let version;
  try {
    const targets = JSON.parse(readFileSync(deps, 'utf8')).targets ?? {};
    const host = Object.values(targets).flatMap((target) => Object.keys(target)).find((key) => key.startsWith('Labz.Host/'));
    version = host?.slice('Labz.Host/'.length);
  } catch {
    return ['Labz.Host.deps.json is not valid JSON'];
  }

  if (!version) {
    return ['Labz.Host.deps.json does not name the Labz.Host version'];
  }

  const named = /^LABZ-(.+)-win-x64$/.exec(path.basename(path.resolve(folder)))?.[1];
  return named === version ? [] : [`the package holds Labz.Host ${version}, but its name says ${named ?? 'no version'}`];
}

export function main(args, out = console) {
  const [folder] = args;
  if (!folder) {
    out.error('Usage: node tools/package/check-package.mjs <folder>');
    return 2;
  }

  const problems = checkPackage(folder);
  for (const problem of problems) {
    out.error(problem);
  }

  out.log(problems.length === 0 ? `${folder}: package is complete.` : `${folder}: ${problems.length} problem(s).`);
  return problems.length === 0 ? 0 : 1;
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  process.exitCode = main(process.argv.slice(2));
}
