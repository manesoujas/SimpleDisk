// sd hooks / sd hook / sd ci: turn the rules into checks that actually run.
//
// Antigravity hook formats (from claude-mem's reverse-engineering of agy, and the shape of ~/.agents/hooks/hooks.json):
//   - Antigravity IDE (global):  ~/.agents/hooks/hooks.json  {"hooks": {"<Event>": [{type, command, windows, linux, osx}]}}
//   - Antigravity CLI (agy):     ~/.gemini/config/hooks.json {"<hookName>": {"SessionStart": [handler], "Stop": [handler]}}
// Events used: SessionStart (print notebook context) and Stop (run sd check). PreToolUse is never registered
// because agy expects a decision from it. Treat Antigravity hooks as EXPERIMENTAL; git hooks + CI are the hard gate.
import { existsSync, copyFileSync, chmodSync } from 'node:fs';
import { join } from 'node:path';
import { homedir } from 'node:os';
import { readText, writeText, git, SdError, log, today } from './util.mjs';
import { check } from './check.mjs';
import { context } from './search.mjs';
import { detect } from './detect.mjs';

const MARK = 'seniordev';

// ---------- event handlers (called by hooks) ----------

async function readStdinJson(ms = 300) {
  if (process.stdin.isTTY) return {};
  return new Promise((res) => {
    let buf = '';
    const t = setTimeout(() => { process.stdin.pause(); res(parse(buf)); }, ms);
    process.stdin.setEncoding('utf8');
    process.stdin.on('data', (d) => { buf += d; });
    process.stdin.on('end', () => { clearTimeout(t); res(parse(buf)); });
    process.stdin.on('error', () => { clearTimeout(t); res({}); });
  });
  function parse(s) { try { return JSON.parse(s); } catch { return {}; } }
}

/**
 * True the first time we see a conversation (by its id in the hook payload); without an id, at most once
 * per workspace every 2 hours. State lives in ~/.seniordev/hook-seen.json (pruned after 7 days).
 */
function firstPromptOf(input, root) {
  const id = input.conversationId || input.cascadeId || input.session_id || input.transcriptPath || input.transcript_path
    || Object.values(input).find((v) => v && typeof v === 'object' && (v.conversationId || v.cascadeId))?.conversationId;
  const key = id ? `conv:${id}` : `ws:${root}`;
  const file = join(process.env.SENIORDEV_HOME || join(homedir(), '.seniordev'), 'hook-seen.json');
  let seen = {};
  try { seen = JSON.parse(readText(file, '{}')); } catch { seen = {}; }
  const now = Date.now();
  for (const [k, t] of Object.entries(seen)) if (now - t > 7 * 86400000) delete seen[k];
  const last = seen[key];
  const fresh = id ? !last : !last || now - last > 2 * 3600000;
  seen[key] = id && last ? last : now;
  try { writeText(file, JSON.stringify(seen)); } catch { /* never block the host */ }
  return fresh;
}

/** sd hook <session-start|prompt|stop> [claude]. Never crashes the host: errors → exit 0 with a note. */
export async function hookEvent(root, event, flags = {}) {
  const input = await readStdinJson();
  const ws = input.cwd || input.workspacePaths?.[0] || Object.values(input).find((v) => v?.workspacePaths)?.workspacePaths?.[0];
  if (ws && existsSync(join(ws, '.notebook'))) root = ws;
  if (!existsSync(join(root, '.notebook'))) return 0;
  try {
    if (event === 'session-start') { log(context(root)); return 0; }
    // UserPromptSubmit fires on EVERY message: give the notebook context only on a conversation's first one.
    if (event === 'prompt') { if (firstPromptOf(input, root)) log(context(root)); return 0; }
    if (event === 'stop') {
      const r = check(root);
      const problems = [...r.errors, ...r.warnings.filter((w) => /not updated|no run dated today/.test(w))];
      if (!problems.length) return 0;
      const msg = `SeniorDev notebook check before finishing:\n- ${problems.join('\n- ')}\nRun /note (and log tests with: node .agents/sd/sd.mjs test -- <cmd>) before ending the turn.`;
      // Claude Code: exit 2 from a Stop hook blocks the stop and shows stderr to the model (once; avoid loops).
      if (process.argv.includes('claude') && !input.stop_hook_active) { console.error(msg); return 2; }
      log(msg);
      return 0;
    }
    throw new SdError(`unknown hook event: ${event}`);
  } catch (e) {
    if (e instanceof SdError) throw e;
    log(`[sd hook] skipped: ${e.message}`);
    return 0;
  }
}

// ---------- installers ----------

const GIT_HOOK = `#!/bin/sh
# ${MARK}: block commits whose notebook is out of date (see .agents/rules/01-engineering-notebook.md)
node .agents/sd/sd.mjs check --staged || {
  echo ""
  echo "SeniorDev: commit blocked. Update .notebook/ (run /note) and stage it."
  echo "Do not bypass with --no-verify: fix the notebook instead."
  exit 1
}
`;

function backup(p) { if (existsSync(p)) copyFileSync(p, `${p}.bak-${today()}`); }
function loadJson(p) {
  const t = readText(p).trim();
  if (!t) return {};
  try { return JSON.parse(t); } catch { throw new SdError(`${p} is not valid JSON; fix or remove it first`); }
}

export function installGitHook(root) {
  if (!existsSync(join(root, '.git'))) throw new SdError('Not a git repository (no .git/).');
  const custom = git(root, ['config', '--get', 'core.hooksPath']);
  if (custom) return `core.hooksPath is ${custom} (e.g. husky). Add this line to its pre-commit:\n  node .agents/sd/sd.mjs check --staged`;
  const p = join(root, '.git', 'hooks', 'pre-commit');
  if (existsSync(p) && !readText(p).includes(MARK)) {
    writeText(`${p}.seniordev`, GIT_HOOK);
    return `A pre-commit hook already exists. Wrote .git/hooks/pre-commit.seniordev; call it from your hook.`;
  }
  writeText(p, GIT_HOOK);
  try { chmodSync(p, 0o755); } catch { /* Windows */ }
  return 'Installed .git/hooks/pre-commit (runs sd check --staged)';
}

/** Global launcher: runs the workspace's own .agents/sd CLI; silent no-op in other workspaces. */
const LAUNCHER = `// ${MARK} hook launcher: runs the workspace's own SeniorDev CLI if present.
import { existsSync, readFileSync, appendFileSync, writeFileSync, mkdirSync } from 'node:fs';
import { join } from 'node:path';
import { homedir } from 'node:os';
import { spawnSync } from 'node:child_process';
const event = process.argv[2];
const host = process.argv[3] || 'unknown';
let input = '';
try { if (!process.stdin.isTTY) input = readFileSync(0, 'utf8'); } catch {}
let ws = process.cwd();
try {
  const j = JSON.parse(input || '{}');
  const p = j.cwd || j.workspacePaths?.[0] || Object.values(j).find((v) => v && v.workspacePaths)?.workspacePaths?.[0];
  if (p) ws = p;
} catch {}
const sd = [join(ws, '.agents', 'sd', 'sd.mjs'), join(ws, '.agent', 'sd', 'sd.mjs')].find((p) => existsSync(p)) || join(ws, '.agents', 'sd', 'sd.mjs'); // .agent = pre-3.1 installs
// Heartbeat: proves the host really fired the hook (read by: sd hooks status). Never blocks the host.
try {
  const dir = process.env.SENIORDEV_HOME || join(homedir(), '.seniordev');
  mkdirSync(dir, { recursive: true });
  const logFile = join(dir, 'hook-events.log');
  appendFileSync(logFile, [new Date().toISOString(), event, host, ws, existsSync(sd) ? 'seniordev' : 'other'].join('\\t') + '\\n');
  const lines = readFileSync(logFile, 'utf8').split('\\n');
  if (lines.length > 400) writeFileSync(logFile, lines.slice(-300).join('\\n'));
} catch {}
if (!existsSync(sd)) process.exit(0);
const r = spawnSync(process.execPath, [sd, 'hook', event], { cwd: ws, input, encoding: 'utf8' });
process.stdout.write(r.stdout || '');
process.exit(0);
`;

export function installAntigravityHooks({ home = homedir() } = {}) {
  const out = [];
  const scriptsDir = join(home, '.agents', 'hooks', 'scripts');
  const launcher = join(scriptsDir, 'seniordev-hook.mjs');
  writeText(launcher, LAUNCHER);
  const winCmd = (ev, host) => `powershell -NoProfile -ExecutionPolicy Bypass -Command "& node (Join-Path $env:USERPROFILE '.agents\\hooks\\scripts\\seniordev-hook.mjs') ${ev} ${host}"`;
  const nixCmd = (ev, host) => `bash --noprofile --norc -c 'node "$HOME/.agents/hooks/scripts/seniordev-hook.mjs" ${ev} ${host}'`;
  const handler = (ev) => ({ type: 'command', command: nixCmd(ev, 'ide'), windows: winCmd(ev, 'ide'), linux: nixCmd(ev, 'ide'), osx: nixCmd(ev, 'ide'), timeout: 15, [MARK]: true });

  // 1) Antigravity IDE: ~/.agents/hooks/hooks.json (merge, keep the user's existing hooks)
  const ide = join(home, '.agents', 'hooks', 'hooks.json');
  const cfg = loadJson(ide);
  cfg.hooks ||= {};
  for (const [ev, arg] of [['SessionStart', 'session-start'], ['UserPromptSubmit', 'prompt'], ['Stop', 'stop']]) {
    cfg.hooks[ev] = (cfg.hooks[ev] || []).filter((h) => !h[MARK]).concat(handler(arg));
  }
  backup(ide); writeText(ide, JSON.stringify(cfg, null, 4) + '\n');
  out.push(`Antigravity IDE hooks: ${ide}`);

  // 2) Antigravity CLI (agy): ~/.gemini/config/hooks.json, named-hook schema
  const agy = join(home, '.gemini', 'config', 'hooks.json');
  const acfg = loadJson(agy);
  const cmd = (ev) => (process.platform === 'win32' ? winCmd(ev, 'cli') : nixCmd(ev, 'cli'));
  acfg[MARK] = { enabled: true, SessionStart: [{ type: 'command', command: cmd('session-start'), timeout: 15 }], UserPromptSubmit: [{ type: 'command', command: cmd('prompt'), timeout: 15 }], Stop: [{ type: 'command', command: cmd('stop'), timeout: 15 }] };
  backup(agy); writeText(agy, JSON.stringify(acfg, null, 2) + '\n');
  out.push(`Antigravity CLI hooks: ${agy}`);
  out.push(`Launcher: ${launcher}`);
  return out.join('\n');
}

export function uninstallAntigravityHooks({ home = homedir() } = {}) {
  const ide = join(home, '.agents', 'hooks', 'hooks.json');
  if (existsSync(ide)) {
    const cfg = loadJson(ide);
    for (const ev of Object.keys(cfg.hooks || {})) {
      cfg.hooks[ev] = cfg.hooks[ev].filter((h) => !h[MARK]);
      if (!cfg.hooks[ev].length) delete cfg.hooks[ev];
    }
    writeText(ide, JSON.stringify(cfg, null, 4) + '\n');
  }
  const agy = join(home, '.gemini', 'config', 'hooks.json');
  if (existsSync(agy)) { const c = loadJson(agy); delete c[MARK]; writeText(agy, JSON.stringify(c, null, 2) + '\n'); }
  return 'Removed SeniorDev Antigravity hooks (other hooks untouched).';
}

/** Claude Code project hooks in .claude/settings.json: SessionStart context + Stop gate (exit 2 blocks). */
export function installClaudeHooks(root) {
  const p = join(root, '.claude', 'settings.json');
  const cfg = loadJson(p);
  cfg.hooks ||= {};
  const entry = (ev) => ({ hooks: [{ type: 'command', command: `node .agents/sd/sd.mjs hook ${ev} claude`, timeout: 30 }] });
  for (const [ev, arg] of [['SessionStart', 'session-start'], ['Stop', 'stop']]) {
    cfg.hooks[ev] = (cfg.hooks[ev] || []).filter((g) => !JSON.stringify(g).includes('.agents/sd/sd.mjs hook')).concat(entry(arg));
  }
  backup(p); writeText(p, JSON.stringify(cfg, null, 2) + '\n');
  return `Claude Code hooks: ${p}`;
}

/** Are the hooks installed, and has Antigravity actually fired them? (reads the launcher heartbeat log) */
export function hooksStatus({ home = homedir(), root } = {}) {
  const lines = [];
  const has = (p) => existsSync(p) && readText(p).includes(MARK);
  lines.push(`Antigravity IDE hooks (~/.agents/hooks/hooks.json): ${has(join(home, '.agents', 'hooks', 'hooks.json')) ? 'installed' : 'not installed'}`);
  lines.push(`Antigravity CLI hooks (~/.gemini/config/hooks.json): ${has(join(home, '.gemini', 'config', 'hooks.json')) ? 'installed' : 'not installed'}`);
  if (root) lines.push(`Git pre-commit hook (this project): ${has(join(root, '.git', 'hooks', 'pre-commit')) ? 'installed' : 'not installed'}`);
  const logFile = join(process.env.SENIORDEV_HOME || join(home, '.seniordev'), 'hook-events.log');
  const events = readText(logFile).split(/\r?\n/).filter(Boolean).map((l) => {
    const [ts, event, host, ws, kind] = l.split('\t');
    return { ts, event, host, ws, kind };
  });
  if (!events.length) {
    lines.push('', 'Heartbeat: NO hook events recorded yet.',
      'To confirm: open a SeniorDev project in Antigravity, start a conversation, send one message, then run this again.',
      'If it is still empty after that, Antigravity is not running these hooks: the git hook and CI still enforce the rules.');
    return { confirmed: false, text: lines.join('\n') };
  }
  lines.push('', `Heartbeat: ${events.length} hook event(s) recorded. Latest per host and event:`);
  const latest = new Map();
  for (const e of events) latest.set(`${e.host} ${e.event}`, e);
  for (const [k, e] of latest) lines.push(`  ${k.padEnd(22)} ${e.ts.replace('T', ' ').slice(0, 19)}  ${e.kind === 'seniordev' ? 'SeniorDev project' : 'other folder'}: ${e.ws}`);
  lines.push('', 'CONFIRMED: Antigravity is running the SeniorDev hooks.');
  return { confirmed: true, text: lines.join('\n') };
}

export async function hooksCmd(root, sub, flags) {
  if (sub === 'status') { log(hooksStatus({ home: flags.home || undefined, root }).text); return 0; }
  if (sub === 'uninstall') { if (flags.antigravity) log(uninstallAntigravityHooks({ home: flags.home || undefined })); return 0; }
  if (sub !== 'install') throw new SdError('Usage: sd hooks install|uninstall [--git] [--antigravity] [--claude]');
  const all = !flags.git && !flags.antigravity && !flags.claude;
  if (flags.git || all) log(installGitHook(root));
  if (flags.antigravity) log(installAntigravityHooks({ home: flags.home || undefined }));
  if (flags.claude) log(installClaudeHooks(root));
  if (all) log('Tip: add --antigravity (global, experimental) or --claude for agent lifecycle hooks.');
  return 0;
}

// ---------- CI ----------

export function addCi(root, flags) {
  const d = detect(root);
  const setup = d.stacks.some((s) => s === 'Flutter' || s === 'Dart')
    ? `      - uses: subosito/flutter-action@v2
        with: { channel: stable, cache: true }
      - run: ${d.commands.install}
`
    : d.stacks.some((s) => s.startsWith('Node'))
    ? `      - uses: actions/setup-node@v4\n        with: { node-version: 22 }\n      - run: ${d.commands.install || 'npm ci'}\n`
    : d.stacks.some((s) => s.startsWith('Python'))
      ? `      - uses: astral-sh/setup-uv@v6\n      - run: ${d.commands.install || 'uv sync'}\n`
      : '';
  const steps = ['lint', 'format', 'typecheck', 'test', 'build'].filter((k) => d.commands[k])
    .map((k) => `      - name: ${k}\n        run: ${d.commands[k]}\n`).join('');
  let yml = `# Generated by SeniorDev (sd ci). Edit freely.
name: SeniorDev

on:
  pull_request:
  push:
    branches: [main]

permissions:
  contents: read

jobs:
  notebook:
    name: Engineering notebook is current
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v4
        with: { fetch-depth: 0 }
      - uses: actions/setup-node@v4
        with: { node-version: 22 }
      - name: sd check
        run: node .agents/sd/sd.mjs check --since "origin/\${{ github.base_ref || 'main' }}"

  verify:
    name: Lint, types, tests, build
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v4
${setup}${steps || '      - run: echo "No test commands detected. Add them here (see .notebook/PROJECT.md)."\n'}`;
  if (flags.review) {
    yml += `
  ai-review:
    name: Cross-model review (Claude)
    if: github.event_name == 'pull_request'
    runs-on: ubuntu-latest
    permissions:
      contents: read
      pull-requests: write
      id-token: write
    steps:
      - uses: actions/checkout@v4
        with: { fetch-depth: 1 }
      - uses: anthropics/claude-code-action@v1
        with:
          anthropic_api_key: \${{ secrets.ANTHROPIC_API_KEY }}
          prompt: |
            REPO: \${{ github.repository }}
            PR NUMBER: \${{ github.event.pull_request.number }}
            Review this PR exactly as described in .agents/workflows/review.md and .agents/skills/code-review/SKILL.md.
            Verify each blocker before reporting it. Post inline comments for specific issues and one summary comment
            with blockers / should-fix / nits. Also check that .notebook/TEST-LOG.md shows real verification for this change.
          claude_args: |
            --allowedTools "mcp__github_inline_comment__create_inline_comment,Bash(gh pr comment:*),Bash(gh pr diff:*),Bash(gh pr view:*)"
`;
  }
  const p = join(root, '.github', 'workflows', 'seniordev.yml');
  if (existsSync(p) && !flags.force) throw new SdError(`${p} exists (use --force to overwrite)`);
  writeText(p, yml);
  log(`Wrote ${p}${flags.review ? '\nAI review needs the repo secret ANTHROPIC_API_KEY (add it yourself in GitHub settings).' : ''}`);
  return 0;
}

