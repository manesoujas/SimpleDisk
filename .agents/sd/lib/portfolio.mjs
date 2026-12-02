// sd portfolio: one page for ALL your SeniorDev projects, plus the shared-memory sync (sd sync).
// Registry: ~/.seniordev/projects.json, updated automatically whenever sd runs inside a project.
import { existsSync, readdirSync, statSync, writeFileSync } from 'node:fs';
import { join, basename } from 'node:path';
import { spawnSync, exec } from 'node:child_process';
import { createServer } from 'node:http';
import { readText, writeText, today, log, SdError, notebookDir, listFiles } from './util.mjs';
import { sharedHome, readShared } from './shared.mjs';
import { collect } from './dashboard.mjs';

const registryFile = () => join(sharedHome(), 'projects.json');
const esc = (s) => String(s ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));

export function readRegistry() {
  try { return JSON.parse(readText(registryFile(), '{"projects":{}}')); } catch { return { projects: {} }; }
}

/** Remember this project (called by sd for any command run inside a project with a notebook). */
export function registerProject(root) {
  if (!existsSync(join(root, '.notebook'))) return;
  const reg = readRegistry();
  const prev = reg.projects[root];
  const name = (readText(join(notebookDir(root), 'PROJECT.md')).match(/^# Project:\s*(.+)$/m)?.[1] || '').replace('<name>', '').trim() || basename(root);
  if (prev && prev.lastSeen === today() && prev.name === name) return; // at most one write per day
  reg.projects[root] = { name, lastSeen: today() };
  writeText(registryFile(), JSON.stringify(reg, null, 2) + '\n');
}

function lastActivity(root) {
  const nb = notebookDir(root);
  const dates = listFiles(join(nb, 'sessions'), (p) => /\d{4}-\d{2}-\d{2}\.md$/.test(p)).map((p) => basename(p, '.md'));
  const rows = readText(join(nb, 'TEST-LOG.md')).match(/^\|\s*(\d{4}-\d{2}-\d{2})/gm) || [];
  return [...dates, ...rows.map((r) => r.replace(/^\|\s*/, ''))].sort().at(-1) || null;
}

export function gather({ prune = false } = {}) {
  const reg = readRegistry();
  const out = [];
  for (const [path, meta] of Object.entries(reg.projects)) {
    if (!existsSync(join(path, '.notebook'))) {
      if (prune) delete reg.projects[path];
      else out.push({ path, name: meta.name, missing: true });
      continue;
    }
    const d = collect(path);
    const open = d.bugs.filter((b) => b.status.startsWith('open'));
    const lastRun = d.rows.at(-1);
    const audit = [...d.rows].reverse().find((r) => r.scope.startsWith('audit:'));
    const goal = (readText(join(notebookDir(path), 'STATE.md')).split(/^## Current Goal\s*$/m)[1] || '').split(/^##/m)[0].replace(/<[^>]*>/g, '').trim().split(/\r?\n/)[0] || '';
    out.push({
      path, name: d.project, passRate: d.passRate, runs14: d.runs14, openBugs: open.length,
      lastRun: lastRun ? `${lastRun.date} ${lastRun.scope}: ${lastRun.result}` : '', lastRunOk: lastRun ? lastRun.result.includes('✅') : null,
      coverage: d.coverage?.latest ?? null, audit: audit ? audit.result : '', lastActivity: lastActivity(path), goal,
    });
  }
  if (prune) writeText(registryFile(), JSON.stringify(reg, null, 2) + '\n');
  return out.sort((a, b) => String(b.lastActivity || '').localeCompare(String(a.lastActivity || '')));
}

export function renderPortfolio(projects, shared) {
  const live = projects.filter((p) => !p.missing);
  const totalBugs = live.reduce((a, p) => a + p.openBugs, 0);
  const card = (p) => p.missing
    ? `<article class="card missing"><h2>${esc(p.name)}</h2><p class="muted">Folder not found: ${esc(p.path)} (run sd portfolio --prune)</p></article>`
    : `<article class="card"><header><h2>${esc(p.name)}</h2><span class="muted">${esc(p.lastActivity || 'no activity')}</span></header>
      <p class="goal">${esc(p.goal || 'No current goal in STATE.md')}</p>
      <dl>
        <div><dt>Pass rate 14d</dt><dd>${p.passRate === null ? '—' : `${p.passRate}%`}</dd></div>
        <div><dt>Open bugs</dt><dd class="${p.openBugs ? 'warn' : ''}">${p.openBugs}</dd></div>
        <div><dt>Coverage</dt><dd>${p.coverage === null ? '—' : `${p.coverage}%`}</dd></div>
      </dl>
      <p class="last ${p.lastRunOk === false ? 'bad' : ''}">${esc(p.lastRun || 'No test runs yet')}</p>
      ${p.audit ? `<p class="last ${p.audit.includes('❌') ? 'bad' : ''}">Audit: ${esc(p.audit)}</p>` : ''}
      <p class="path">${esc(p.path)}</p></article>`;
  return `<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>All projects: SeniorDev portfolio</title><style>
:root{--page:#f9f9f7;--surface:#fcfcfb;--ink:#0b0b0b;--ink2:#52514e;--muted:#898781;--border:#e1e0d9;--bad:#b42323;--warn:#9a5b00}
@media (prefers-color-scheme:dark){:root{--page:#0d0d0d;--surface:#1a1a19;--ink:#f0efec;--ink2:#c3c2b7;--muted:#898781;--border:#2c2c2a;--bad:#f07b7b;--warn:#f0b35a}}
*{box-sizing:border-box}body{margin:0;background:var(--page);color:var(--ink);font:15px/1.5 system-ui,"Segoe UI",sans-serif}
main{max-width:1180px;margin:0 auto;padding:32px 20px 64px}h1{margin:0;font-size:26px}.sub{color:var(--ink2);font-size:13px;margin-bottom:20px}
.sum{display:flex;gap:24px;flex-wrap:wrap;margin:8px 0 24px;color:var(--ink2)}.sum b{color:var(--ink);font-size:20px;display:block}
.grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(320px,1fr));gap:14px}
.card{background:var(--surface);border:1px solid var(--border);border-radius:10px;padding:16px;min-width:0}
.card header{display:flex;justify-content:space-between;gap:8px;align-items:baseline}.card h2{font-size:17px;margin:0}
.goal{color:var(--ink2);margin:6px 0 10px;font-size:14px}dl{display:flex;gap:18px;margin:0 0 8px}dl div{min-width:0}
dt{color:var(--muted);font-size:12px}dd{margin:0;font-size:18px;font-weight:600;font-variant-numeric:tabular-nums}
.warn{color:var(--warn)}.bad{color:var(--bad)}.last{font-size:13px;margin:4px 0;overflow-wrap:anywhere}.path{color:var(--muted);font-size:11.5px;overflow-wrap:anywhere;margin:8px 0 0}
.muted{color:var(--muted);font-size:12.5px}.missing{opacity:.6}
section.shared{margin-top:28px}section.shared h2{font-size:16px}section.shared li{margin:3px 0;font-size:14px}
</style></head><body><main>
<h1>All projects</h1><div class="sub">SeniorDev portfolio · generated ${esc(today())}</div>
<div class="sum"><div><b>${live.length}</b>projects</div><div><b>${totalBugs}</b>open bugs</div><div><b>${shared.length}</b>shared lessons</div></div>
<div class="grid">${projects.map(card).join('') || '<p class="muted">No projects yet: run any sd command inside a project.</p>'}</div>
<section class="shared"><h2>Latest shared lessons</h2><ul>${shared.slice(-10).reverse().map((l) => `<li>${esc(l.text)} <span class="muted">(from ${esc(l.project)})</span></li>`).join('') || '<li class="muted">None yet</li>'}</ul></section>
</main></body></html>`;
}

export function portfolio(flags = {}) {
  const projects = gather({ prune: !!flags.prune });
  const html = renderPortfolio(projects, readShared());
  const file = join(sharedHome(), 'portfolio.html');
  writeText(file, html);
  log(`${projects.length} project(s) → ${file}`);
  for (const p of projects) log(`  ${p.missing ? 'MISSING ' : ''}${String(p.name).padEnd(24)} ${p.missing ? p.path : `bugs ${p.openBugs}  pass ${p.passRate ?? '—'}%  ${p.lastActivity || ''}`}`);
  if (flags.serve) {
    const port = Number(flags.port) || Number(process.env.PORT) || 4790;
    return new Promise(() => createServer((_q, s) => { s.writeHead(200, { 'content-type': 'text/html; charset=utf-8' }); s.end(renderPortfolio(gather(), readShared())); })
      .listen(port, '127.0.0.1', () => log(`Portfolio: http://localhost:${port}/`)));
  }
  if (flags.open) exec(process.platform === 'win32' ? `start "" "${file}"` : process.platform === 'darwin' ? `open "${file}"` : `xdg-open "${file}"`);
  return 0;
}

// ---------- shared memory sync across PCs (git) ----------

const g = (args, cwd) => spawnSync('git', args, { cwd, encoding: 'utf8' });

export function syncCmd(args, flags) {
  const home = sharedHome();
  const [sub, remote] = args;
  if (sub === 'init') {
    if (!remote) throw new SdError('Usage: sd sync init <git URL of a PRIVATE repo you created, e.g. https://github.com/you/seniordev-memory.git>');
    writeText(join(home, '.gitignore'), 'projects.json\nportfolio.html\nhook-events.log\n*.bak-*\n');
    writeText(join(home, '.gitattributes'), 'LEARNINGS.md merge=union\n'); // both PCs append → keep both sides
    if (!existsSync(join(home, 'LEARNINGS.md'))) writeText(join(home, 'LEARNINGS.md'), '# Shared Learnings (all projects)\n\n');
    if (!existsSync(join(home, '.git'))) g(['init', '-q', '-b', 'main'], home);
    if (!g(['config', 'user.email'], home).stdout.trim()) {
      g(['config', 'user.email', 'seniordev@localhost'], home); g(['config', 'user.name', 'SeniorDev sync'], home);
    }
    const hasRemote = g(['remote'], home).stdout.split(/\s+/).includes('origin');
    g(hasRemote ? ['remote', 'set-url', 'origin', remote] : ['remote', 'add', 'origin', remote], home);
    g(['add', '.gitignore', '.gitattributes', 'LEARNINGS.md'], home);
    g(['commit', '-qm', 'SeniorDev shared memory'], home);
    log(`Shared memory is now a git repo with remote ${remote}.\nRun "sd sync" on this PC, then "sd sync init <same URL>" + "sd sync" on your other PCs.`);
    return 0;
  }
  if (!existsSync(join(home, '.git'))) throw new SdError('Not set up yet. Create a PRIVATE empty repo, then: sd sync init <its git URL>');
  g(['add', 'LEARNINGS.md', '.gitignore', '.gitattributes'], home);
  const dirty = g(['diff', '--cached', '--quiet'], home).status !== 0;
  if (dirty) g(['commit', '-qm', `lessons ${today()}`], home);
  const branch = g(['rev-parse', '--abbrev-ref', 'HEAD'], home).stdout.trim() || 'main';
  const remoteHas = g(['ls-remote', '--heads', 'origin', branch], home);
  if (remoteHas.status !== 0) throw new SdError(`Cannot reach the remote: ${(remoteHas.stderr || '').trim().split('\n')[0]}`);
  if (remoteHas.stdout.trim()) {
    const pull = g(['pull', '--no-rebase', '--no-edit', '--allow-unrelated-histories', 'origin', branch], home);
    if (pull.status !== 0) throw new SdError(`Pull failed (resolve in ${home}): ${(pull.stderr || pull.stdout).trim().split('\n').slice(-1)[0]}`);
  }
  const push = g(['push', '-u', 'origin', branch], home);
  if (push.status !== 0) throw new SdError(`Push failed: ${(push.stderr || '').trim().split('\n').slice(-1)[0]}`);
  log(`Synced: ${readShared().length} shared lesson(s) now on this PC.`);
  return 0;
}

export const _test = { writeFileSync, statSync, readdirSync };
