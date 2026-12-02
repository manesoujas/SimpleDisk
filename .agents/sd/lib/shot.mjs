// sd shot <url>: screenshots at several widths + console errors + failed requests + overflow + axe a11y,
// written to .notebook/screenshots/<date>/ and logged to TEST-LOG. Uses Playwright if installed; otherwise
// playwright-core driving the system Edge/Chrome (no browser download needed).
import { createRequire } from 'node:module';
import { join } from 'node:path';
import { execSync } from 'node:child_process';
import { existsSync, mkdirSync, copyFileSync, readFileSync, writeFileSync } from 'node:fs';
import { pathToFileURL } from 'node:url';
import { ensureNotebook, writeText, appendTestRow, today, nowHM, SdError, log, KIT_ROOT } from './util.mjs';

function tryResolve(name, roots) {
  for (const r of roots) {
    try { return createRequire(join(r, 'noop.js')).resolve(name); } catch { /* next */ }
  }
  return null;
}

function searchRoots(root) {
  const roots = [root, KIT_ROOT];
  try { roots.push(execSync('npm root -g', { encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] }).trim().replace(/[\\/]node_modules$/, '')); } catch { /* no npm */ }
  return roots;
}

async function loadBrowser(root, channelFlag) {
  const roots = searchRoots(root);
  const full = tryResolve('playwright', roots);
  const core = full || tryResolve('playwright-core', roots);
  if (!core) {
    throw new SdError([
      'Playwright is not installed. Install ONE of these in the project, then re-run:',
      '  npm i -D playwright-core          (uses your installed Edge/Chrome, small)',
      '  npm i -D playwright && npx playwright install chromium   (bundled browser)',
      'Optional a11y audit: npm i -D axe-core',
    ].join('\n'));
  }
  const pw = await import(pathToFileURL(core).href);
  const chromium = pw.chromium || pw.default?.chromium;
  const channel = channelFlag && channelFlag !== true ? channelFlag : full ? undefined : process.platform === 'win32' ? 'msedge' : 'chrome';
  // Try the requested/bundled browser first, then whichever system browser exists.
  const order = [channel, ...(process.platform === 'win32' ? ['msedge', 'chrome'] : ['chrome', 'msedge'])]
    .filter((c, i, a) => a.indexOf(c) === i);
  let lastErr;
  for (const ch of order) {
    try { return { browser: await chromium.launch(ch ? { channel: ch } : {}), engine: `${full ? 'playwright' : 'playwright-core'}${ch ? `/${ch}` : ''}` }; }
    catch (e) { lastErr = e; }
  }
  throw new SdError(`Could not launch a browser (tried ${order.map((c) => c || 'bundled chromium').join(', ')}): ${String(lastErr?.message || lastErr).split('\n')[0]}`);
}

export async function shot(root, url, flags = {}) {
  if (!url) throw new SdError('Usage: sd shot <url> [--widths 375,768,1440] [--name page] [--channel msedge|chrome] [--wait ms]');
  ensureNotebook(root);
  const widths = String(flags.widths && flags.widths !== true ? flags.widths : '375,768,1440').split(',').map(Number).filter(Boolean);
  const name = (flags.name && flags.name !== true ? flags.name : new URL(url).pathname.replace(/\W+/g, '-').replace(/^-|-$/g, '') || 'home').slice(0, 40);
  const dirRel = `screenshots/${today()}`;
  const dir = join(root, '.notebook', dirRel);
  const axePath = tryResolve('axe-core', searchRoots(root));

  const { browser, engine } = await loadBrowser(root, flags.channel);
  const results = [];
  try {
    for (const width of widths) {
      const page = await browser.newPage({ viewport: { width, height: width < 768 ? 812 : 900 }, deviceScaleFactor: 1 });
      // Collect Core Web Vitals (lab) from the very first paint.
      await page.addInitScript(() => {
        window.__sdPerf = { lcp: 0, cls: 0 };
        try {
          new PerformanceObserver((l) => { for (const e of l.getEntries()) window.__sdPerf.lcp = Math.max(window.__sdPerf.lcp, e.startTime); })
            .observe({ type: 'largest-contentful-paint', buffered: true });
          new PerformanceObserver((l) => { for (const e of l.getEntries()) if (!e.hadRecentInput) window.__sdPerf.cls += e.value; })
            .observe({ type: 'layout-shift', buffered: true });
        } catch { /* older engines */ }
      });
      const consoleErrors = [];
      const failed = [];
      page.on('console', (m) => { if (m.type() === 'error') consoleErrors.push(m.text().slice(0, 300)); });
      page.on('pageerror', (e) => consoleErrors.push(`pageerror: ${String(e.message || e).slice(0, 300)}`));
      page.on('requestfailed', (r) => failed.push(`${r.failure()?.errorText || 'failed'} ${r.url().slice(0, 200)}`));
      page.on('response', (r) => { if (r.status() >= 400) failed.push(`${r.status()} ${r.url().slice(0, 200)}`); });
      const t0 = Date.now();
      await page.goto(url, { waitUntil: 'load', timeout: 45000 });
      try { await page.waitForLoadState('networkidle', { timeout: 5000 }); } catch { /* long-polling pages */ }
      if (flags.wait) await page.waitForTimeout(Number(flags.wait));
      const loadMs = Date.now() - t0;
      const layout = await page.evaluate(() => ({
        overflowX: document.documentElement.scrollWidth > window.innerWidth + 1,
        scrollWidth: document.documentElement.scrollWidth,
        title: document.title,
        smallTargets: [...document.querySelectorAll('a,button,[role=button],input,select,textarea')]
          .filter((el) => { const r = el.getBoundingClientRect(); return r.width > 0 && r.height > 0 && (r.width < 24 || r.height < 24); }).length,
        imagesNoAlt: [...document.images].filter((i) => !i.hasAttribute('alt')).length,
      }));
      let axe = null;
      if (axePath) {
        await page.addScriptTag({ path: axePath });
        axe = await page.evaluate(async () => {
          const r = await window.axe.run(document, { resultTypes: ['violations'] });
          return r.violations.map((v) => ({ id: v.id, impact: v.impact, nodes: v.nodes.length, help: v.help }));
        });
      }
      const perf = await page.evaluate(() => {
        const nav = performance.getEntriesByType('navigation')[0];
        const res = performance.getEntriesByType('resource');
        const bytes = res.reduce((s, r) => s + (r.transferSize || 0), nav?.transferSize || 0);
        return {
          lcp: Math.round(window.__sdPerf?.lcp || 0),
          cls: Number((window.__sdPerf?.cls || 0).toFixed(3)),
          ttfb: Math.round(nav ? nav.responseStart - nav.startTime : 0),
          dcl: Math.round(nav ? nav.domContentLoadedEventEnd - nav.startTime : 0),
          requests: res.length + 1,
          kb: Math.round(bytes / 1024),
        };
      });
      const file = `${name}-${width}.png`;
      await page.screenshot({ path: join(dir, file), fullPage: true });
      results.push({ width, file, loadMs, consoleErrors, failed, layout, axe, perf });
      await page.close();
    }

    // Visual change detection against a saved baseline (or save a new baseline).
    const baseDir = join(root, '.notebook', 'screenshots', 'baseline');
    for (const r of results) {
      const current = join(dir, r.file);
      const base = join(baseDir, r.file);
      if (flags.baseline) { mkdirSync(baseDir, { recursive: true }); copyFileSync(current, base); r.baseline = 'saved'; continue; }
      if (!existsSync(base)) { r.baseline = 'none'; continue; }
      const page = await browser.newPage();
      const diff = await page.evaluate(async ([a, b]) => {
        const load = (src) => new Promise((ok, bad) => { const i = new Image(); i.onload = () => ok(i); i.onerror = bad; i.src = src; });
        const [ia, ib] = await Promise.all([load(a), load(b)]);
        const w = Math.max(ia.width, ib.width), h = Math.max(ia.height, ib.height);
        const ctx = (img) => { const c = document.createElement('canvas'); c.width = w; c.height = h; const x = c.getContext('2d'); x.fillStyle = '#fff'; x.fillRect(0, 0, w, h); x.drawImage(img, 0, 0); return x; };
        const da = ctx(ia).getImageData(0, 0, w, h).data, db = ctx(ib).getImageData(0, 0, w, h).data;
        const out = document.createElement('canvas'); out.width = w; out.height = h;
        const ox = out.getContext('2d'); const od = ox.createImageData(w, h);
        let changed = 0;
        for (let p = 0; p < da.length; p += 4) {
          const d = Math.abs(da[p] - db[p]) + Math.abs(da[p + 1] - db[p + 1]) + Math.abs(da[p + 2] - db[p + 2]);
          if (d > 48) { changed++; od.data[p] = 230; od.data[p + 1] = 30; od.data[p + 2] = 30; od.data[p + 3] = 255; }
          else { const g = (db[p] + db[p + 1] + db[p + 2]) / 3; od.data[p] = od.data[p + 1] = od.data[p + 2] = 255 - (255 - g) * 0.25; od.data[p + 3] = 255; }
        }
        ox.putImageData(od, 0, 0);
        return { pct: (100 * changed) / (w * h), sizeChanged: ia.width !== ib.width || ia.height !== ib.height, png: out.toDataURL('image/png') };
      }, [`data:image/png;base64,${readFileSync(base).toString('base64')}`, `data:image/png;base64,${readFileSync(current).toString('base64')}`]);
      await page.close();
      const diffFile = r.file.replace(/\.png$/, '-diff.png');
      writeFileSync(join(dir, diffFile), Buffer.from(diff.png.split(',')[1], 'base64'));
      r.baseline = { pct: Number(diff.pct.toFixed(2)), sizeChanged: diff.sizeChanged, diffFile };
    }
  } finally { await browser.close(); }

  // Verdict
  const problems = [];
  for (const r of results) {
    if (r.consoleErrors.length) problems.push(`${r.width}px: ${r.consoleErrors.length} console error(s)`);
    if (r.failed.length) problems.push(`${r.width}px: ${r.failed.length} failed request(s)`);
    if (r.layout.overflowX) problems.push(`${r.width}px: horizontal overflow (scrollWidth ${r.layout.scrollWidth})`);
    const serious = (r.axe || []).filter((v) => v.impact === 'serious' || v.impact === 'critical');
    if (serious.length) problems.push(`${r.width}px: ${serious.length} serious/critical a11y violation(s)`);
    const limit = Number(flags['diff-threshold']) || 0.5;
    if (r.baseline?.pct > limit) problems.push(`${r.width}px: ${r.baseline.pct}% of pixels changed vs baseline`);
    if (flags['perf-budget']) {
      if (r.perf.lcp > 2500) problems.push(`${r.width}px: LCP ${r.perf.lcp}ms > 2500ms`);
      if (r.perf.cls > 0.1) problems.push(`${r.width}px: CLS ${r.perf.cls} > 0.1`);
    }
  }
  const uniq = [...new Set(problems)];
  const ok = uniq.length === 0;
  const perfWarn = results.some((r) => r.perf.lcp > 2500 || r.perf.cls > 0.1);

  const report = [`# UI check: ${name} (${today()} ${nowHM()})`, '', `URL: ${url}  `, `Engine: ${engine}  `, `Verdict: ${ok ? '✅ no automated problems found' : `❌ ${uniq.length} problem(s)`}`, '',
    '> Automated checks do not replace looking. Open each screenshot and critique it with the ui-ux-design checklist.', ''];
  for (const r of results) {
    report.push(`## ${r.width}px: ![${r.width}](${r.file})`, '', `- Load: ${r.loadMs} ms; title: "${r.layout.title}"`,
      `- Horizontal overflow: ${r.layout.overflowX ? `YES (scrollWidth ${r.layout.scrollWidth})` : 'no'}`,
      `- Tap targets under 24px: ${r.layout.smallTargets}; images without alt: ${r.layout.imagesNoAlt}`,
      `- Console errors: ${r.consoleErrors.length}${r.consoleErrors.map((e) => `\n  - \`${e}\``).join('')}`,
      `- Failed requests: ${r.failed.length}${r.failed.map((e) => `\n  - \`${e}\``).join('')}`,
      `- Axe: ${r.axe ? `${r.axe.length} violation(s)${r.axe.map((v) => `\n  - ${v.impact}: ${v.id} (${v.nodes}): ${v.help}`).join('')}` : 'skipped (npm i -D axe-core to enable)'}`,
      `- Speed (lab): LCP ${r.perf.lcp} ms${r.perf.lcp > 2500 ? ' ⚠️' : ''}, CLS ${r.perf.cls}${r.perf.cls > 0.1 ? ' ⚠️' : ''}, TTFB ${r.perf.ttfb} ms, DOMContentLoaded ${r.perf.dcl} ms, ${r.perf.requests} requests, ${r.perf.kb} KB transferred`,
      `- Visual change: ${r.baseline === 'saved' ? 'saved as the new baseline' : r.baseline === 'none' ? 'no baseline yet (run with --baseline to save one)' : `${r.baseline.pct}% of pixels differ from baseline${r.baseline.sizeChanged ? ' (page size changed)' : ''}: ![diff](${r.baseline.diffFile})`}`, '');
  }
  report.push('> Speed numbers are lab measurements on this machine. Dev servers are unminified, so they are pessimistic: judge production builds.');
  const reportRel = `${dirRel}/${name}-report.md`;
  writeText(join(root, '.notebook', reportRel), report.join('\n'));
  appendTestRow(root, {
    scope: `ui:${name}`,
    method: `sd shot ${url} @${widths.join('/')}`,
    result: ok ? '✅ no automated UI problems' : `❌ ${uniq.slice(0, 3).join('; ')}${uniq.length > 3 ? '; …' : ''}`,
    evidence: `${results.length} screenshots + report ${reportRel}`,
    notes: [axePath ? '' : 'axe not installed', perfWarn ? 'speed warnings (see report)' : ''].filter(Boolean).join('; '),
  });
  log(`[sd] ${ok ? '✅' : '❌'} UI check ${name}: ${ok ? 'no automated problems' : uniq.join('; ')}`);
  log(`[sd] screenshots + report: .notebook/${dirRel}/ (open the PNGs and critique them)`);
  return ok ? 0 : 1;
}

export const _test = { tryResolve, existsSync };
