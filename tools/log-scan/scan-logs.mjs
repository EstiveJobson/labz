// Scans LABZ log files for secrets and user profile paths (PKG-2).
// Usage: node tools/log-scan/scan-logs.mjs <folder> [--require-logs]
// Exits with 1 when a log holds a forbidden pattern, or when --require-logs is given and the
// folder holds no log file (so a broken test run cannot pass the scan by writing nothing).
import { readdirSync, readFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));

export function loadPatterns(file = path.join(here, 'patterns.json')) {
  const { patterns } = JSON.parse(readFileSync(file, 'utf8'));
  return patterns.map(({ name, regex }) => ({ name, regex: new RegExp(regex, 'i') }));
}

/** The findings in one text: the pattern name and the 1-based line of each match. */
export function scanText(text, patterns = loadPatterns()) {
  const findings = [];
  text.split(/\r?\n/).forEach((line, index) => {
    for (const { name, regex } of patterns) {
      if (regex.test(line)) {
        findings.push({ name, line: index + 1 });
      }
    }
  });
  return findings;
}

/** Every *.log file under a folder. */
export function findLogs(folder) {
  return readdirSync(folder, { recursive: true, withFileTypes: true })
    .filter((entry) => entry.isFile() && entry.name.toLowerCase().endsWith('.log'))
    .map((entry) => path.join(entry.parentPath, entry.name));
}

export function main(args, out = console) {
  const folder = args.find((arg) => !arg.startsWith('--'));
  if (!folder) {
    out.error('Usage: node tools/log-scan/scan-logs.mjs <folder> [--require-logs]');
    return 2;
  }

  const logs = findLogs(folder);
  if (logs.length === 0 && args.includes('--require-logs')) {
    out.error(`No log files under ${folder}.`);
    return 1;
  }

  const patterns = loadPatterns();
  let failed = false;
  for (const log of logs) {
    // Only the pattern name and line are printed, never the matching text itself.
    for (const finding of scanText(readFileSync(log, 'utf8'), patterns)) {
      out.error(`${log}:${finding.line}: ${finding.name}`);
      failed = true;
    }
  }

  out.log(`Scanned ${logs.length} log file(s): ${failed ? 'forbidden content found' : 'clean'}.`);
  return failed ? 1 : 0;
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  process.exitCode = main(process.argv.slice(2));
}
