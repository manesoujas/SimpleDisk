// sd search / sd context: BM25 search over the notebook, and a compact context summary for session start.
import { join, relative, sep } from 'node:path';
import { notebookDir, listFiles, readText, readTestRows } from './util.mjs';
import { parseBugs } from './check.mjs';
import { readShared, relevantShared } from './shared.mjs';

const tokenize = (s) => (s.toLowerCase().match(/[a-z0-9_]+/g) || []).filter((t) => t.length > 1);

/** Split notebook files into searchable chunks: one per heading section or table row. */
export function chunks(root) {
  const nb = notebookDir(root);
  const out = [];
  for (const file of listFiles(nb, (p) => p.endsWith('.md') && !p.includes(`${sep}runs${sep}`))) {
    const rel = relative(root, file).split(sep).join('/');
    const lines = readText(file).replace(/<!--[\s\S]*?-->/g, (m) => m.replace(/[^\n]/g, '')).split(/\r?\n/);
    let cur = null;
    const flush = () => { if (cur && cur.text.trim()) out.push(cur); cur = null; };
    lines.forEach((line, i) => {
      if (/^\|\s*\d{4}-\d{2}-\d{2}/.test(line)) { flush(); out.push({ file: rel, line: i + 1, title: line.slice(0, 120), text: line }); return; }
      if (/^#{2,3}\s/.test(line)) { flush(); cur = { file: rel, line: i + 1, title: line.replace(/^#+\s*/, ''), text: line + '\n' }; return; }
      if (/^-\s+\S/.test(line) && rel.endsWith('LEARNINGS.md')) { flush(); out.push({ file: rel, line: i + 1, title: line.slice(2, 122), text: line }); return; }
      if (cur) cur.text += line + '\n';
    });
    flush();
  }
  // Shared memory: lessons from all projects on this PC
  for (const l of readShared()) {
    out.push({ file: '~/.seniordev/LEARNINGS.md', line: 0, title: `[shared from ${l.project}] ${l.text}`.slice(0, 140), text: `${l.text} ${l.tags.join(' ')}` });
  }
  return out;
}

export function search(root, query, limit = 8) {
  const docs = chunks(root).map((c) => ({ ...c, toks: tokenize(c.text) }));
  const q = [...new Set(tokenize(query))];
  if (!q.length || !docs.length) return [];
  const N = docs.length;
  const avg = docs.reduce((a, d) => a + d.toks.length, 0) / N;
  const df = Object.fromEntries(q.map((t) => [t, docs.filter((d) => d.toks.includes(t)).length]));
  const k1 = 1.4, b = 0.75;
  return docs
    .map((d) => {
      let score = 0;
      for (const t of q) {
        const tf = d.toks.filter((x) => x === t).length;
        if (!tf) continue;
        const idf = Math.log(1 + (N - df[t] + 0.5) / (df[t] + 0.5));
        score += idf * ((tf * (k1 + 1)) / (tf + k1 * (1 - b + (b * d.toks.length) / avg)));
      }
      return { ...d, score };
    })
    .filter((d) => d.score > 0)
    .sort((a, b2) => b2.score - a.score)
    .slice(0, limit)
    .map(({ toks, ...rest }) => rest);
}

/** Compact, token-cheap summary for SessionStart hooks and /start. */
export function context(root) {
  const nb = notebookDir(root);
  const state = readText(join(nb, 'STATE.md')).replace(/<[^>]+>/g, '').replace(/\n{3,}/g, '\n\n').trim();
  const bugs = parseBugs(readText(join(nb, 'BUGS.md'))).filter((b) => b.status.startsWith('open'));
  const rows = readTestRows(root).slice(-3);
  const learnings = readText(join(nb, 'LEARNINGS.md')).split(/\r?\n/).filter((l) => /^-\s+\S/.test(l)).slice(-8);
  const parts = ['## SeniorDev notebook context', state.split(/\r?\n/).slice(0, 40).join('\n')];
  if (bugs.length) parts.push(`### Open bugs\n${bugs.map((b) => `- ${b.id}: ${b.title}`).join('\n')}`);
  if (rows.length) parts.push(`### Last test runs\n${rows.map((r) => `- ${r.date} ${r.scope}: ${r.result} (${r.evidence})`).join('\n')}`);
  if (learnings.length) parts.push(`### Recent learnings\n${learnings.join('\n')}`);
  const shared = relevantShared(root).filter((l) => !learnings.some((x) => x.includes(l.text)));
  if (shared.length) parts.push(`### Shared lessons from your other projects\n${shared.map((l) => `- ${l.text} (from ${l.project})`).join('\n')}`);
  parts.push('Follow AGENTS.md. Log test runs with: node .agents/sd/sd.mjs test -- <cmd>');
  return parts.join('\n\n');
}
