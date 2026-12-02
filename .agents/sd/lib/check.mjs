// sd check: verify the engineering notebook is honest and current. Used by git hooks, CI and the Stop hook.
import { existsSync } from 'node:fs';
import { join } from 'node:path';
import { notebookDir, readText, readTestRows, git, today, listFiles } from './util.mjs';

const SECRET_PATTERNS = [
  [/AKIA[0-9A-Z]{16}/, 'AWS access key'],
  [/\bsk-(?:live|proj|ant)?[-_A-Za-z0-9]{20,}/, 'API secret key (sk-...)'],
  [/\bgh[pousr]_[A-Za-z0-9]{30,}/, 'GitHub token'],
  [/\bxox[abposr]-[A-Za-z0-9-]{10,}/, 'Slack token'],
  [/-----BEGIN (?:RSA |EC |OPENSSH )?PRIVATE KEY-----/, 'private key'],
  [/\bAIza[0-9A-Za-z_-]{35}\b/, 'Google API key'],
];
const CORE = ['STATE.md', 'TEST-LOG.md', 'BUGS.md', 'DECISIONS.md', 'LEARNINGS.md', 'PROJECT.md'];

/** Return files changed in the working tree (or staged), or null when not a git repo. */
function changedFiles(root, staged) {
  const out = staged ? git(root, ['diff', '--cached', '--name-only']) : git(root, ['status', '--porcelain', '-uall']);
  if (out === null) return null;
  return out.split(/\r?\n/).filter(Boolean).map((l) => (staged ? l : l.slice(3)).trim().replace(/^"|"$/g, ''));
}

/** Parse BUGS.md into entries (ignores HTML comments). */
export function parseBugs(text) {
  const clean = text.replace(/<!--[\s\S]*?-->/g, '');
  const bugs = [];
  for (const block of clean.split(/^(?=###\s+BUG-\d+)/m)) {
    const head = block.match(/^###\s+(BUG-\d+):?\s*(.*)/);
    if (!head) continue;
    // [ \t]* (not \s*) so an empty field never swallows the next line.
    const field = (name) => (block.match(new RegExp(`\\*\\*${name}:\\*\\*[ \\t]*([^\\r\\n]*)`, 'i'))?.[1] ?? '').trim();
    bugs.push({ id: head[1], title: head[2].trim(), status: field('Status').toLowerCase(), cause: field('Root cause'), test: field('Regression test') });
  }
  return bugs;
}

export function check(root, { staged = false, strict = false, since = null } = {}) {
  const errors = [];
  const warnings = [];
  const info = [];
  const nb = notebookDir(root);
  if (!existsSync(nb)) return { errors: ['No .notebook/ found. Run: node .agents/sd/sd.mjs init'], warnings, info };

  for (const f of CORE) if (!existsSync(join(nb, f))) errors.push(`.notebook/${f} is missing`);

  // 1. Code changed without the notebook being touched
  const changed = changedFiles(root, staged, since);
  if (changed) {
    const code = changed.filter((f) => !f.startsWith('.notebook/') && !f.startsWith('.agents/') && !f.startsWith('.claude/') && !/\.(md|txt)$/i.test(f));
    const notes = changed.filter((f) => f.startsWith('.notebook/'));
    if (code.length && !notes.length) {
      (strict || staged || since ? errors : warnings).push(`${code.length} code file(s) changed but .notebook/ was not updated (STATE.md / session log). Run /note.`);
    }
    // 2. Code changed but no verification today
    if (code.length && !since) { // CI checks the PR diff; "today" only makes sense locally
      const rows = readTestRows(root);
      if (!rows.some((r) => r.date === today())) {
        (strict ? errors : warnings).push('Code changed but TEST-LOG.md has no run dated today. Run: node .agents/sd/sd.mjs test -- <test command>');
      }
    }
    info.push(`changed files: ${changed.length} (${code.length} code)`);
  } else info.push('not a git repository: change checks skipped');

  // 3. Fixed bugs must name a root cause and a regression test
  const bugs = parseBugs(readText(join(nb, 'BUGS.md')));
  for (const b of bugs) {
    if (b.status.startsWith('fixed')) {
      if (!b.cause) errors.push(`${b.id} is marked fixed but has no Root cause`);
      if (!b.test || /^(none|n\/a|-)$/i.test(b.test)) errors.push(`${b.id} is marked fixed but has no Regression test`);
    }
  }
  const open = bugs.filter((b) => b.status.startsWith('open'));
  if (open.length) info.push(`open bugs: ${open.map((b) => b.id).join(', ')}`);

  // 4. Secrets must never be in the notebook
  for (const f of listFiles(nb, (p) => /\.(md|log|json|txt)$/i.test(p))) {
    const t = readText(f);
    for (const [re, what] of SECRET_PATTERNS) if (re.test(t)) errors.push(`possible ${what} in ${f.slice(root.length + 1)}`);
  }

  // 5. Staleness and template placeholders
  const state = readText(join(nb, 'STATE.md'));
  const m = state.match(/updated\s+(\d{4}-\d{2}-\d{2})/i);
  if (!m) warnings.push('STATE.md has no "updated YYYY-MM-DD" date in its title');
  else {
    const age = (Date.now() - Date.parse(m[1])) / 86400000;
    if (age > 7) warnings.push(`STATE.md was last updated ${m[1]} (${Math.floor(age)} days ago)`);
  }
  if (readText(join(nb, 'PROJECT.md')).includes('# Project: <name>')) warnings.push('PROJECT.md is still the template. Run /onboard or: node .agents/sd/sd.mjs detect --write');

  const fails = readTestRows(root).filter((r) => r.date === today() && /❌/.test(r.result));
  if (fails.length) info.push(`failed runs today: ${fails.length} (latest: ${fails.at(-1).scope})`);

  return { errors, warnings, info };
}
