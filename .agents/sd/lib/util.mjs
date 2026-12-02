// Shared helpers for the sd CLI. Zero dependencies.
import { existsSync, readFileSync, writeFileSync, mkdirSync, readdirSync, statSync, appendFileSync } from 'node:fs';
import { join, dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { execFileSync } from 'node:child_process';

export const SD_DIR = resolve(dirname(fileURLToPath(import.meta.url)), '..'); // .agents/sd
export const AGENT_DIR = resolve(SD_DIR, '..'); // .agent
export const KIT_ROOT = resolve(AGENT_DIR, '..'); // kit or project root that contains .agent
export const VERSION = readFileSync(join(AGENT_DIR, 'VERSION'), 'utf8').trim();

/** Parse argv into { _: positional[], flags: {name: value|true}, rest: string[] (after --) }. */
export function parseArgs(argv) {
  const out = { _: [], flags: {}, rest: [] };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a === '--') { out.rest = argv.slice(i + 1); break; }
    if (a.startsWith('--')) {
      const eq = a.indexOf('=');
      if (eq > -1) out.flags[a.slice(2, eq)] = a.slice(eq + 1);
      else if (argv[i + 1] !== undefined && !argv[i + 1].startsWith('--') && VALUE_FLAGS.has(a.slice(2))) out.flags[a.slice(2)] = argv[++i];
      else out.flags[a.slice(2)] = true;
    } else out._.push(a);
  }
  return out;
}
const VALUE_FLAGS = new Set([
  'target', 'scope', 'widths', 'out', 'name', 'found', 'status', 'root', 'config', 'runner', 'workspace',
  'context', 'decision', 'alternatives', 'consequences', 'reproduce', 'cause', 'fix', 'test', 'limit',
  'channel', 'wait', 'notes', 'source', 'id', 'title', 'intent', 'actions', 'result', 'next', 'for',
  'home', 'model', 'timeout', 'url', 'port', 'stack', 'since', 'section', 'tags', 'fail-on', 'diff-threshold', 'base', 'version',
]);

const pad = (n) => String(n).padStart(2, '0');
/** Local calendar date (not UTC): notes must match the user's clock. */
export const today = (d = new Date()) => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
export const nowHM = (d = new Date()) => `${pad(d.getHours())}:${pad(d.getMinutes())}`;

/** Blank out <!-- comments --> while keeping offsets and line numbers stable. */
export const maskComments = (text) => text.replace(/<!--[\s\S]*?-->/g, (m) => m.replace(/[^\n]/g, ' '));

/** Quote one argument for the platform shell when it contains spaces or shell metacharacters. */
export function shellQuote(arg) {
  if (/^[\w@%+=:,./\\-]+$/.test(arg)) return arg;
  return process.platform === 'win32' ? `"${arg.replace(/"/g, '\\"')}"` : `'${arg.replace(/'/g, `'\\''`)}'`;
}

/** Walk up from cwd to find the project root (dir containing .notebook or .agent or .git). */
export function findProjectRoot(start = process.cwd()) {
  let dir = resolve(start);
  for (;;) {
    if (existsSync(join(dir, '.notebook')) || existsSync(join(dir, '.git')) || existsSync(join(dir, '.agents'))) return dir;
    const up = dirname(dir);
    if (up === dir) return resolve(start);
    dir = up;
  }
}

export function notebookDir(root) { return join(root, '.notebook'); }

export function ensureNotebook(root) {
  const nb = notebookDir(root);
  if (!existsSync(nb)) {
    throw new SdError(`No .notebook/ in ${root}. Run: node .agents/sd/sd.mjs init`);
  }
  return nb;
}

export class SdError extends Error {}

export function readText(p, fallback = '') { return existsSync(p) ? readFileSync(p, 'utf8') : fallback; }
export function writeText(p, s) { mkdirSync(dirname(p), { recursive: true }); writeFileSync(p, s); }
export function appendText(p, s) { mkdirSync(dirname(p), { recursive: true }); appendFileSync(p, s); }

/** Escape a value for a markdown table cell. */
export const cell = (s) => String(s ?? '').replace(/\r?\n/g, ' ').replace(/\|/g, '\\|').trim();

export function listFiles(dir, filter = () => true) {
  if (!existsSync(dir)) return [];
  const out = [];
  for (const name of readdirSync(dir)) {
    const p = join(dir, name);
    const st = statSync(p);
    if (st.isDirectory()) out.push(...listFiles(p, filter));
    else if (filter(p)) out.push(p);
  }
  return out;
}

/** Next sequential id for headings like "### BUG-007:" in a file. */
export function nextId(text, prefix) {
  const re = new RegExp(`###\\s+${prefix}-(\\d+)`, 'g');
  let max = 0;
  for (const m of maskComments(text).matchAll(re)) max = Math.max(max, Number(m[1]));
  return `${prefix}-${String(max + 1).padStart(3, '0')}`;
}

export function git(root, args) {
  try { return execFileSync('git', args, { cwd: root, encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] }).trim(); }
  catch { return null; }
}

/** Append a row to TEST-LOG.md (creating the header if needed). */
export function appendTestRow(root, { date = today(), scope, method, result, evidence, notes = '' }) {
  const p = join(notebookDir(root), 'TEST-LOG.md');
  let text = readText(p);
  if (!text.includes('| Date | Scope |')) {
    text = '# Test Log\n\n> Every verification run, pass or fail. Append-only.\n\n| Date | Scope | Command / Method | Result | Evidence | Notes |\n|------|-------|------------------|--------|----------|-------|\n';
    writeText(p, text);
  }
  if (!text.endsWith('\n')) appendText(p, '\n');
  const row = `| ${[date, scope, method, result, evidence, notes].map(cell).join(' | ')} |\n`;
  appendText(p, row);
  return row;
}

/** Parse TEST-LOG.md rows into objects. */
export function readTestRows(root) {
  const text = readText(join(notebookDir(root), 'TEST-LOG.md'));
  const rows = [];
  for (const line of text.split(/\r?\n/)) {
    if (!/^\|\s*\d{4}-\d{2}-\d{2}/.test(line)) continue;
    const c = line.split(/(?<!\\)\|/).slice(1, -1).map((s) => s.trim());
    rows.push({ date: c[0], scope: c[1], method: c[2], result: c[3], evidence: c[4], notes: c[5] ?? '' });
  }
  return rows;
}

export const isPass = (result) => /✅|\bpass(ed)?\b|\bok\b/i.test(result) && !/❌|\bfail/i.test(result);

/** Human-readable output. Goes to stderr when stdout is a protocol channel (MCP server). */
export const output = { toStderr: false };
export function log(...a) { (output.toStderr ? process.stderr : process.stdout).write(`${a.join(' ')}\n`); }
