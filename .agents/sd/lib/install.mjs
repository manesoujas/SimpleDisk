// sd install / sd update: copy the kit into a project, tracking hashes so updates never clobber local edits.
import { existsSync, readFileSync, copyFileSync, mkdirSync, cpSync, renameSync, readdirSync, statSync, rmdirSync, writeFileSync } from 'node:fs';
import { join, relative, dirname, resolve, sep } from 'node:path';
import { createHash } from 'node:crypto';
import { homedir } from 'node:os';
import { KIT_ROOT, AGENT_DIR, VERSION, listFiles, readText, writeText, appendText, SdError, log } from './util.mjs';

const MANIFEST = join('.agents', '.sd-manifest.json');
const sha = (p) => createHash('sha256').update(readFileSync(p)).digest('hex');
const norm = (p) => p.split(sep).join('/');

/** Build the list of [sourceAbs, targetRel] pairs the kit installs. */
export function plan({ claude = false } = {}) {
  const pairs = [];
  for (const f of listFiles(AGENT_DIR, (p) => !p.endsWith('.sd-manifest.json'))) {
    pairs.push([f, norm(join('.agents', relative(AGENT_DIR, f)))]);
  }
  // The manual always lives at .agents/SENIORDEV.md (so projects can keep their own AGENTS.md).
  pairs.push([join(KIT_ROOT, 'AGENTS.md'), '.agents/SENIORDEV.md']);
  for (const f of ['AGENTS.md', 'GEMINI.md', ...(claude ? ['CLAUDE.md'] : [])]) {
    pairs.push([join(KIT_ROOT, f), f]);
  }
  if (claude) {
    const mirror = (from, to) => {
      const base = join(AGENT_DIR, from);
      for (const f of listFiles(base)) pairs.push([f, norm(join(to, relative(base, f)))]);
    };
    mirror('skills', '.claude/skills');
    mirror('workflows', '.claude/commands');
    mirror('agents', '.claude/agents');
  }
  return pairs;
}

/**
 * Sync kit files into target.
 * - missing            -> write
 * - unchanged locally  -> overwrite with the new kit version (update)
 * - edited locally / pre-existing user file -> keep it, write <file>.sd-new next to it
 * - --force            -> overwrite everything
 */
export function sync(target, { claude = false, force = false, dryRun = false } = {}) {
  target = resolve(target);
  if (!existsSync(target)) throw new SdError(`Target does not exist: ${target}`);
  if (resolve(target) === resolve(KIT_ROOT)) throw new SdError('Target is the kit itself.');
  const migrated = dryRun ? null : migrateLegacy(target);
  const manifestPath = join(target, MANIFEST);
  const old = existsSync(manifestPath) ? JSON.parse(readFileSync(manifestPath, 'utf8')) : { files: {} };
  claude = claude || !!old.claude; // an update keeps the Claude mirror if it was installed before
  const files = {};
  const report = { written: [], updated: [], unchanged: [], conflicts: [], kept: [], migrated };

  for (const [src, rel] of plan({ claude })) {
    const dest = join(target, rel);
    const srcHash = sha(src);
    if (!existsSync(dest)) {
      if (!dryRun) { mkdirSync(dirname(dest), { recursive: true }); copyFileSync(src, dest); }
      report.written.push(rel); files[rel] = srcHash; continue;
    }
    const destHash = sha(dest);
    if (destHash === srcHash) { report.unchanged.push(rel); files[rel] = srcHash; continue; }
    if (force || old.files[rel] === destHash) {
      if (!dryRun) copyFileSync(src, dest);
      report.updated.push(rel); files[rel] = srcHash; continue;
    }
    // The project's own AGENTS.md / GEMINI.md / CLAUDE.md: leave it alone (the manual is in .agents/SENIORDEV.md).
    if (ENTRY_FILES.has(rel) && !old.files[rel]) { report.kept.push(rel); continue; }
    // Locally modified or user-owned: never clobber.
    if (!dryRun) copyFileSync(src, `${dest}.sd-new`);
    report.conflicts.push(rel);
    if (old.files[rel]) files[rel] = old.files[rel]; // keep tracking the last pristine hash
  }

  // Engineering notebook: created once, never overwritten.
  const nb = join(target, '.notebook');
  report.notebook = existsSync(nb) ? 'kept' : 'created';
  if (!existsSync(nb) && !dryRun) cpSync(join(AGENT_DIR, 'templates', 'notebook'), nb, { recursive: true });

  if (!dryRun) writeText(manifestPath, JSON.stringify({ version: VERSION, claude, files }, null, 2) + '\n');
  return report;
}

export function printReport(r, label) {
  if (r.migrated) log(`migrated: ${r.migrated.moved} file(s) moved from .agent/ to .agents/ (Antigravity reads .agents/)${r.migrated.left ? `; ${r.migrated.left} left in .agent/ because .agents/ already had a file with that name` : ''}`);
  log(`${label}: ${r.written.length} new, ${r.updated.length} updated, ${r.unchanged.length} unchanged, ${r.conflicts.length} conflicts; .notebook ${r.notebook}`);
  for (const k of r.kept || []) log(`  kept      ${k}  (your own file; the SeniorDev manual is at .agents/SENIORDEV.md)`);
  for (const c of r.conflicts) log(`  conflict  ${c}  (kept yours; new version saved as ${c}.sd-new: merge by hand)`);
}

const ENTRY_FILES = new Set(['AGENTS.md', 'GEMINI.md', 'CLAUDE.md']);

/**
 * Installs made before v3.1 used .agent/ (singular). Antigravity reads .agents/, so move them over:
 * every file (edited or not) moves; manifest keys are renamed; hooks/CI that call .agent/sd are fixed.
 */
export function migrateLegacy(target) {
  const legacy = join(target, '.agent');
  if (!existsSync(join(legacy, '.sd-manifest.json'))) return null;
  let moved = 0, left = 0;
  for (const f of listFiles(legacy)) {
    const rel = relative(legacy, f);
    const dest = join(target, '.agents', rel);
    if (existsSync(dest)) { left++; continue; }
    mkdirSync(dirname(dest), { recursive: true });
    renameSync(f, dest);
    moved++;
  }
  // Manifest: ".agent/x" → ".agents/x"
  const mp = join(target, '.agents', '.sd-manifest.json');
  if (existsSync(mp)) {
    const m = JSON.parse(readFileSync(mp, 'utf8'));
    m.files = Object.fromEntries(Object.entries(m.files || {}).map(([k, v]) => [k.replace(/^\.agent\//, '.agents/'), v]));
    writeText(mp, JSON.stringify(m, null, 2) + '\n');
  }
  // Remove now-empty legacy folders (deepest first).
  const dirs = [];
  (function walk(d) { for (const n of readdirSync(d)) { const p = join(d, n); if (statSync(p).isDirectory()) { walk(p); dirs.push(p); } } })(legacy);
  for (const d of [...dirs, legacy]) { try { if (!readdirSync(d).length) rmdirSync(d); } catch { /* keep */ } }
  // Hooks and CI that SeniorDev generated still point at .agent/sd/sd.mjs
  for (const rel of ['.git/hooks/pre-commit', '.github/workflows/seniordev.yml', '.claude/settings.json']) {
    const p = join(target, rel);
    if (!existsSync(p)) continue;
    const t = readFileSync(p, 'utf8');
    if (/seniordev|SeniorDev|\.agent\/sd\/sd\.mjs/.test(t) && t.includes('.agent/sd/sd.mjs')) writeFileSync(p, t.split('.agent/sd/sd.mjs').join('.agents/sd/sd.mjs'));
  }
  return { moved, left };
}

const GEMINI_MARKER = '<!-- seniordev -->';
const GEMINI_BLOCK = `
${GEMINI_MARKER}
## SeniorDev
Work as a staff-level engineer. In any workspace with \`.agents/rules/\` or \`AGENTS.md\`, follow them.
Always: read the code before changing it; no completion claims without fresh test evidence; root-cause
bugs before fixing; keep the \`.notebook/\` engineering notebook (STATE, TEST-LOG, BUGS, DECISIONS,
LEARNINGS, sessions/) up to date as you work. Load the matching skill from ~/.agents/skills before
domain work. If \`.agents/sd/sd.mjs\` exists, use it: \`node .agents/sd/sd.mjs test -- <cmd>\` to run and log tests.
Lessons that would help other projects (framework/tool/general practice) also go to shared memory:
\`node .agents/sd/sd.mjs learn "Always X because Y" --global\`. Shared lessons live in ~/.seniordev/LEARNINGS.md.
<!-- /seniordev -->
`;

/** Install skills globally for Antigravity (~/.agents/skills) and add a GEMINI.md block. */
export function installGlobal({ home = homedir(), dryRun = false } = {}) {
  const skillsSrc = join(AGENT_DIR, 'skills');
  const skillsDst = join(home, '.agents', 'skills');
  const report = { written: [], updated: [], unchanged: [], conflicts: [], notebook: 'n/a' };
  for (const f of listFiles(skillsSrc)) {
    const rel = norm(relative(skillsSrc, f));
    const dest = join(skillsDst, rel);
    if (!existsSync(dest)) { if (!dryRun) { mkdirSync(dirname(dest), { recursive: true }); copyFileSync(f, dest); } report.written.push(rel); }
    else if (sha(dest) === sha(f)) report.unchanged.push(rel);
    else { if (!dryRun) copyFileSync(f, `${dest}.sd-new`); report.conflicts.push(rel); }
  }
  const gm = join(home, '.gemini', 'GEMINI.md');
  const text = readText(gm);
  if (text.includes(GEMINI_MARKER)) {
    const start = text.indexOf(GEMINI_MARKER);
    const endTag = '<!-- /seniordev -->';
    const end = text.indexOf(endTag, start);
    if (end > -1 && !dryRun) writeText(gm, text.slice(0, start) + GEMINI_BLOCK.trimStart() + text.slice(end + endTag.length + 1));
    report.gemini = 'refreshed';
  } else {
    if (!dryRun) appendText(gm, GEMINI_BLOCK);
    report.gemini = 'appended';
  }
  return report;
}
