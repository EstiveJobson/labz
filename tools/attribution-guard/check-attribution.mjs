// Fails when a commit (its author, committer or message) or the pull request title or body
// carries a Co-authored-by style trailer or an AI tool attribution (CLAUDE.md, plan rule G10).
// Plain mentions of a file or product, such as "update CLAUDE.md" or "Grok explains results",
// are not attributions and pass.
//
// Usage (CI): node check-attribution.mjs --range <base>..<head>
//   The pull request title and body, when there is one, are read from the PR_TITLE and PR_BODY
//   environment variables. They are never interpolated into a shell command.
//   A pull request tool may append a footer after CURSOR_AGENT_PR_BODY_END. That footer is not
//   the author's text, so the body check stops at the marker. A host link before the marker
//   still fails. A body with no marker is checked in full.
import { execFileSync } from 'node:child_process';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const TOOLS = String.raw`(?:claude|anthropic|cursor|chatgpt|openai|copilot|codex|gemini|devin|an?\s+ai\b|ai\s+(?:assistant|agent|tool|model))`;
// pt-BR wording adds "IA" (inteligência artificial) to the tool list.
const TOOLS_PT = String.raw`(?:${TOOLS}|(?:uma?\s+)?ia\b|intelig[êe]ncia\s+artificial)`;
const ASSISTED_TOOLS = String.raw`(?:claude|anthropic|cursor|chatgpt|openai|copilot|codex|gemini|devin|ai|llm)`;

export const RULES = [
  { name: 'Co-authored-by trailer', pattern: /^\s*co-authored-by\s*:/im },
  { name: 'Co-developed-by trailer', pattern: /^\s*co-developed-by\s*:/im },
  { name: 'Assisted-by trailer', pattern: /^\s*assisted-by\s*:/im },
  // Any "<Word>-by:" or "<Word>-with:" trailer that names a tool (PR15-P3-7).
  { name: 'Tool trailer', pattern: new RegExp(String.raw`^\s*[\w-]+-(?:by|with)\s*:.*${TOOLS}`, 'im') },
  {
    name: 'AI tool attribution',
    pattern: new RegExp(
      String.raw`\b(?:generated|written|created|authored|coded|built|made|assisted|produced|drafted)\s+(?:with|by|using|via)\s+(?:the\s+help\s+of\s+)?\[?${TOOLS}`,
      'i',
    ),
  },
  {
    name: 'AI-assisted attribution',
    pattern: new RegExp(String.raw`\b${ASSISTED_TOOLS}[\s-]assisted\b`, 'i'),
  },
  {
    name: 'AI-generated attribution',
    pattern: new RegExp(String.raw`\b${ASSISTED_TOOLS}[\s-]generated\b`, 'i'),
  },
  {
    name: 'AI assistance attribution',
    pattern: new RegExp(String.raw`\bwith\s+(?:the\s+)?(?:assistance|help)\s+(?:of|from)\s+(?:the\s+)?\[?${TOOLS}`, 'i'),
  },
  {
    name: 'pt-BR AI attribution',
    pattern: new RegExp(
      String.raw`(?<![\p{L}])(?:gerad|escrit|criad|feit|desenvolvid|assistid|produzid)[oa]s?\s+(?:com|por|pelo|pela)\s+(?:o\s+|a\s+)?(?:(?:aux[íi]lio|ajuda)\s+d[oa]s?\s+)?\[?${TOOLS_PT}`,
      'iu',
    ),
  },
  { name: 'Anthropic noreply address', pattern: /noreply@anthropic\.com/i },
  { name: 'Claude Code link', pattern: /claude\.(?:ai|com)\/(?:code|claude-code)/i },
  { name: 'Cursor attribution', pattern: /\bcursor(?:agent)?@|\bcursor\.(?:com|sh)\b/i },
  { name: 'Robot emoji attribution', pattern: /\u{1F916}/u },
];

// Extra rules for a commit's author or committer ("Name <email>"). An AI tool must never be
// recorded as the author or committer of a commit.
export const IDENTITY_RULES = [
  {
    name: 'AI tool identity',
    pattern: /^\s*(?:claude(?:\s+code)?|cursor(?:\s+agent)?|(?:github\s+)?copilot|chatgpt|openai\s+codex|codex|devin(?:-ai)?|gemini)\b/i,
  },
  { name: 'AI tool email', pattern: /@(?:anthropic\.com|cursor\.(?:com|sh)|openai\.com)>?\s*$/i },
];

/** Returns the names of the rules the text breaks. */
export function findAttribution(text) {
  return RULES.filter((rule) => rule.pattern.test(text ?? '')).map((rule) => rule.name);
}

/** Returns the names of the rules an author or committer identity ("Name <email>") breaks. */
export function findIdentityAttribution(identity) {
  const text = identity ?? '';
  const names = [...RULES, ...IDENTITY_RULES].filter((rule) => rule.pattern.test(text)).map((rule) => rule.name);
  return [...new Set(names)];
}

/** Reads the commits in a range with their author, committer and message. */
export function commitsInRange(range, cwd) {
  const output = execFileSync('git', ['log', '--format=%H%x00%an <%ae>%x00%cn <%ce>%x00%B%x1e', range], {
    encoding: 'utf8',
    cwd,
  });
  return output
    .split('\x1e')
    .map((entry) => entry.replace(/^\s+/, ''))
    .filter((entry) => entry.trim() !== '')
    .map((entry) => {
      const [sha, author, committer, ...body] = entry.split('\x00');
      return { sha, author, committer, message: body.join('\x00') };
    });
}

/** Checks every commit in the range. Returns one problem line per broken rule. */
export function checkCommits(range, cwd) {
  const problems = [];
  const commits = commitsInRange(range, cwd);
  for (const commit of commits) {
    const where = `commit ${commit.sha.slice(0, 12)}`;
    for (const rule of findIdentityAttribution(commit.author)) {
      problems.push(`${where} author: ${rule}`);
    }
    for (const rule of findIdentityAttribution(commit.committer)) {
      problems.push(`${where} committer: ${rule}`);
    }
    for (const rule of findAttribution(commit.message)) {
      problems.push(`${where} message: ${rule}`);
    }
  }
  return { count: commits.length, problems };
}

const PLATFORM_BODY_END = '<!-- CURSOR_AGENT_PR_BODY_END -->';

/** The author's pull request text. The tool footer after the end marker is left out. */
export function authorPullRequestBody(body) {
  if (typeof body !== 'string') return body;
  const end = body.indexOf(PLATFORM_BODY_END);
  if (end === -1) return body;
  return body.slice(0, end);
}

/** Checks the pull request title and body. Undefined parts are skipped. */
export function checkPullRequest({ title, body }) {
  const problems = [];
  if (title !== undefined) {
    for (const rule of findAttribution(title)) {
      problems.push(`pull request title: ${rule}`);
    }
  }
  if (body !== undefined) {
    for (const rule of findAttribution(authorPullRequestBody(body))) {
      problems.push(`pull request body: ${rule}`);
    }
  }
  return problems;
}

export function main(argv, env = process.env, cwd = undefined) {
  const rangeIndex = argv.indexOf('--range');
  const range = rangeIndex >= 0 ? argv[rangeIndex + 1] : undefined;
  const problems = [];

  if (range) {
    const result = checkCommits(range, cwd);
    problems.push(...result.problems);
    console.log(`Checked ${result.count} commit(s) in ${range}.`);
  }

  if (env.PR_TITLE !== undefined || env.PR_BODY !== undefined) {
    problems.push(...checkPullRequest({ title: env.PR_TITLE, body: env.PR_BODY }));
    console.log('Checked the pull request title and body.');
  }

  if (problems.length > 0) {
    console.error('Attribution found. Remove it (do not rewrite pushed history on main):');
    for (const problem of problems) {
      console.error(`- ${problem}`);
    }
    return 1;
  }

  console.log('No attribution found.');
  return 0;
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  process.exitCode = main(process.argv.slice(2));
}
