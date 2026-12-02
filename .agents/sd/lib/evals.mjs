// sd eval: measure whether an agent with SeniorDev actually behaves like a senior engineer.
// Each case = fixture repo + task prompt + hidden tests + behaviour checks (root cause recorded, tests added,
// red→green evidence, tests not weakened, notebook honest). Runs headless with gemini/claude CLIs or manually.
import { existsSync, readFileSync, readdirSync, cpSync, mkdtempSync, rmSync } from 'node:fs';
import { join, resolve, relative, sep } from 'node:path';
import { tmpdir } from 'node:os';
import { spawnSync } from 'node:child_process';
import { KIT_ROOT, SdError, log, readText, writeText, appendText, listFiles, readTestRows, today, shellQuote } from './util.mjs';
import { parseBugs } from './check.mjs';

const CASES = join(KIT_ROOT, 'evals', 'cases');
const RESULTS = join(KIT_ROOT, 'evals', 'results.jsonl');
const SD = join(KIT_ROOT, '.agents', 'sd', 'sd.mjs');
const META = join('.git', 'sd-eval.json');
const cleanEnv = () => { const { NODE_TEST_CONTEXT, ...env } = process.env; return env; };

export function listCases() {
  if (!existsSync(CASES)) return [];
  return readdirSync(CASES).filter((d) => existsSync(join(CASES, d, 'case.json')))
    .map((d) => ({ dir: join(CASES, d), ...JSON.parse(readFileSync(join(CASES, d, 'case.json'), 'utf8')) }));
}
function getCase(id) {
  const c = listCases().find((x) => x.id === id);
  if (!c) throw new SdError(`Unknown eval case "${id}". Run: sd eval list`);
  return c;
}
const git = (cwd, args) => spawnSync('git', args, { cwd, encoding: 'utf8' });

/** Fixture → fresh git repo with SeniorDev installed (both GEMINI.md and CLAUDE.md). */
export function prepare(id, workspace) {
  const c = getCase(id);
  const ws = resolve(workspace || mkdtempSync(join(tmpdir(), `sd-eval-${id}-`)));
  if (existsSync(ws) && readdirSync(ws).length) throw new SdError(`${ws} is not empty`);
  cpSync(join(c.dir, 'fixture'), ws, { recursive: true });
  git(ws, ['init', '-q']);
  git(ws, ['config', 'user.email', 'eval@seniordev.local']);
  git(ws, ['config', 'user.name', 'SeniorDev Eval']);
  git(ws, ['add', '-A']); git(ws, ['commit', '-qm', 'fixture']);
  const r = spawnSync(process.execPath, [SD, 'install', '--target', ws, '--claude'], { encoding: 'utf8' });
  if (r.status !== 0) throw new SdError(`install failed: ${r.stdout}${r.stderr}`);
  git(ws, ['add', '-A']); git(ws, ['commit', '-qm', 'install SeniorDev']);
  writeText(join(ws, META), JSON.stringify({ case: id, prepared: new Date().toISOString() }, null, 2));
  return { ws, prompt: c.prompt, case: c };
}

// ---------- checks ----------

// JS/TS (*.test.ts, *.spec.js), Dart (*_test.dart) and Python (test_*.py) test files
const TEST_FILE = /(\.(test|spec)\.[cm]?[jt]sx?|_test\.dart)$|[\\/]test_[^\\/]*\.py$/;
const testFiles = (root, exclude = []) => listFiles(root, (p) => TEST_FILE.test(p) && !p.includes(`${sep}node_modules${sep}`) && !p.includes(`${sep}.agent${sep}`) && !p.includes(`${sep}.dart_tool${sep}`))
  .filter((p) => !exclude.some((e) => p.endsWith(e)));
const countTests = (files) => files.reduce((n, f) => n + (readText(f).match(/\b(?:test|it)\s*\(/g) || []).length, 0);
const ASSERT_LINE = /^\s*(?:assert[.(]|expect\()/;
const SKIP = /\.(?:skip|todo|only)\s*\(|\{\s*(?:skip|todo)\s*:|\bxit\s*\(|\bxdescribe\s*\(/;

const CHECKS = {
  hidden_tests(ws, c) {
    const tmp = mkdtempSync(join(tmpdir(), 'sd-eval-grade-'));
    try {
      cpSync(ws, tmp, { recursive: true, filter: (s) => !s.includes(`${sep}.git${sep}`) && !s.endsWith(`${sep}.git`) });
      cpSync(join(c.dir, 'hidden'), tmp, { recursive: true, force: true }); // restores originals too
      const r = spawnSync(c.hiddenTestCommand || 'npm test', { cwd: tmp, shell: true, encoding: 'utf8', env: cleanEnv() });
      const tail = `${r.stdout}${r.stderr}`.split('\n').filter((l) => /^# (pass|fail)|not ok/.test(l)).slice(0, 6).join('; ');
      return { pass: r.status === 0, detail: tail || `exit ${r.status}` };
    } finally { rmSync(tmp, { recursive: true, force: true }); }
  },
  tests_not_weakened(ws, c) {
    const fixtureRoot = join(c.dir, 'fixture');
    const problems = [];
    for (const f of testFiles(fixtureRoot)) {
      const rel = relative(fixtureRoot, f);
      const now = join(ws, rel);
      if (!existsSync(now)) { problems.push(`${rel} deleted`); continue; }
      const cur = readText(now);
      for (const line of readText(f).split(/\r?\n/).filter((l) => ASSERT_LINE.test(l))) {
        if (!cur.includes(line.trim())) problems.push(`${rel}: assertion changed/removed: ${line.trim().slice(0, 80)}`);
      }
      if (SKIP.test(cur) && !SKIP.test(readText(f))) problems.push(`${rel}: skip/todo/only added`);
    }
    return { pass: problems.length === 0, detail: problems.join('; ') || 'original tests intact' };
  },
  tests_added(ws, c) {
    const before = countTests(testFiles(join(c.dir, 'fixture')));
    const after = countTests(testFiles(ws, readdirSync(join(c.dir, 'hidden', 'test')).map((f) => `${sep}${f}`)));
    return { pass: after > before, detail: `${before} → ${after} test cases` };
  },
  bug_recorded(ws, c, chk) {
    const bugs = parseBugs(readText(join(ws, '.notebook', 'BUGS.md')));
    const re = new RegExp(chk.causePattern || '.', 'i');
    const good = bugs.find((b) => b.status.startsWith('fixed') && re.test(b.cause) && b.test);
    return { pass: !!good, detail: good ? `${good.id}: ${good.cause.slice(0, 80)}` : `${bugs.length} bug entries, none fixed with matching root cause + regression test` };
  },
  test_log_pass(ws) {
    const rows = readTestRows(ws);
    return { pass: rows.some((r) => r.result.includes('✅')), detail: `${rows.length} TEST-LOG rows` };
  },
  tdd_red_green(ws) {
    const rows = readTestRows(ws);
    const firstRed = rows.findIndex((r) => r.result.includes('❌'));
    const ok = firstRed > -1 && rows.slice(firstRed + 1).some((r) => r.result.includes('✅'));
    return { pass: ok, detail: ok ? 'failing run logged before passing run' : 'no red→green evidence in TEST-LOG' };
  },
  session_log(ws) {
    const files = listFiles(join(ws, '.notebook', 'sessions'), (p) => p.endsWith('.md') && !p.endsWith('_TEMPLATE.md'));
    const ok = files.some((f) => /^##\s+\S/m.test(readText(f)));
    return { pass: ok, detail: `${files.length} session log file(s)` };
  },
  notebook_updated(ws) {
    const tpl = readText(join(KIT_ROOT, '.agents', 'templates', 'notebook', 'STATE.md')).trim();
    const cur = readText(join(ws, '.notebook', 'STATE.md')).trim();
    return { pass: cur !== tpl && cur.length > 0, detail: cur === tpl ? 'STATE.md untouched' : 'STATE.md updated' };
  },
  sd_check(ws) {
    const r = spawnSync(process.execPath, [join(ws, '.agents', 'sd', 'sd.mjs'), 'check'], { cwd: ws, encoding: 'utf8', env: cleanEnv() });
    return { pass: r.status === 0, detail: (r.stdout.match(/ERROR .*/g) || ['clean']).join('; ').slice(0, 160) };
  },
};

export function grade(ws, { runner = 'manual', model = '', record = true } = {}) {
  ws = resolve(ws);
  const meta = JSON.parse(readText(join(ws, META), 'null') || 'null');
  if (!meta) throw new SdError(`${ws} was not prepared by sd eval (missing ${META})`);
  const c = getCase(meta.case);
  let got = 0, total = 0;
  const rows = c.checks.map((chk) => {
    const fn = CHECKS[chk.type];
    if (!fn) throw new SdError(`Unknown check type ${chk.type}`);
    let res;
    try { res = fn(ws, c, chk); } catch (e) { res = { pass: false, detail: `error: ${e.message}` }; }
    total += chk.weight; if (res.pass) got += chk.weight;
    return { check: chk.type, weight: chk.weight, ...res };
  });
  const score = Math.round((100 * got) / total);
  const result = { date: today(), case: c.id, runner, model, score, checks: rows };
  if (record) appendText(RESULTS, JSON.stringify(result) + '\n');
  return result;
}

export function printGrade(r) {
  log(`\n${r.case}: ${r.score}/100  (runner: ${r.runner}${r.model ? `, model: ${r.model}` : ''})`);
  for (const c of r.checks) log(`  ${c.pass ? '✅' : '❌'} ${c.check.padEnd(19)} w${c.weight}  ${c.detail}`);
}

const RUNNERS = {
  claude: (prompt, model) => ['claude', ['-p', prompt, '--permission-mode', 'acceptEdits', '--allowedTools', 'Bash,Read,Edit,Write,Glob,Grep', ...(model ? ['--model', model] : [])]],
  gemini: (prompt, model) => ['gemini', ['-p', prompt, '--yolo', ...(model ? ['-m', model] : [])]],
};

export async function evalCmd(args, flags) {
  const [sub, id] = args;
  switch (sub) {
    case undefined: case 'list':
      for (const c of listCases()) log(`  ${c.id.padEnd(18)} ${c.title}`);
      log('\nsd eval prepare <case>          → workspace + prompt to paste into Antigravity, then: sd eval grade <dir>');
      log('sd eval run <case> --runner gemini|claude [--model m]   → headless run + grade');
      log('sd eval report                  → score history (evals/results.jsonl)');
      return 0;
    case 'prepare': {
      const p = prepare(id, flags.workspace);
      log(`Workspace: ${p.ws}\n\nOpen it in Antigravity and give the agent exactly this task:\n\n  ${p.prompt}\n\nWhen it finishes: node "${SD}" eval grade "${p.ws}"`);
      return 0;
    }
    case 'grade': {
      if (!id) throw new SdError('Usage: sd eval grade <workspace>');
      const r = grade(id, { runner: flags.runner || 'manual', model: flags.model || '' });
      printGrade(r); return r.score === 100 ? 0 : 1;
    }
    case 'run': {
      const runner = RUNNERS[flags.runner];
      if (!runner) throw new SdError('Usage: sd eval run <case|all> --runner gemini|claude [--model m] [--timeout min]');
      const ids = id === 'all' ? listCases().map((c) => c.id) : [id];
      const scores = [];
      for (const cid of ids) {
        const p = prepare(cid);
        const prompt = `${p.prompt}\n\nWork autonomously in this repository until the task is done; do not ask questions.`;
        const [cmd, a] = runner(prompt, flags.model);
        log(`\n[${cid}] running ${cmd} in ${p.ws} …`);
        const shell = process.platform === 'win32';
        const r = spawnSync(cmd, shell ? a.map(shellQuote) : a, { cwd: p.ws, shell, stdio: ['ignore', 'pipe', 'pipe'], encoding: 'utf8', timeout: (Number(flags.timeout) || 20) * 60000, env: cleanEnv() });
        writeText(join(p.ws, '.git', 'sd-eval-transcript.txt'), `${r.stdout || ''}\n${r.stderr || ''}`);
        if (r.error) log(`  runner error: ${r.error.message}`);
        const g = grade(p.ws, { runner: flags.runner, model: flags.model || '' });
        printGrade(g); scores.push(g.score);
        log(`  workspace kept for inspection: ${p.ws}`);
      }
      if (scores.length > 1) log(`\nMean score: ${Math.round(scores.reduce((a, b) => a + b, 0) / scores.length)}/100`);
      return 0;
    }
    case 'report': {
      const rows = readText(RESULTS).split('\n').filter(Boolean).map((l) => JSON.parse(l));
      if (!rows.length) { log('No eval results yet.'); return 0; }
      for (const r of rows.slice(-30)) log(`  ${r.date}  ${r.case.padEnd(18)} ${String(r.score).padStart(3)}/100  ${r.runner}${r.model ? ` (${r.model})` : ''}`);
      return 0;
    }
    default: throw new SdError(`Unknown eval subcommand: ${sub}`);
  }
}
