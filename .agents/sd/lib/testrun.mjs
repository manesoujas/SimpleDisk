// sd test -- <command>: run a verification command, stream its output, and log the real result.
import { spawn } from 'node:child_process';
import { join } from 'node:path';
import { existsSync, statSync, readFileSync } from 'node:fs';
import { appendTestRow, ensureNotebook, writeText, today, nowHM, SdError, log, shellQuote } from './util.mjs';

/** Extract pass/fail/skip counts from common test-runner summaries. Returns null fields if unknown. */
export function parseCounts(output) {
  const text = output.replace(/\x1b\[[0-9;]*m/g, ''); // strip ANSI colours
  const last = (re) => { let v = null; for (const m of text.matchAll(re)) v = Number(m[1]); return v; };
  let passed = last(/^# pass (\d+)/gm); // node --test (TAP)
  let failed = last(/^# fail (\d+)/gm);
  let skipped = last(/^# skipped (\d+)/gm);
  // flutter test / dart test compact reporter: "00:04 +12 ~1 -2: Some tests failed."
  const dart = [...text.matchAll(/\+(\d+)(?: ~(\d+))?(?: -(\d+))?: (?:All tests passed|Some tests failed)/g)].at(-1);
  if (passed === null && dart) {
    passed = Number(dart[1]);
    skipped = dart[2] ? Number(dart[2]) : null;
    failed = dart[3] ? Number(dart[3]) : 0;
  }
  if (passed === null) passed = last(/(\d+)\s+(?:passed|passing)\b/gi);
  if (failed === null) failed = last(/(\d+)\s+(?:failed|failing)\b/gi);
  if (skipped === null) skipped = last(/(\d+)\s+(?:skipped|pending|todo)\b/gi);
  if (passed === null && failed === null) {
    // go test: count package lines
    const ok = (text.match(/^ok\s+\S+/gm) || []).length;
    const fail = (text.match(/^(?:FAIL|--- FAIL)/gm) || []).length;
    if (ok || fail) { passed = ok; failed = fail; }
  }
  return { passed, failed, skipped };
}

export function summarize({ code, ms, counts }) {
  const parts = [`exit ${code}`, `${(ms / 1000).toFixed(1)}s`];
  const c = [];
  if (counts.passed !== null) c.push(`${counts.passed} passed`);
  if (counts.failed !== null) c.push(`${counts.failed} failed`);
  if (counts.skipped) c.push(`${counts.skipped} skipped`);
  const ok = code === 0 && !(counts.failed > 0);
  const result = `${ok ? '✅' : '❌'} ${c.length ? c.join(' / ') : ok ? 'pass' : 'fail'}`;
  return { ok, result, evidence: parts.join(', ') };
}

export async function runTest(root, { scope, notes = '', cmd, quiet = false }) {
  if (!cmd.length) throw new SdError('Usage: sd test [--scope name] [--notes "..."] -- <command...>');
  ensureNotebook(root);
  // One argument = a full command line the user already quoted; several = quote each for the shell.
  const commandStr = cmd.length === 1 ? cmd[0] : cmd.map(shellQuote).join(' ');
  const started = Date.now();
  let output = '';
  const code = await new Promise((resolveP) => {
    const child = spawn(commandStr, { cwd: root, shell: true, env: { ...process.env, FORCE_COLOR: '0' } });
    const onData = (stream) => (d) => { output += d; if (!quiet) stream.write(d); };
    child.stdout.on('data', onData(process.stdout));
    child.stderr.on('data', onData(process.stderr));
    child.on('close', (c) => resolveP(c ?? 1));
    child.on('error', (e) => { output += String(e); resolveP(127); });
  });
  const ms = Date.now() - started;
  const counts = parseCounts(output);
  const { ok, result, evidence: ev } = summarize({ code, ms, counts });
  const coverage = parseCoverage(output) ?? lcovCoverage(root, started);
  const evidence = coverage === null ? ev : `${ev}, coverage ${coverage}%`;

  // Keep the tail of the output as evidence (never the whole log).
  const tail = output.split(/\r?\n/).slice(-120).join('\n');
  const slug = (scope || cmd[0]).replace(/[^a-z0-9]+/gi, '-').slice(0, 40);
  const logRel = `runs/${today()}-${nowHM().replace(':', '')}-${slug}.log`;
  writeText(join(root, '.notebook', logRel), `$ ${commandStr}\n# ${result} (${evidence})\n\n${tail}\n`);

  appendTestRow(root, {
    scope: scope || cmd.slice(0, 2).join(' '),
    method: `\`${commandStr}\``,
    result,
    evidence: `${evidence}; log ${logRel}`,
    notes,
  });
  log(`\n[sd] ${result} (${evidence}); logged to .notebook/TEST-LOG.md`);
  return { code, ok, counts, coverage };
}

/** Overall line/statement coverage % from common reporters, or null. */
export function parseCoverage(output) {
  const text = output.replace(/\x1b\[[0-9;]*m/g, '');
  const pick = (re) => { const all = [...text.matchAll(re)]; return all.length ? Number(all.at(-1)[1]) : null; };
  // Istanbul text table (Vitest/Jest/c8) and node --experimental-test-coverage: "All files | 85.3 | ..."
  let pct = pick(/^[#\s]*all files\s*\|\s*([\d.]+)/gim);
  // pytest-cov: "TOTAL    120     12    90%"  (optionally with branch columns)
  if (pct === null) pct = pick(/^TOTAL(?:\s+\d+){2,4}\s+([\d.]+)%/gm);
  // cargo tarpaulin: "85.30% coverage, 120/140 lines covered"
  if (pct === null) pct = pick(/([\d.]+)% coverage,/g);
  // go test -cover: "coverage: 85.3% of statements" per package → average
  if (pct === null) {
    const go = [...text.matchAll(/coverage:\s*([\d.]+)% of statements/g)].map((m) => Number(m[1]));
    if (go.length) pct = go.reduce((a, b) => a + b, 0) / go.length;
  }
  return pct === null || Number.isNaN(pct) ? null : Math.round(pct * 10) / 10;
}

/** Flutter/others write lcov only: read coverage/lcov.info if this run produced it. */
function lcovCoverage(root, since) {
  const p = join(root, 'coverage', 'lcov.info');
  try {
    if (!existsSync(p) || statSync(p).mtimeMs < since - 1000) return null;
    let hit = 0, found = 0;
    for (const line of readFileSync(p, 'utf8').split(/\r?\n/)) {
      if (line.startsWith('LH:')) hit += Number(line.slice(3));
      else if (line.startsWith('LF:')) found += Number(line.slice(3));
    }
    return found ? Math.round((1000 * hit) / found) / 10 : null;
  } catch { return null; }
}
