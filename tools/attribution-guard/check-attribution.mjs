// Fails when a commit message or the pull request body carries a Co-authored-by trailer or an
// AI tool attribution (CLAUDE.md, plan rule G10). Plain mentions of a file or product, such as
// "update CLAUDE.md" or "Grok explains results", are not attributions and pass.
//
// Usage (CI): node check-attribution.mjs --range <base>..<head>
//   The pull request body, when there is one, is read from the PR_BODY environment variable.
import { execFileSync } from 'node:child_process';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const TOOLS = String.raw`(?:claude|anthropic|cursor|chatgpt|openai|copilot|codex|gemini|devin|an?\s+ai\b|ai\s+(?:assistant|agent|tool|model))`;

export const RULES = [
  { name: 'Co-authored-by trailer', pattern: /^\s*co-authored-by\s*:/im },
  {
    name: 'AI tool attribution',
    pattern: new RegExp(
      String.raw`\b(?:generated|written|created|authored|coded|built|made|assisted|produced|drafted)\s+(?:with|by|using|via)\s+(?:the\s+help\s+of\s+)?\[?${TOOLS}`,
      'i',
    ),
  },
  { name: 'Anthropic noreply address', pattern: /noreply@anthropic\.com/i },
  { name: 'Claude Code link', pattern: /claude\.(?:ai|com)\/(?:code|claude-code)/i },
  { name: 'Cursor attribution', pattern: /\bcursor(?:agent)?@|\bcursor\.(?:com|sh)\b/i },
  { name: 'Robot emoji attribution', pattern: /\u{1F916}/u },
];

/** Returns the names of the rules the text breaks. */
export function findAttribution(text) {
  return RULES.filter((rule) => rule.pattern.test(text ?? '')).map((rule) => rule.name);
}

function commitsInRange(range) {
  const output = execFileSync('git', ['log', '--format=%H%x00%B%x1e', range], { encoding: 'utf8' });
  return output
    .split('\x1e')
    .map((entry) => entry.trim())
    .filter(Boolean)
    .map((entry) => {
      const [sha, ...body] = entry.split('\x00');
      return { sha, message: body.join('\x00') };
    });
}

function main(argv) {
  const rangeIndex = argv.indexOf('--range');
  const range = rangeIndex >= 0 ? argv[rangeIndex + 1] : undefined;
  const problems = [];

  if (range) {
    const commits = commitsInRange(range);
    for (const commit of commits) {
      for (const rule of findAttribution(commit.message)) {
        problems.push(`commit ${commit.sha.slice(0, 12)}: ${rule}`);
      }
    }
    console.log(`Checked ${commits.length} commit(s) in ${range}.`);
  }

  if (process.env.PR_BODY !== undefined) {
    for (const rule of findAttribution(process.env.PR_BODY)) {
      problems.push(`pull request body: ${rule}`);
    }
    console.log('Checked the pull request body.');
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
