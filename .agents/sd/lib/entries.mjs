// sd bug / adr / learn / log / state: write correctly formatted, correctly numbered notebook entries.
import { join } from 'node:path';
import { ensureNotebook, readText, writeText, appendText, nextId, today, nowHM, SdError, maskComments } from './util.mjs';
import { addShared } from './shared.mjs';

const v = (x, d = '') => (x === true || x === undefined ? d : String(x));

export function addBug(root, title, f) {
  const nb = ensureNotebook(root);
  const p = join(nb, 'BUGS.md');
  const text = readText(p, '# Bugs\n');
  if (f.id) return updateBug(p, text, f);
  if (!title) throw new SdError('Usage: sd bug "<symptom>" [--reproduce ..] [--cause ..] [--fix ..] [--test ..] [--status open]');
  const id = nextId(text, 'BUG');
  const entry = `
### ${id}: ${title}
- **Found:** ${today()}, by ${v(f.found, 'agent')}
- **Reproduce:** ${v(f.reproduce)}
- **Root cause:** ${v(f.cause)}
- **Fix:** ${v(f.fix)}
- **Regression test:** ${v(f.test)}
- **Status:** ${v(f.status, 'open')}
`;
  appendText(p, entry);
  return id;
}

function updateBug(p, text, f) {
  const id = f.id.toUpperCase();
  const masked = maskComments(text); // never edit the commented-out template example
  const start = masked.search(new RegExp(`^###\\s+${id}\\b`, 'm'));
  if (start < 0) throw new SdError(`${id} not found in BUGS.md`);
  const nextHead = masked.slice(start + 1).search(/^###\s/m);
  const end = nextHead < 0 ? text.length : start + 1 + nextHead;
  let block = text.slice(start, end);
  const set = (label, val) => {
    if (val === undefined || val === true) return;
    const re = new RegExp(`(\\*\\*${label}:\\*\\*)[^\\n]*`);
    block = re.test(block) ? block.replace(re, `$1 ${val}`) : block.replace(/\n*$/, `\n- **${label}:** ${val}\n`);
  };
  set('Reproduce', f.reproduce); set('Root cause', f.cause); set('Fix', f.fix);
  set('Regression test', f.test); set('Status', f.status);
  writeText(p, text.slice(0, start) + block + text.slice(end));
  return id;
}

export function addAdr(root, title, f) {
  if (!title) throw new SdError('Usage: sd adr "<title>" --context .. --decision .. --alternatives .. --consequences ..');
  const p = join(ensureNotebook(root), 'DECISIONS.md');
  const id = nextId(readText(p, '# Decisions (ADR Log)\n'), 'ADR');
  appendText(p, `
### ${id}: ${title} (${today()})
- **Context:** ${v(f.context)}
- **Decision:** ${v(f.decision)}
- **Alternatives:** ${v(f.alternatives)}
- **Consequences:** ${v(f.consequences)}
`);
  return id;
}

export function addLearning(root, rule, f) {
  if (!rule) throw new SdError('Usage: sd learn "Always X because Y" [--section Codebase|Tooling|Process] [--source BUG-007]');
  const p = join(ensureNotebook(root), 'LEARNINGS.md');
  let text = readText(p, '# Learnings\n');
  const section = v(f.section, 'Codebase');
  const line = `- ${rule}${f.source && f.source !== true ? ` (${f.source})` : ''} [${today()}]`;
  const head = new RegExp(`^##\\s+${section}\\s*$`, 'mi');
  const m = head.exec(text);
  if (!m) text = `${text.replace(/\n*$/, '\n')}\n## ${section}\n${line}\n`;
  else {
    const after = m.index + m[0].length;
    const nextSec = text.slice(after).search(/^##\s/m);
    const end = nextSec < 0 ? text.length : after + nextSec;
    const body = text.slice(after, end).replace(/^-\s*$/m, '').replace(/\n+$/, '');
    text = `${text.slice(0, after)}${body}\n${line}\n${nextSec < 0 ? '' : '\n'}${text.slice(end)}`;
  }
  writeText(p, text);
  if (f.global && f.global !== 'false') {
    const r = addShared(root, rule, { tags: f.tags });
    return `${line}\n${r.added ? `shared: ${r.line}` : 'shared memory already has this lesson'}`;
  }
  return line;
}

export function addLog(root, title, f) {
  if (!title) throw new SdError('Usage: sd log "<title>" --intent .. --actions .. --result .. --next ..');
  const p = join(ensureNotebook(root), 'sessions', `${today()}.md`);
  const head = readText(p) ? '' : `# Session ${today()}\n`;
  appendText(p, `${head}
## ${nowHM()} — ${title}
**Intent:** ${v(f.intent)}
**Actions:** ${v(f.actions)}
**Result:** ${v(f.result)}
**Next:** ${v(f.next)}
`);
  return p;
}

/** Stamp STATE.md's title with the current date/time (agents edit the body; this keeps the date honest). */
export function touchState(root) {
  const p = join(ensureNotebook(root), 'STATE.md');
  const text = readText(p, '# State\n');
  const stamp = `# State — updated ${today()} ${nowHM()}`;
  writeText(p, /^# State.*$/m.test(text) ? text.replace(/^# State.*$/m, stamp) : `${stamp}\n\n${text}`);
}
