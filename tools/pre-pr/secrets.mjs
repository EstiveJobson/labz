// High-confidence secret check for source files and tool-call text.
// Patterns are deliberately narrower than tools/log-scan: logs must not even contain the
// word "password", but this repo's tests and docs use short fixture strings such as
// "xai-abc123" and "sk-segredo123". The lengths here match the key-like regex already
// used in tests/Labz.Bridge.Tests/AssistantBridgeTests.cs (xai- plus 20 characters).
// Findings report the pattern name and line only. The matching text is never returned.
import { execFileSync } from 'node:child_process';
import { readFileSync, statSync } from 'node:fs';
import path from 'node:path';

export const MAX_BYTES = 8_000_000;

export const CONTENT_PATTERNS = [
  { name: 'private key', regex: /-----BEGIN (?:[A-Z0-9]+ )?PRIVATE KEY-----/ },
  { name: 'xAI key', regex: /\bxai-[A-Za-z0-9]{20,}/ },
  { name: 'secret key (sk-)', regex: /\bsk-[A-Za-z0-9]{20,}/ },
  { name: 'GitHub token', regex: /\bghp_[A-Za-z0-9]{20,}/ },
  { name: 'GitHub fine-grained token', regex: /\bgithub_pat_[A-Za-z0-9_]{20,}/ },
  { name: 'AWS access key', regex: /\bAKIA[0-9A-Z]{16}\b/ },
  { name: 'Slack token', regex: /\bxox[baprs]-[A-Za-z0-9-]{10,}/ },
  { name: 'bearer token', regex: /\bBearer\s+[A-Za-z0-9._~+/-]{24,}/ },
];

const SKIP_DIRS = new Set(['node_modules', 'bin', 'obj', 'dist', 'artifacts', '.git', 'coverage', '.vite']);

const BINARY_EXT = new Set([
  '.dll', '.exe', '.pdb', '.png', '.jpg', '.jpeg', '.gif', '.webp', '.ico',
  '.woff', '.woff2', '.ttf', '.otf', '.zip', '.7z', '.nupkg', '.snk',
]);

/** Last path segment, for both `web/.env` and `web\\.env`. */
export function baseName(filePath) {
  const parts = String(filePath).replaceAll('\\', '/').split('/');
  return parts[parts.length - 1] || String(filePath);
}

/**
 * @returns {{ name: string, line: number } | null}
 * `.env.example` is allowed (`.gitignore` re-includes it). Every other `.env` name is not.
 */
export function forbiddenFileReason(filePath) {
  const base = baseName(filePath).toLowerCase();
  if (base === '.env' || (base.startsWith('.env.') && base !== '.env.example')) {
    return { name: 'dotenv file', line: 1 };
  }
  if (base === 'assistant.credential') return { name: 'assistant credential', line: 1 };
  // A public certificate is often named `ca.pem`. Only the private-key filenames are blocked.
  // `.p12` and `.pfx` are key stores. Private-key text is still caught by the content patterns.
  const stem = base.startsWith('.') ? base : base.replace(/\.[^.]+$/, '');
  if (stem === 'id_rsa' || stem === 'id_ed25519' || stem === 'id_ecdsa') {
    return { name: 'private key file', line: 1 };
  }
  if (/\.(?:p12|pfx)$/.test(base)) return { name: 'certificate or key file', line: 1 };
  return null;
}

export function shouldSkipPath(filePath) {
  return String(filePath)
    .replaceAll('\\', '/')
    .split('/')
    .some((part) => SKIP_DIRS.has(part));
}

/** @returns {{ name: string, line: number }[]} */
export function scanText(text, patterns = CONTENT_PATTERNS) {
  const findings = [];
  String(text).split(/\r?\n/).forEach((line, index) => {
    for (const { name, regex } of patterns) {
      if (regex.test(line)) findings.push({ name, line: index + 1 });
    }
  });
  return findings;
}

/** UTF-8 text, or null when the path is missing, skipped, binary, or too large. */
export function readTextFile(filePath) {
  if (shouldSkipPath(filePath)) return null;
  try {
    const stat = statSync(filePath);
    if (!stat.isFile() || stat.size > MAX_BYTES) return null;
    if (BINARY_EXT.has(path.extname(filePath).toLowerCase())) return null;
    const bytes = readFileSync(filePath);
    if (bytes.includes(0)) return null;
    return bytes.toString('utf8');
  } catch {
    return null;
  }
}

/**
 * @returns {{ name: string, line: number, file: string }[]}
 * Missing files produce a finding only when the name itself is forbidden.
 */
export function scanFile(filePath) {
  const findings = [];
  const named = forbiddenFileReason(filePath);
  if (named) findings.push({ ...named, file: filePath });
  const text = readTextFile(filePath);
  if (text === null) return findings;
  for (const finding of scanText(text)) findings.push({ ...finding, file: filePath });
  return findings;
}

function gitText(args, cwd, exec) {
  try {
    // Pipe stderr. An empty repo has no HEAD yet, and git writes "fatal" for that.
    // The caller treats a failure as "no paths", which is fail-open for the hook.
    return String(exec('git', args, { cwd, encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'] }));
  } catch {
    return null;
  }
}

function gitPaths(args, cwd, exec) {
  const text = gitText([...args, '-z'], cwd, exec);
  if (text === null) return null;
  return text.split('\0').map((item) => item.trim()).filter(Boolean);
}

function diffBase(root, exec) {
  for (const ref of ['origin/main', 'main']) {
    const text = gitText(['merge-base', 'HEAD', ref], root, exec);
    const sha = text?.trim().split(/\s+/)[0];
    if (sha && /^[0-9a-f]{7,64}$/i.test(sha)) return sha;
  }
  return null;
}

/**
 * Changed files for a pre-PR check: branch vs `origin/main` (then local `main`),
 * plus staged, unstaged, and untracked. When neither base exists, the tracked
 * `git ls-files` list is used so a branch without `main` is still scanned.
 */
export function listChangedFiles(root, exec = execFileSync) {
  const untracked = gitPaths(['ls-files', '--others', '--exclude-standard'], root, exec);
  if (untracked === null) return null;

  const worktree = gitPaths(['diff', '--name-only', '--diff-filter=ACMR'], root, exec) ?? [];
  const staged = gitPaths(['diff', '--name-only', '--cached', '--diff-filter=ACMR'], root, exec) ?? [];

  const sha = diffBase(root, exec);
  const branch = sha
    ? gitPaths(['diff', '--name-only', '--diff-filter=ACMR', `${sha}...HEAD`], root, exec) ?? []
    : gitPaths(['ls-files'], root, exec) ?? [];

  return [...new Set([...branch, ...worktree, ...staged, ...untracked])];
}

/** Staged paths only, for a `git commit` hook. An empty list on git failure fails open. */
export function scanStagedFiles(cwd, exec = execFileSync) {
  const names = gitPaths(['diff', '--cached', '--name-only', '--diff-filter=ACMR'], cwd, exec);
  if (!names) return [];
  const findings = [];
  for (const name of names) {
    findings.push(...scanFile(path.resolve(cwd, name)));
  }
  return findings;
}
