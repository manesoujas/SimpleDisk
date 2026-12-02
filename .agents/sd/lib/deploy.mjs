// sd deploy: Vercel preview deploy → smoke check → screenshots → logged evidence.
// Production needs BOTH --prod and --confirm, and agents must ask the user before passing them.
import { existsSync } from 'node:fs';
import { join } from 'node:path';
import { spawn, execSync } from 'node:child_process';
import { ensureNotebook, appendTestRow, SdError, log, shellQuote } from './util.mjs';

function vercelBin() {
  if (process.env.SD_VERCEL_BIN) return process.env.SD_VERCEL_BIN; // tests / custom installs
  try { execSync(process.platform === 'win32' ? 'where vercel' : 'command -v vercel', { stdio: 'ignore' }); return 'vercel'; }
  catch { return 'npx --yes vercel@latest'; }
}

/** Run a shell command, stream output, capture stdout. */
function run(cmd, cwd, quiet) {
  return new Promise((resolve) => {
    const child = spawn(cmd, { cwd, shell: true, env: { ...process.env, FORCE_COLOR: '0' } });
    let out = '', err = '';
    child.stdout.on('data', (d) => { out += d; if (!quiet) process.stdout.write(d); });
    child.stderr.on('data', (d) => { err += d; if (!quiet) process.stderr.write(d); });
    child.on('close', (code) => resolve({ code: code ?? 1, out, err }));
    child.on('error', (e) => resolve({ code: 127, out, err: String(e) }));
  });
}

/** The deployment URL is the last https://*.vercel.app (or custom) URL Vercel prints on stdout. */
export function parseDeployUrl(text) {
  const urls = [...String(text).matchAll(/https:\/\/[a-z0-9.-]+\.[a-z]{2,}[^\s"']*/gi)].map((m) => m[0].replace(/[).,]+$/, ''));
  return urls.filter((u) => !/vercel\.com\/(?!.*\.vercel\.app)/.test(u)).at(-1) || null;
}

export async function deploy(root, flags = {}) {
  ensureNotebook(root);
  const prod = !!flags.prod;
  if (prod && !flags.confirm) {
    throw new SdError('Production deploys need --prod --confirm. Agents: ask the user first and only pass --confirm after an explicit yes.');
  }
  if (!existsSync(join(root, '.vercel', 'project.json')) && !process.env.SD_VERCEL_BIN) {
    throw new SdError('This folder is not linked to a Vercel project yet. Run once, yourself:  vercel link   (then re-run sd deploy)');
  }
  const bin = vercelBin();
  const cmd = `${bin} deploy${prod ? ' --prod' : ''} --yes`;
  log(`[sd] ${prod ? 'PRODUCTION' : 'preview'} deploy: ${cmd}`);
  if (flags['dry-run']) return 0;

  const started = Date.now();
  const r = await run(cmd, root, !!flags.quiet);
  const secs = ((Date.now() - started) / 1000).toFixed(1);
  const url = parseDeployUrl(r.out) || parseDeployUrl(r.err);
  const scope = prod ? 'deploy:production' : 'deploy:preview';
  if (r.code !== 0 || !url) {
    appendTestRow(root, { scope, method: `\`${cmd}\``, result: '❌ deploy failed', evidence: `exit ${r.code}, ${secs}s`, notes: (r.err || r.out).split(/\r?\n/).filter(Boolean).slice(-1)[0]?.slice(0, 120) || '' });
    log(`[sd] ❌ deploy failed (exit ${r.code})`);
    return r.code || 1;
  }

  // Smoke check: does the deployment answer?
  let status = 0;
  try { status = (await fetch(url, { redirect: 'follow' })).status; } catch (e) { status = 0; }
  const protectedPreview = status === 401 || status === 403;
  const ok = status >= 200 && status < 400;
  appendTestRow(root, {
    scope,
    method: `\`${cmd}\``,
    result: ok ? `✅ live (HTTP ${status})` : protectedPreview ? `⚠️ deployed, protected (HTTP ${status})` : `❌ deployed but HTTP ${status || 'no response'}`,
    evidence: `${url}; deploy ${secs}s`,
    notes: protectedPreview ? 'Vercel Deployment Protection: open the URL while signed in, or use a bypass token' : '',
  });
  log(`[sd] ${ok ? '✅' : protectedPreview ? '⚠️' : '❌'} ${url} → HTTP ${status || 'no response'}`);

  // Screenshots of the live deployment (skipped if Playwright is not installed or the preview is protected).
  if (ok && !flags['no-shot']) {
    try {
      const { shot } = await import('./shot.mjs');
      await shot(root, url, { name: prod ? 'production' : 'preview' });
    } catch (e) { log(`[sd] screenshots skipped: ${String(e.message).split('\n')[0]}`); }
  }
  return ok ? 0 : protectedPreview ? 0 : 1;
}

export const _test = { shellQuote };
