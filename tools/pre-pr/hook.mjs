// Secret guard for Claude Code (.claude/settings.json) and Cursor/Grok Build
// (.cursor/hooks.json). Reads one JSON object from stdin and prints a JSON decision.
// The command is `node tools/pre-pr/hook.mjs` with no shell operators, so PowerShell,
// Git Bash, and sh can all start it.
//
// A clean Cursor permission event prints {"permission":"allow"} because those hooks
// block when stdout is not valid JSON. On any thrown error the hook fails open, so a
// bug here does not freeze the editor. The strict pre-PR command is check.mjs.
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { forbiddenFileReason, readTextFile, scanStagedFiles, scanText, shouldSkipPath } from './secrets.mjs';

const TEXT_KEYS = ['content', 'contents', 'new_string', 'new_text', 'text'];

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
  const tool = input?.tool_input;
  if (tool && typeof tool === 'object') {
    push(tool.file_path);
    push(tool.filePath);
    push(tool.path);
  }
  return found;
}

function stringsToScan(input) {
  const chunks = [];
  const command = commandOf(input);
  if (command) chunks.push(command);
  const tool = input?.tool_input;
  if (tool && typeof tool === 'object') {
    for (const key of TEXT_KEYS) {
      if (typeof tool[key] === 'string') chunks.push(tool[key]);
    }
  }
  if (Array.isArray(input?.edits)) {
    for (const edit of input.edits) {
      if (edit && typeof edit.new_string === 'string') chunks.push(edit.new_string);
    }
  }
  return chunks;
}

/** `git commit` but not `git commit-tree`. */
export function isGitCommit(command) {
  return /(?:^|&&|\|\||;|\n)\s*git\s+commit(?![\w-])/.test(command);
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

export function collectFindings(input, readFile) {
  const findings = [];
  for (const filePath of filePathsOf(input)) {
    const named = forbiddenFileReason(filePath);
    if (named) findings.push({ ...named, file: filePath });
    if (shouldSkipPath(filePath)) continue;
    const text = readFile(filePath);
    if (typeof text === 'string') {
      for (const finding of scanText(text)) findings.push({ ...finding, file: filePath });
    }
  }
  for (const chunk of stringsToScan(input)) {
    for (const finding of scanText(chunk)) findings.push(finding);
  }
  for (const token of commandOf(input).split(/[\s"'`;&|()<>]+/)) {
    if (!token) continue;
    const named = forbiddenFileReason(token);
    if (named) findings.push(named);
  }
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
 */
export function decide(input, deps = {}) {
  const event = String(input?.hook_event_name ?? input?.hookEventName ?? '');
  const kind = classify(event, input);
  const readFile = deps.readFile ?? (() => null);
  const findings = collectFindings(input, readFile);

  const command = commandOf(input);
  if (command && isGitCommit(command)) {
    const cwd = typeof input?.cwd === 'string' && input.cwd.length > 0 ? input.cwd : process.cwd();
    try {
      const scan = deps.scanStaged ?? ((dir) => scanStagedFiles(dir));
      findings.push(...scan(cwd));
    } catch {
      // Fail open. check.mjs is the strict gate.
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

function failOpen(input) {
  const event = String(input?.hook_event_name ?? input?.hookEventName ?? '');
  if (classify(event, input) === 'cursor-permission') {
    process.stdout.write(`${JSON.stringify({ permission: 'allow' })}\n`);
  }
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const text = await readStdin();
  if (text.trim()) {
    let input = null;
    try {
      input = JSON.parse(text);
      const decision = decide(input, { readFile: readTextFile });
      if (decision) process.stdout.write(`${JSON.stringify(decision)}\n`);
    } catch {
      if (input) failOpen(input);
    }
  }
}
