// sd dashboard: a self-contained HTML view of the notebook (no network, no dependencies).
import { join, basename, relative, sep, resolve, extname } from 'node:path';
import { existsSync, readFileSync } from 'node:fs';
import { createServer } from 'node:http';
import { exec } from 'node:child_process';
import { notebookDir, ensureNotebook, readText, writeText, readTestRows, listFiles, today, log } from './util.mjs';
import { parseBugs } from './check.mjs';

const esc = (s) => String(s ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));

/** Minimal markdown → HTML for STATE.md (headings, lists, checkboxes, code, bold, paragraphs). */
export function md(text) {
  const inline = (s) => esc(s).replace(/`([^`]+)`/g, '<code>$1</code>').replace(/\*\*([^*]+)\*\*/g, '<strong>$1</strong>');
  const out = [];
  let list = false;
  for (const raw of text.replace(/<!--[\s\S]*?-->/g, '').split(/\r?\n/)) {
    // Drop unfilled template placeholders: "<...>", "- ", "1.", "- [ ]  — "
    const line = raw.trimEnd().replace(/<[^<>\n]*>/g, '').replace(/\s+—\s*$/, '');
    if (/^\s*(?:[-*]|\d+\.)?\s*(?:\[[ x]\])?\s*$/i.test(line) && !/^#/.test(line)) { if (list) { out.push('</ul>'); list = false; } continue; }
    const li = line.match(/^\s*(?:[-*]|\d+\.)\s+(.*)$/);
    if (!li && list) { out.push('</ul>'); list = false; }
    if (/^#{1,6}\s/.test(line)) { const n = Math.min(line.match(/^#+/)[0].length + 1, 6); out.push(`<h${n}>${inline(line.replace(/^#+\s*/, ''))}</h${n}>`); }
    else if (li) {
      if (!list) { out.push('<ul>'); list = true; }
      const body = li[1].replace(/^\[( |x)\]\s*/i, (m, x) => (x.trim() ? '☑ ' : '☐ '));
      if (body.replace(/[☐☑—\s-]/g, '')) out.push(`<li>${inline(body)}</li>`);
    } else if (line.trim() && !/^>/.test(line)) out.push(`<p>${inline(line)}</p>`);
  }
  if (list) out.push('</ul>');
  return out.join('\n');
}

export function collect(root) {
  const nb = notebookDir(root);
  const rows = readTestRows(root);
  const bugs = parseBugs(readText(join(nb, 'BUGS.md')));
  const adrs = [...readText(join(nb, 'DECISIONS.md')).replace(/<!--[\s\S]*?-->/g, '').matchAll(/^###\s+(ADR-\d+):\s*(.*)$/gm)].map((m) => ({ id: m[1], title: m[2] }));
  const learnings = readText(join(nb, 'LEARNINGS.md')).split(/\r?\n/).filter((l) => /^-\s+\S/.test(l)).map((l) => l.slice(2));
  const shots = listFiles(join(nb, 'screenshots'), (p) => p.endsWith('.png')).map((p) => relative(nb, p).split(sep).join('/')).sort().slice(-6);
  const project = (readText(join(nb, 'PROJECT.md')).match(/^# Project:\s*(.+)$/m)?.[1] || basename(root)).replace('<name>', basename(root));

  // Daily pass/fail counts over the last 30 days
  const days = [];
  for (let i = 29; i >= 0; i--) {
    const d = new Date(); d.setDate(d.getDate() - i);
    const key = today(d);
    const dayRows = rows.filter((r) => r.date === key);
    days.push({ date: key, pass: dayRows.filter((r) => r.result.includes('✅')).length, fail: dayRows.filter((r) => r.result.includes('❌')).length });
  }
  const last14 = rows.filter((r) => (Date.now() - Date.parse(r.date)) / 86400000 <= 14);
  const passRate = last14.length ? Math.round((100 * last14.filter((r) => r.result.includes('✅')).length) / last14.length) : null;
  const cov = rows.map((r) => Number((r.evidence.match(/coverage ([\d.]+)%/) || [])[1])).filter((n) => !Number.isNaN(n));
  const coverage = cov.length ? { latest: cov.at(-1), delta: cov.length > 1 ? Math.round((cov.at(-1) - cov.at(-2)) * 10) / 10 : null } : null;
  return { project, state: readText(join(nb, 'STATE.md')), rows, bugs, adrs, learnings, shots, days, passRate, runs14: last14.length, coverage };
}

export function render(data) {
  const open = data.bugs.filter((b) => b.status.startsWith('open'));
  const failed = data.rows.filter((r) => r.result.includes('❌')).slice(-6).reverse();
  const tile = (label, value, note = '') => `<div class="tile"><div class="tv">${esc(value)}</div><div class="tl">${esc(label)}</div>${note ? `<div class="tn">${esc(note)}</div>` : ''}</div>`;
  const list = (items, empty) => (items.length ? `<ul class="list">${items.join('')}</ul>` : `<p class="muted">${empty}</p>`);
  return `<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>${esc(data.project)}: engineering notebook</title>
<style>
:root{--page:#f9f9f7;--surface:#fcfcfb;--ink:#0b0b0b;--ink2:#52514e;--muted:#898781;--grid:#e1e0d9;--axis:#c3c2b7;--good:#0ca30c;--critical:#d03b3b;--good-text:#006300;--border:#e1e0d9}
@media (prefers-color-scheme:dark){:root{--page:#0d0d0d;--surface:#1a1a19;--ink:#f0efec;--ink2:#c3c2b7;--muted:#898781;--grid:#2c2c2a;--axis:#383835;--good:#0ca30c;--critical:#d03b3b;--good-text:#0ca30c;--border:#2c2c2a}}
*{box-sizing:border-box}body{margin:0;background:var(--page);color:var(--ink);font:15px/1.5 system-ui,-apple-system,"Segoe UI",sans-serif}
main{max-width:1120px;margin:0 auto;padding:32px 20px 64px}
main,section,.card{min-width:0}.card{overflow-wrap:anywhere}header{display:flex;justify-content:space-between;align-items:baseline;gap:16px;flex-wrap:wrap;margin-bottom:24px}
h1{font-size:26px;margin:0;letter-spacing:-.01em}.sub{color:var(--ink2);font-size:13px}
.tiles{display:grid;grid-template-columns:repeat(auto-fit,minmax(150px,1fr));gap:12px;margin-bottom:24px}
.tile,.card{background:var(--surface);border:1px solid var(--border);border-radius:10px;padding:16px}
.tv{font-size:30px;font-weight:650;font-variant-numeric:tabular-nums;line-height:1.1}.tl{color:var(--ink2);font-size:13px;margin-top:4px}.tn{color:var(--muted);font-size:12px}
.grid{display:grid;grid-template-columns:1.4fr 1fr;gap:16px}@media (max-width:820px){.grid{grid-template-columns:1fr}}
.card h2{font-size:15px;margin:0 0 12px}.card h3,.card h4,.card h5{font-size:14px;margin:14px 0 4px;color:var(--ink2)}
.card p,.card ul{margin:4px 0}.list{padding-left:18px}.list li{margin:3px 0}.muted{color:var(--muted)}
code{font:12.5px ui-monospace,Consolas,monospace;background:color-mix(in srgb,var(--grid) 60%,transparent);padding:1px 4px;border-radius:4px}
.legend{display:flex;gap:16px;font-size:13px;color:var(--ink2);margin-bottom:6px}.sw{display:inline-block;width:10px;height:10px;border-radius:2px;margin-right:6px;vertical-align:-1px}
#chart{position:relative}#tip{position:absolute;pointer-events:none;background:var(--surface);border:1px solid var(--border);border-radius:8px;padding:8px 10px;font-size:12.5px;box-shadow:0 4px 16px rgba(0,0,0,.12);display:none;white-space:nowrap;color:var(--ink)}
svg text{fill:var(--muted);font-size:11px}
table{border-collapse:collapse;width:100%;font-size:13px}th,td{text-align:left;padding:4px 8px;border-bottom:1px solid var(--border)}th{color:var(--ink2);font-weight:600}td.n{text-align:right;font-variant-numeric:tabular-nums}
details{margin-top:8px}summary{cursor:pointer;color:var(--ink2);font-size:13px}
.shots{display:grid;grid-template-columns:repeat(auto-fill,minmax(150px,1fr));gap:10px}.shots img{width:100%;border:1px solid var(--border);border-radius:6px;background:#fff}
.shots a{color:var(--ink2);font-size:12px;text-decoration:none}
.full{grid-column:1/-1}
</style></head><body><main>
<header><h1>${esc(data.project)}</h1><span class="sub">Engineering notebook · generated ${esc(today())} by SeniorDev</span></header>
<section class="tiles">
${tile('Pass rate, last 14 days', data.passRate === null ? '—' : `${data.passRate}%`, `${data.runs14} verification runs`)}
${tile('Open bugs', open.length, `${data.bugs.length} recorded in total`)}
${tile('Decisions (ADRs)', data.adrs.length)}
${tile('Learnings', data.learnings.length)}
${tile('Test coverage', data.coverage ? `${data.coverage.latest}%` : '—', data.coverage ? (data.coverage.delta === null ? 'first measurement' : `${data.coverage.delta >= 0 ? '+' : ''}${data.coverage.delta} pts since previous run`) : 'run tests with coverage to track it')}
</section>
<div class="grid">
<section class="card full"><h2>Verification runs per day (last 30 days)</h2>
<div class="legend"><span><span class="sw" style="background:var(--good)"></span>✓ Passed</span><span><span class="sw" style="background:var(--critical)"></span>✕ Failed</span></div>
<div id="chart"><div id="tip" role="status"></div></div>
<details><summary>Show as table</summary><table><thead><tr><th>Date</th><th class="n">Passed</th><th class="n">Failed</th></tr></thead><tbody>
${data.days.filter((d) => d.pass || d.fail).map((d) => `<tr><td>${d.date}</td><td class="n">${d.pass}</td><td class="n">${d.fail}</td></tr>`).join('') || '<tr><td colspan="3" class="muted">No runs yet</td></tr>'}
</tbody></table></details></section>
<section class="card"><h2>Current state</h2>${md(data.state) || '<p class="muted">STATE.md is empty</p>'}</section>
<div style="display:grid;gap:16px;align-content:start">
<section class="card"><h2>Open bugs</h2>${list(open.map((b) => `<li><strong>${esc(b.id)}</strong> ${esc(b.title)}</li>`), 'None open')}</section>
<section class="card"><h2>Recent failed runs</h2>${list(failed.map((r) => `<li>${esc(r.date)} <strong>${esc(r.scope)}</strong>: ${esc(r.result.replace('❌', '✕'))}</li>`), 'No failures recorded')}</section>
<section class="card"><h2>Recent decisions</h2>${list(data.adrs.slice(-5).reverse().map((a) => `<li><strong>${esc(a.id)}</strong> ${esc(a.title)}</li>`), 'No ADRs yet')}</section>
<section class="card"><h2>Recent learnings</h2>${list(data.learnings.slice(-5).reverse().map((l) => `<li>${esc(l)}</li>`), 'No learnings yet')}</section>
</div>
${data.shots.length ? `<section class="card full"><h2>Latest screenshots</h2><div class="shots">${data.shots.map((s) => `<a href="${esc(s)}"><img src="${esc(s)}" alt="Screenshot ${esc(s)}" loading="lazy">${esc(s.split('/').pop())}</a>`).join('')}</div></section>` : ''}
</div>
</main>
<script>
const days = ${JSON.stringify(data.days)};
function draw() {
  const host = document.getElementById('chart'), tip = document.getElementById('tip');
  host.querySelector('svg')?.remove();
  const W = Math.max(240, host.clientWidth), H = 180, m = { t: 8, r: 8, b: 22, l: 28 };
  const iw = W - m.l - m.r, ih = H - m.t - m.b;
  const max = Math.max(1, ...days.map((d) => d.pass + d.fail));
  const ticks = max <= 4 ? Array.from({ length: max + 1 }, (_, i) => i) : [0, Math.round(max / 2), max];
  const y = (v) => m.t + ih - (v / max) * ih, bw = iw / days.length, w = Math.max(3, Math.min(14, bw - 4)); // thin marks
  const ns = 'http://www.w3.org/2000/svg', el = (t, a) => { const e = document.createElementNS(ns, t); for (const k in a) e.setAttribute(k, a[k]); return e; };
  const svg = el('svg', { width: W, height: H, role: 'img', 'aria-label': 'Verification runs per day, passed and failed, last 30 days' });
  for (const t of ticks) { svg.append(el('line', { x1: m.l, x2: W - m.r, y1: y(t), y2: y(t), stroke: t ? 'var(--grid)' : 'var(--axis)', 'stroke-width': 1 })); const tx = el('text', { x: m.l - 6, y: y(t) + 4, 'text-anchor': 'end' }); tx.textContent = t; svg.append(tx); }
  // rounded top on the topmost segment only; 2px surface gap between stacked segments
  const bar = (x, y0, y1, color, roundTop) => { const h = y0 - y1; if (h <= 0) return; const r = roundTop ? Math.min(4, h, w / 2) : 0;
    svg.append(el('path', { d: 'M' + x + ',' + y0 + 'V' + (y1 + r) + (r ? 'Q' + x + ',' + y1 + ' ' + (x + r) + ',' + y1 + 'H' + (x + w - r) + 'Q' + (x + w) + ',' + y1 + ' ' + (x + w) + ',' + (y1 + r) : 'H' + (x + w)) + 'V' + y0 + 'Z', fill: color })); };
  days.forEach((d, i) => {
    const x = m.l + i * bw + (bw - w) / 2, base = y(0);
    const pTop = y(d.pass), fTop = y(d.pass + d.fail);
    bar(x, base, pTop, 'var(--good)', !d.fail);
    if (d.fail) bar(x, d.pass ? pTop - 2 : base, fTop, 'var(--critical)', true);
    if ((W < 520 ? i % 10 === 9 : i % 5 === 4) || i === days.length - 1) { const tx = el('text', { x: x + w / 2, y: H - 6, 'text-anchor': 'middle' }); tx.textContent = d.date.slice(5); svg.append(tx); }
    const hit = el('rect', { x: m.l + i * bw, y: m.t, width: bw, height: ih, fill: 'transparent' });
    hit.addEventListener('mousemove', (ev) => { const r = host.getBoundingClientRect(); tip.style.display = 'block';
      tip.innerHTML = '<strong>' + d.date + '</strong><br>✓ Passed ' + d.pass + '<br>✕ Failed ' + d.fail;
      tip.style.left = Math.min(ev.clientX - r.left + 12, r.width - 130) + 'px'; tip.style.top = (ev.clientY - r.top - 10) + 'px'; });
    hit.addEventListener('mouseleave', () => { tip.style.display = 'none'; });
    svg.append(hit);
  });
  host.prepend(svg);
}
draw();
let rt; addEventListener('resize', () => { clearTimeout(rt); rt = setTimeout(draw, 100); });
</script></body></html>
`;
}

const TYPES = { '.html': 'text/html; charset=utf-8', '.png': 'image/png', '.md': 'text/plain; charset=utf-8', '.log': 'text/plain; charset=utf-8' };

/** Serve .notebook/ read-only on localhost (rebuilds the dashboard on each page load). */
function serve(root, port) {
  const nb = notebookDir(root);
  return new Promise(() => {
    createServer((req, res) => {
      const urlPath = decodeURIComponent(new URL(req.url, 'http://x').pathname);
      if (urlPath === '/' || urlPath === '/dashboard.html') {
        res.writeHead(200, { 'content-type': TYPES['.html'] });
        return res.end(render(collect(root)));
      }
      const file = resolve(nb, `.${urlPath}`);
      if (!file.startsWith(resolve(nb)) || !existsSync(file)) { res.writeHead(404); return res.end('not found'); }
      res.writeHead(200, { 'content-type': TYPES[extname(file)] || 'application/octet-stream' });
      res.end(readFileSync(file));
    }).listen(port, '127.0.0.1', () => log(`Notebook dashboard: http://localhost:${port}/  (Ctrl+C to stop)`));
  });
}

export function dashboard(root, flags = {}) {
  ensureNotebook(root);
  const p = join(notebookDir(root), 'dashboard.html');
  writeText(p, render(collect(root)));
  log(`Wrote ${p}`);
  if (flags.serve) return serve(root, Number(flags.port) || Number(process.env.PORT) || 4789);
  if (flags.open && existsSync(p)) {
    const opener = process.platform === 'win32' ? `start "" "${p}"` : process.platform === 'darwin' ? `open "${p}"` : `xdg-open "${p}"`;
    exec(opener);
  }
  return 0;
}
