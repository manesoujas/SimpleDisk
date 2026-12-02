// sd audit: scan dependencies for known vulnerabilities with each ecosystem's own tool,
// summarise by severity, write .notebook/audits/<date>.md and log a TEST-LOG row.
import { existsSync } from 'node:fs';
import { join } from 'node:path';
import { spawnSync, execSync } from 'node:child_process';
import { ensureNotebook, appendTestRow, writeText, today, log } from './util.mjs';

const SEV = ['critical', 'high', 'moderate', 'low', 'info'];
const has = (root, f) => existsSync(join(root, f));
const hasCmd = (c) => { try { execSync(process.platform === 'win32' ? `where ${c}` : `command -v ${c}`, { stdio: 'ignore' }); return true; } catch { return false; } };
const runJson = (cmd, cwd) => {
  const r = spawnSync(cmd, { cwd, shell: true, encoding: 'utf8', maxBuffer: 64 * 1024 * 1024 });
  return { code: r.status, out: r.stdout || '', err: r.stderr || '' };
};

/** npm audit --json (v7+) → { counts, items } */
export function parseNpmAudit(json) {
  const j = typeof json === 'string' ? JSON.parse(json) : json;
  const counts = Object.fromEntries(SEV.map((s) => [s, j?.metadata?.vulnerabilities?.[s] || 0]));
  const items = Object.entries(j?.vulnerabilities || {}).map(([name, v]) => ({
    name, severity: v.severity, range: v.range || '',
    title: (Array.isArray(v.via) ? v.via.find((x) => typeof x === 'object')?.title : '') || '',
    fix: v.fixAvailable === true ? 'npm audit fix' : v.fixAvailable && typeof v.fixAvailable === 'object' ? `upgrade ${v.fixAvailable.name}@${v.fixAvailable.version}${v.fixAvailable.isSemVerMajor ? ' (major)' : ''}` : 'no fix yet',
  }));
  return { counts, items };
}

/** pip-audit -f json → { counts, items } (pip-audit has no severity: every finding counts as "high") */
export function parsePipAudit(json) {
  const j = typeof json === 'string' ? JSON.parse(json) : json;
  const deps = Array.isArray(j) ? j : j.dependencies || [];
  const items = deps.flatMap((d) => (d.vulns || []).map((v) => ({ name: d.name, severity: 'high', range: d.version, title: v.id, fix: v.fix_versions?.length ? `upgrade to ${v.fix_versions[0]}` : 'no fix yet' })));
  const counts = Object.fromEntries(SEV.map((s) => [s, 0]));
  counts.high = items.length;
  return { counts, items };
}

function scanners(root) {
  const list = [];
  if (has(root, 'package.json')) {
    const pm = has(root, 'pnpm-lock.yaml') ? 'pnpm' : has(root, 'yarn.lock') ? 'yarn' : 'npm';
    if (pm === 'npm') list.push({ name: 'npm', cmd: 'npm audit --json', parse: parseNpmAudit });
    else if (pm === 'pnpm') list.push({ name: 'pnpm', cmd: 'pnpm audit --json', parse: parseNpmAudit });
    else list.push({ name: 'yarn', skip: 'run `yarn npm audit` yourself (format differs per Yarn version)' });
  }
  if (has(root, 'requirements.txt') || has(root, 'pyproject.toml')) {
    const venv = ['.venv/Scripts/python.exe', '.venv/bin/python'].find((p) => has(root, p));
    const py = venv ? `"${join(root, venv)}"` : 'python';
    list.push({ name: 'pip-audit', cmd: `${py} -m pip_audit -f json`, parse: parsePipAudit, missing: 'install it: pip install pip-audit (inside the venv)' });
  }
  if (has(root, 'go.mod')) list.push(hasCmd('govulncheck') ? { name: 'govulncheck', cmd: 'govulncheck ./...', text: true } : { name: 'govulncheck', skip: 'go install golang.org/x/vuln/cmd/govulncheck@latest' });
  if (has(root, 'Cargo.toml')) list.push(hasCmd('cargo-audit') ? { name: 'cargo audit', cmd: 'cargo audit', text: true } : { name: 'cargo audit', skip: 'cargo install cargo-audit' });
  if (has(root, 'pubspec.yaml')) list.push({ name: 'dart', skip: 'Dart has no built-in vulnerability audit; check `flutter pub outdated` and pub.dev advisories' });
  return list;
}

export function audit(root, flags = {}) {
  ensureNotebook(root);
  const failOn = SEV.indexOf(flags['fail-on'] && flags['fail-on'] !== true ? flags['fail-on'] : 'high');
  const sections = [];
  let worstFail = false;
  const list = scanners(root);
  if (!list.length) { log('sd audit: no supported manifest found (npm, pnpm, Python, Go, Rust).'); return 0; }

  for (const s of list) {
    if (s.skip) { sections.push(`## ${s.name}\nSkipped: ${s.skip}\n`); log(`  skip  ${s.name}: ${s.skip}`); continue; }
    log(`  run   ${s.cmd}`);
    const r = runJson(s.cmd, root);
    if (s.text) {
      const clean = r.code === 0;
      worstFail ||= !clean;
      sections.push(`## ${s.name}\n${clean ? 'No known vulnerabilities.' : 'Findings (raw):'}\n\n\`\`\`\n${(r.out + r.err).split(/\r?\n/).slice(-60).join('\n')}\n\`\`\`\n`);
      appendTestRow(root, { scope: `audit:${s.name}`, method: `\`${s.cmd}\``, result: clean ? '✅ no known vulnerabilities' : '❌ vulnerabilities found', evidence: `exit ${r.code}; report audits/${today()}.md` });
      continue;
    }
    let parsed;
    try { parsed = s.parse(r.out); } catch {
      const why = /No module named pip_audit/i.test(r.err) ? s.missing : (r.err || r.out).split(/\r?\n/).filter(Boolean)[0] || `exit ${r.code}`;
      sections.push(`## ${s.name}\nCould not run: ${why}\n`);
      log(`  skip  ${s.name}: ${why}`);
      continue;
    }
    const { counts, items } = parsed;
    const total = SEV.reduce((a, k) => a + counts[k], 0);
    const failing = SEV.slice(0, failOn + 1).reduce((a, k) => a + counts[k], 0);
    worstFail ||= failing > 0;
    const summary = SEV.filter((k) => counts[k]).map((k) => `${counts[k]} ${k}`).join(', ') || 'none';
    sections.push(`## ${s.name}\n**${total} known vulnerabilit${total === 1 ? 'y' : 'ies'}:** ${summary}\n\n${items.length ? `| Package | Severity | Issue | Fix |\n|---|---|---|---|\n${items.sort((a, b) => SEV.indexOf(a.severity) - SEV.indexOf(b.severity)).slice(0, 40).map((i) => `| ${i.name} | ${i.severity} | ${String(i.title).replace(/\|/g, '/')} | ${i.fix} |`).join('\n')}` : ''}\n`);
    appendTestRow(root, {
      scope: `audit:${s.name}`, method: `\`${s.cmd}\``,
      result: failing ? `❌ ${summary}` : total ? `✅ ${summary} (below ${SEV[failOn]})` : '✅ no known vulnerabilities',
      evidence: `report audits/${today()}.md`, notes: failing ? `fails on ${SEV[failOn]}+` : '',
    });
    log(`  ${failing ? 'FAIL' : 'ok  '}  ${s.name}: ${summary}`);
  }
  const reportRel = `audits/${today()}.md`;
  writeText(join(root, '.notebook', reportRel), `# Dependency audit (${today()})\n\nFails on: ${SEV[failOn]} and above.\n\n${sections.join('\n')}`);
  log(`Report: .notebook/${reportRel}`);
  return worstFail ? 1 : 0;
}
