// Builds licenses/THIRD-PARTY-NOTICES.txt for the release zip (PR15-P2-3), with no new dependency:
// - the production npm packages of web/ (from web/package-lock.json, without dev packages), whose code
//   the Vite build bundles into wwwroot;
// - the NuGet packages the host ships (the "package" libraries of Labz.Host.deps.json), read from the
//   NuGet cache.
// Each entry names the package, its version, its licence id and the full licence text. A package whose
// text cannot be found makes the build fail.
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const fallbacks = path.join(here, 'licenses');

// Packages that ship no licence file, and the committed text that stands in (see licenses/README.md).
const knownTexts = { 'react-compiler-runtime': 'react-compiler-runtime-LICENSE.txt' };

const licenseFile = /^(?:licen[cs]e|copying)(?:[.-].*)?$/i;
const noticeFile = /^notice(?:\.(?:md|txt))?$/i;

function read(file) {
  return readFileSync(file, 'utf8').replace(/\r\n/g, '\n').trim();
}

function filesIn(folder, pattern) {
  return existsSync(folder)
    ? readdirSync(folder, { withFileTypes: true }).filter((entry) => entry.isFile() && pattern.test(entry.name)).map((entry) => entry.name).sort()
    : [];
}

/** The production npm packages of a web folder, from its lockfile, with their licence texts. */
export function npmEntries(webDir) {
  const lock = JSON.parse(readFileSync(path.join(webDir, 'package-lock.json'), 'utf8'));
  const entries = [];
  const missing = [];
  for (const [key, info] of Object.entries(lock.packages ?? {})) {
    if (key === '' || info.dev || info.devOptional || !key.includes('node_modules/')) {
      continue;
    }

    const folder = path.join(webDir, ...key.split('/'));
    const manifest = path.join(folder, 'package.json');
    const pkg = existsSync(manifest) ? JSON.parse(readFileSync(manifest, 'utf8')) : {};
    const name = pkg.name ?? key.slice(key.lastIndexOf('node_modules/') + 'node_modules/'.length);
    const version = pkg.version ?? info.version ?? '';
    const license = pkg.license ?? info.license ?? 'UNKNOWN';
    const texts = filesIn(folder, licenseFile).map((file) => read(path.join(folder, file)));
    if (texts.length === 0 && knownTexts[name]) {
      texts.push(read(path.join(fallbacks, knownTexts[name])));
    }

    if (texts.length === 0) {
      missing.push(`npm ${name}@${version}`);
      continue;
    }

    entries.push({ source: 'npm', name, version, license, texts });
  }

  return { entries, missing };
}

function nuspecField(text, tag) {
  return new RegExp(`<${tag}(?:\\s[^>]*)?>([^<]*)</${tag}>`, 'i').exec(text)?.[1]?.trim();
}

/** The NuGet packages a published app ships, from its deps.json, with their licence texts. */
export function nugetEntries(depsJsonPath, nugetRoot = defaultNugetRoot()) {
  const deps = JSON.parse(readFileSync(depsJsonPath, 'utf8'));
  const entries = [];
  const missing = [];
  for (const [key, library] of Object.entries(deps.libraries ?? {})) {
    if (library.type !== 'package') {
      continue;
    }

    const [name, version] = key.split('/');
    const folder = path.join(nugetRoot, ...(library.path ?? `${name}/${version}`).toLowerCase().split('/'));
    const nuspecFile = filesIn(folder, /\.nuspec$/i)[0];
    const nuspec = nuspecFile ? readFileSync(path.join(folder, nuspecFile), 'utf8') : '';
    const licenseTag = /<license\s+type="(file|expression)"\s*>([^<]*)<\/license>/i.exec(nuspec);
    const texts = [];
    let license = 'UNKNOWN';
    if (licenseTag?.[1] === 'file') {
      const file = path.join(folder, ...licenseTag[2].trim().split(/[\\/]/));
      license = `see ${licenseTag[2].trim()}`;
      if (existsSync(file)) {
        texts.push(read(file));
      }
    } else if (licenseTag?.[1] === 'expression') {
      license = licenseTag[2].trim();
      texts.push(...filesIn(folder, licenseFile).map((file) => read(path.join(folder, file))));
      if (texts.length === 0 && license === 'MIT') {
        const copyright = nuspecField(nuspec, 'copyright') ?? `Copyright (c) the ${name} authors`;
        texts.push(read(path.join(fallbacks, 'MIT-template.txt')).replace('{copyright}', copyright));
      }
    } else {
      texts.push(...filesIn(folder, licenseFile).map((file) => read(path.join(folder, file))));
    }

    texts.push(...filesIn(folder, noticeFile).map((file) => read(path.join(folder, file))));
    if (texts.length === 0) {
      missing.push(`NuGet ${name}@${version}`);
      continue;
    }

    entries.push({ source: 'NuGet', name, version, license, texts });
  }

  return { entries, missing };
}

export function defaultNugetRoot() {
  return process.env.NUGET_PACKAGES ?? path.join(os.homedir(), '.nuget', 'packages');
}

/** The notices file. Throws, naming every package, when a licence text is missing. */
export function buildNotices({ webDir, depsJson, nugetRoot }) {
  const npm = npmEntries(webDir);
  const nuget = nugetEntries(depsJson, nugetRoot);
  const missing = [...npm.missing, ...nuget.missing];
  if (missing.length > 0) {
    throw new Error(`No licence text found for: ${missing.join(', ')}`);
  }

  const entries = [...npm.entries, ...nuget.entries].sort((a, b) =>
    a.source.localeCompare(b.source) || a.name.localeCompare(b.name, 'en'));
  const rule = '='.repeat(78);
  const parts = [
    'LABZ third-party notices',
    '',
    'LABZ ships the packages below. Each entry gives the package, its version, its licence and the',
    'licence text. The fonts (SIL OFL 1.1) and ngspice with the libraries it loads have their own',
    'licence files in the fonts and ngspice folders next to this one.',
    '',
  ];
  for (const entry of entries) {
    parts.push(rule, `${entry.name} ${entry.version} (${entry.source})`, `License: ${entry.license}`, rule, '', ...entry.texts.flatMap((text) => [text, '']));
  }

  return `${parts.join('\n').trimEnd()}\n`;
}
