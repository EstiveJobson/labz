// Secret guard for Claude Code (.claude/settings.json) and Cursor/Grok Build
// (.cursor/hooks.json). Reads one JSON object from stdin and prints a JSON decision.
// Claude Code starts it in exec form: node ${CLAUDE_PROJECT_DIR}/tools/pre-pr/hook.mjs.
// That placeholder is substituted before any shell runs, so PowerShell and Bash both
// keep working after `cd`. Cursor keeps a workspace-relative command.
//
// A clean Cursor permission event prints {"permission":"allow"} because those hooks
// block when stdout is not valid JSON. On any thrown error the hook fails open, so a
// bug here does not freeze the editor. Malformed JSON also prints allow. The strict
// pre-PR command is check.mjs.
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { baseName, forbiddenFileReason, readTextFile, scanStagedFiles, scanText, shouldSkipPath } from './secrets.mjs';

const TEXT_KEYS = ['content', 'contents', 'new_string', 'new_text', 'new_source', 'text'];
const SEARCH_TOOLS = new Set(['rg', 'grep', 'findstr', 'select-string']);
const READ_OR_COPY = new Set(['cat', 'get-content', 'gc', 'cp', 'copy', 'copy-item', 'cpi', 'type']);
const MESSAGE_FLAGS = new Set(['-m', '--message', '--body']);
const GIT_VALUE_OPTIONS = new Set([
  '-C', '-c', '--git-dir', '--work-tree', '--namespace', '--config-env', '--super-prefix', '--exec-path',
]);

function commandOf(input) {
  if (typeof input?.command === 'string') return input.command;
  if (typeof input?.tool_input?.command === 'string') return input.tool_input.command;
  return '';
}

function filePathsOf(input) {
  const found = [];
  const push = (value) => {
    if (typeof value === 'string' && value.length > 0) found.push(value);
  };
  push(input?.file_path);
  push(input?.filePath);
  push(input?.path);
  push(input?.notebook_path);
  const tool = input?.tool_input;
  if (tool && typeof tool === 'object') {
    push(tool.file_path);
    push(tool.filePath);
    push(tool.path);
    push(tool.notebook_path);
  }
  return found;
}

function appendNewText(chunks, value) {
  if (!value || typeof value !== 'object') return;
  for (const key of TEXT_KEYS) {
    if (typeof value[key] === 'string') chunks.push(value[key]);
  }
  if (Array.isArray(value.edits)) {
    for (const edit of value.edits) appendNewText(chunks, edit);
  }
}

function stringsToScan(input) {
  const chunks = [];
  const command = commandOf(input);
  if (command) chunks.push(command);
  appendNewText(chunks, input?.tool_input);
  if (Array.isArray(input?.edits)) {
    for (const edit of input.edits) appendNewText(chunks, edit);
  }
  for (const key of TEXT_KEYS) {
    if (typeof input?.[key] === 'string') chunks.push(input[key]);
  }
  return chunks;
}

function commandBase(token) {
  let name = baseName(token).toLowerCase();
  if (name.endsWith('.exe')) name = name.slice(0, -4);
  return name;
}

/** Split on `&&`, `||`, `|`, `;`, and newlines, but not inside quotes. */
export function splitShellSegments(command) {
  const segments = [];
  let current = '';
  let quote = '';
  for (let i = 0; i < command.length; i += 1) {
    const ch = command[i];
    if (quote) {
      current += ch;
      if (ch === quote) quote = '';
      continue;
    }
    if (ch === '"' || ch === "'") {
      quote = ch;
      current += ch;
      continue;
    }
    const next = command[i + 1];
    if ((ch === '&' && next === '&') || (ch === '|' && next === '|') || ch === '|' || ch === ';' || ch === '\n') {
      if (current.trim()) segments.push(current.trim());
      current = '';
      if ((ch === '&' && next === '&') || (ch === '|' && next === '|')) i += 1;
      continue;
    }
    current += ch;
  }
  if (current.trim()) segments.push(current.trim());
  return segments;
}

function tokenize(segment) {
  const tokens = [];
  let current = '';
  let quote = '';
  const push = () => {
    if (current.length > 0) tokens.push(current);
    current = '';
  };
  for (let i = 0; i < segment.length; i += 1) {
    const ch = segment[i];
    if (quote) {
      if (ch === quote) quote = '';
      else current += ch;
      continue;
    }
    if (ch === '"' || ch === "'") {
      quote = ch;
      continue;
    }
    if (ch === ' ' || ch === '\t') {
      push();
      continue;
    }
    current += ch;
  }
  push();
  return tokens;
}

function splitCommand(segment) {
  const tokens = tokenize(segment);
  const argv = [];
  const redirects = [];
  for (let i = 0; i < tokens.length; i += 1) {
    const token = tokens[i];
    const match = /^(?:(\d*)(>>|>)|(<))(.*)$/.exec(token);
    if (match) {
      const target = match[4] ?? '';
      if (target.startsWith('&')) continue;
      if (target.length > 0) redirects.push(target);
      else if (i + 1 < tokens.length) {
        i += 1;
        redirects.push(tokens[i]);
      }
      continue;
    }
    argv.push(token);
  }
  return { argv, redirects };
}

function gitInvocation(argv) {
  if (commandBase(argv[0] ?? '') !== 'git') return null;
  let i = 1;
  let dir = null;
  while (i < argv.length) {
    const arg = argv[i];
    if (arg === '--') return { sub: argv[i + 1] ?? '', rest: argv.slice(i + 1), dir };
    if (GIT_VALUE_OPTIONS.has(arg)) {
      if (arg === '-C' && argv[i + 1]) dir = argv[i + 1];
      i += 2;
      continue;
    }
    if (arg.startsWith('--git-dir=') || arg.startsWith('--work-tree=')) {
      i += 1;
      continue;
    }
    if (arg.startsWith('-')) {
      i += 1;
      continue;
    }
    return { sub: arg, rest: argv.slice(i + 1), dir };
  }
  return { sub: '', rest: [], dir };
}

function operands(args, skipFlags) {
  const paths = [];
  for (let i = 0; i < args.length; i += 1) {
    const arg = args[i];
    if (arg === '--') {
      paths.push(...args.slice(i + 1));
      break;
    }
    const eq = arg.indexOf('=');
    const flag = (eq === -1 ? arg : arg.slice(0, eq)).toLowerCase();
    if (skipFlags.has(flag)) {
      if (eq === -1) i += 1;
      continue;
    }
    if (arg.startsWith('-')) continue;
    paths.push(arg);
  }
  return paths;
}

function pathFindings(paths) {
  const findings = [];
  for (const filePath of paths) {
    const named = forbiddenFileReason(filePath);
    if (named) findings.push({ ...named, file: filePath });
  }
  return findings;
}

/**
 * Filename hits only. A command is checked when it reads, stages, or copies a file,
 * or when it redirects into one. Search tools and `-m` / `--body` values are not file paths.
 */
export function commandPathFindings(command) {
  const findings = [];
  for (const segment of splitShellSegments(command)) {
    const { argv, redirects } = splitCommand(segment);
    findings.push(...pathFindings(redirects));
    if (argv.length === 0) continue;
    const name = commandBase(argv[0]);
    if (SEARCH_TOOLS.has(name)) continue;
    const git = gitInvocation(argv);
    if (git) {
      if (git.sub === 'add' || git.sub === 'stage') findings.push(...pathFindings(operands(git.rest, new Set())));
      else if (git.sub === 'commit') findings.push(...pathFindings(operands(git.rest, MESSAGE_FLAGS)));
      continue;
    }
    if (READ_OR_COPY.has(name)) findings.push(...pathFindings(operands(argv.slice(1), new Set())));
  }
  return findings;
}

/** Directories whose index a `git commit` in this command would use. */
export function gitCommitDirs(command, cwd) {
  const dirs = [];
  for (const segment of splitShellSegments(command)) {
    const { argv } = splitCommand(segment);
    const git = gitInvocation(argv);
    if (git?.sub !== 'commit') continue;
    dirs.push(git.dir ? path.resolve(cwd, git.dir) : path.resolve(cwd));
  }
  return dirs;
}

/** `git commit`, including global `-C` and `-c` options, but not `git commit-tree`. */
export function isGitCommit(command) {
  return gitCommitDirs(command, '').length > 0;
}

export function classify(event, input) {
  if (event === 'beforeShellExecution' || event === 'preToolUse' || event === 'beforeReadFile') {
    return 'cursor-permission';
  }
  if (event === 'afterFileEdit' || event === 'postToolUse' || event === 'afterShellExecution') {
    return 'cursor-observe';
  }
  if (event === 'PreToolUse') return 'claude-pre';
  if (event === 'PostToolUse') return 'claude-post';
  // Cursor's beforeShellExecution payload puts `command` on the object itself.
  if (typeof input?.command === 'string' && input.tool_input == null && !event) return 'cursor-permission';
  return 'observe';
}

export function collectFindings(input, readFile, { readDisk = true } = {}) {
  const findings = [];
  for (const filePath of filePathsOf(input)) {
    const named = forbiddenFileReason(filePath);
    if (named) findings.push({ ...named, file: filePath });
    if (!readDisk || shouldSkipPath(filePath)) continue;
    const text = readFile(filePath);
    if (typeof text === 'string') {
      for (const finding of scanText(text)) findings.push({ ...finding, file: filePath });
    }
  }
  for (const chunk of stringsToScan(input)) {
    for (const finding of scanText(chunk)) findings.push(finding);
  }
  findings.push(...commandPathFindings(commandOf(input)));
  return findings;
}

export function formatReason(findings) {
  const seen = new Set();
  const lines = [];
  for (const finding of findings) {
    const where = finding.file ? `${finding.file}:${finding.line}` : `line ${finding.line}`;
    const line = `${where}: ${finding.name}`;
    if (seen.has(line)) continue;
    seen.add(line);
    lines.push(line);
    if (lines.length === 8) break;
  }
  return `Secret check blocked this action. ${lines.join('; ')}. Matching text was not printed.`;
}

/**
 * JSON for stdout, or null when the hook should stay silent.
 * `readFile` and `scanStaged` are test seams. `scanStaged` runs only for `git commit`.
 * PreToolUse does not read the file on disk: the new text is what the tool is about to write.
 */
export function decide(input, deps = {}) {
  const event = String(input?.hook_event_name ?? input?.hookEventName ?? '');
  const kind = classify(event, input);
  const readFile = deps.readFile ?? (() => null);
  const findings = collectFindings(input, readFile, { readDisk: kind !== 'claude-pre' });

  const command = commandOf(input);
  if (command) {
    const cwd = typeof input?.cwd === 'string' && input.cwd.length > 0 ? input.cwd : process.cwd();
    const dirs = gitCommitDirs(command, cwd);
    if (dirs.length > 0) {
      try {
        const scan = deps.scanStaged ?? ((dir) => scanStagedFiles(dir));
        for (const dir of dirs) findings.push(...scan(dir));
      } catch {
        // Fail open. check.mjs is the strict gate.
      }
    }
  }

  if (findings.length === 0) {
    return kind === 'cursor-permission' ? { permission: 'allow' } : null;
  }

  const reason = formatReason(findings);
  if (kind === 'cursor-permission') {
    return { permission: 'deny', user_message: reason, agent_message: reason };
  }
  if (kind === 'claude-pre') {
    return {
      hookSpecificOutput: {
        hookEventName: 'PreToolUse',
        permissionDecision: 'deny',
        permissionDecisionReason: reason,
      },
    };
  }
  if (kind === 'claude-post') return { decision: 'block', reason };
  return { additional_context: reason };
}

async function readStdin() {
  if (process.stdin.isTTY) return '';
  const chunks = [];
  for await (const chunk of process.stdin) chunks.push(chunk);
  return Buffer.concat(chunks).toString('utf8');
}

function writeAllow() {
  process.stdout.write(`${JSON.stringify({ permission: 'allow' })}\n`);
}

function failOpen(input) {
  const event = String(input?.hook_event_name ?? input?.hookEventName ?? '');
  if (!input || classify(event, input) === 'cursor-permission') writeAllow();
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  let text = await readStdin();
  if (text.charCodeAt(0) === 0xfeff) text = text.slice(1);
  if (text.trim()) {
    let input = null;
    try {
      input = JSON.parse(text);
      const decision = decide(input, { readFile: readTextFile });
      if (decision) process.stdout.write(`${JSON.stringify(decision)}\n`);
    } catch {
      failOpen(input);
    }
  }
}
