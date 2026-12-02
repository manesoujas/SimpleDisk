// Shared memory: lessons that apply beyond one project, stored once on this PC and read by every project.
// Location: ~/.seniordev/LEARNINGS.md (override with SENIORDEV_HOME). Plain markdown: readable, editable, deletable.
//
// Line format:
//   - Always X because Y [tags: nextjs, prisma] (from tuition-manager, 2026-12-01)
import { join, basename } from 'node:path';
import { homedir } from 'node:os';
import { readText, writeText, appendText, today, SdError, notebookDir } from './util.mjs';
import { detect } from './detect.mjs';

export const sharedHome = () => process.env.SENIORDEV_HOME || join(homedir(), '.seniordev');
export const sharedFile = () => join(sharedHome(), 'LEARNINGS.md');

const HEADER = `# Shared Learnings (all projects)

> Lessons that apply beyond one project. SeniorDev adds them with \`sd learn "..." --global\` or
> \`sd share "<text>"\`, and every project's \`/start\` shows the ones that match its stack.
> This file stays on this PC. Edit or delete lines freely.

`;
const LINE = /^-\s+(.*?)\s+\[tags:\s*([^\]]*)\]\s+\(from\s+([^,]+),\s*(\d{4}-\d{2}-\d{2})\)\s*$/;
const SECRET = /AKIA[0-9A-Z]{16}|\bsk-[-_A-Za-z0-9]{20,}|\bgh[pousr]_[A-Za-z0-9]{30,}|-----BEGIN [A-Z ]*PRIVATE KEY-----|\bAIza[0-9A-Za-z_-]{35}\b/;

/** Normalise framework/stack names into short tags: "Next.js 14.2" → "nextjs", "Node.js (npm)" → "nodejs". */
export const toTag = (s) => String(s).toLowerCase().replace(/\(.*?\)/g, '').replace(/\s+[\d.^~x*-]+.*$/, '').replace(/[^a-z0-9+#]/g, '');

/** Tags describing a project's stack (from manifests). */
export function projectTags(root) {
  try {
    const d = detect(root);
    return [...new Set([...d.stacks, ...d.frameworks].map(toTag).filter(Boolean))];
  } catch { return []; }
}

/** Project label: PROJECT.md title, else the manifest name (package.json etc.), else the folder name. */
export function projectName(root) {
  const m = readText(join(notebookDir(root), 'PROJECT.md')).match(/^# Project:\s*(.+)$/m);
  let name = m && !m[1].includes('<name>') ? m[1] : null;
  if (!name) { try { name = detect(root).name; } catch { /* no manifest */ } }
  return (name || basename(root)).trim().replace(/[,()]/g, '');
}

export function readShared() {
  return readText(sharedFile()).split(/\r?\n/).map((l) => {
    const m = l.match(LINE);
    return m ? { text: m[1].trim(), tags: m[2].split(',').map((t) => t.trim()).filter(Boolean), project: m[3].trim(), date: m[4] } : null;
  }).filter(Boolean);
}

const norm = (s) => s.toLowerCase().replace(/[^a-z0-9]+/g, ' ').trim();

/** Add a lesson to shared memory. Returns { added, line } (added=false when it is already there). */
export function addShared(root, text, { tags } = {}) {
  text = String(text || '').replace(/\s*\[\d{4}-\d{2}-\d{2}\]\s*$/, '').trim();
  if (!text) throw new SdError('Nothing to share: give the lesson text.');
  if (SECRET.test(text)) throw new SdError('Refusing to share: the lesson looks like it contains a secret.');
  if (readShared().some((l) => norm(l.text) === norm(text))) return { added: false, line: text };
  const tagList = tags && tags !== true ? String(tags).split(',').map(toTag).filter(Boolean) : projectTags(root);
  const line = `- ${text} [tags: ${(tagList.length ? tagList : ['general']).join(', ')}] (from ${projectName(root)}, ${today()})`;
  if (!readText(sharedFile())) writeText(sharedFile(), HEADER);
  appendText(sharedFile(), `${line}\n`);
  return { added: true, line };
}

/** Promote existing project learnings that contain `match` into shared memory. */
export function shareFromProject(root, match, opts = {}) {
  if (!match) throw new SdError('Usage: sd share "<words from a LEARNINGS.md line>" [--tags a,b]  (or --all)');
  const lines = readText(join(notebookDir(root), 'LEARNINGS.md')).split(/\r?\n/)
    .filter((l) => /^-\s+\S/.test(l)).map((l) => l.replace(/^-\s+/, ''));
  const picked = match === true ? lines : lines.filter((l) => l.toLowerCase().includes(String(match).toLowerCase()));
  if (!picked.length) throw new SdError(`No line in LEARNINGS.md matches "${match}"`);
  return picked.map((l) => addShared(root, l, opts));
}

/** Shared lessons relevant to this project: matching stack tags or "general", best matches first. */
export function relevantShared(root, limit = 10) {
  const mine = new Set(projectTags(root));
  const here = projectName(root);
  return readShared()
    .map((l) => ({ ...l, overlap: l.tags.filter((t) => mine.has(t)).length, general: l.tags.includes('general') }))
    .filter((l) => l.overlap > 0 || l.general || l.project === here)
    .sort((a, b) => b.overlap - a.overlap || b.date.localeCompare(a.date))
    .slice(0, limit);
}
