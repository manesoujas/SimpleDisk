#!/usr/bin/env node
// sd: the SeniorDev command-line tool. Zero dependencies; needs Node 18+.
// Run from a project:   node .agents/sd/sd.mjs <command>
import { parseArgs, findProjectRoot, SdError, VERSION, KIT_ROOT, log } from './lib/util.mjs';

const HELP = `sd ${VERSION}: SeniorDev engineering notebook & tooling

Notebook
  init                         create .notebook/ from templates (never overwrites)
  test [--scope s] -- <cmd>    run a check, stream output, log the REAL result to TEST-LOG.md
  check [--staged|--since ref] [--strict]  verify the notebook is current and honest (exit 1 on errors)
  bug "<symptom>" [--reproduce --cause --fix --test --status]   new BUG-### entry
  bug --id BUG-003 --status fixed --cause .. --test ..          update an entry
  adr "<title>" --context .. --decision .. --alternatives .. --consequences ..
  learn "<Always X because Y>" [--section ..] [--source BUG-003] [--global [--tags a,b]]
                               --global also saves it to shared memory for ALL your projects
  share "<text>" | --all       promote existing LEARNINGS.md lines to shared memory
  shared [--all]               shared lessons relevant to this project (--all: every one)
  log "<title>" --intent .. --actions .. --result .. --next ..   session log entry
  state                        stamp STATE.md with the current date/time
  search "<query>" [--limit 8] BM25 search across the whole notebook
  context                      compact notebook summary (used by /start and SessionStart hook)

Project tooling
  detect [--write] [--verify]  detect stack + commands; fill PROJECT.md; optionally run & log them
  shot <url> [--widths 375,768,1440] [--name page] [--channel msedge|chrome]
                               [--baseline] save as baseline; later runs show visual % change + diff image
                               [--perf-budget] fail on LCP>2.5s or CLS>0.1 (always reported)
                               screenshots + console errors + axe a11y report → .notebook/screenshots/
  dashboard [--open|--serve]   build .notebook/dashboard.html (state, test trend, bugs, ADRs)
  pr [--base main]             PR description from commits + TEST-LOG + bugs + ADRs → .notebook/pr.md
  changelog [--since ref] [--version x.y.z] [--write]   grouped by Conventional Commit type
  audit [--fail-on high]       dependency vulnerability scan (npm/pnpm, pip-audit, Go, Rust) → report + TEST-LOG
  deploy [--no-shot]           Vercel PREVIEW deploy → HTTP check → screenshots → TEST-LOG
  deploy --prod --confirm      production deploy (agents: only after the user explicitly says yes)
  hooks install [--git] [--antigravity] [--claude]   install enforcement hooks
  hooks status                 are hooks installed, and has Antigravity really fired them?
  ci [--review]                add GitHub Actions workflow (notebook check, optional AI review)
  mcp add <context7|playwright|github|notebook> [--antigravity] [--claude] [--config path]
  mcp list                     show configured MCP servers
  mcp-serve                    run the notebook MCP server over stdio

All projects
  portfolio [--open|--serve] [--prune]   one page for every SeniorDev project (~/.seniordev/portfolio.html)
  sync init <private-git-url>  turn shared memory into a git repo (one time per PC)
  sync                         pull + push shared lessons so every PC has them

Kit (run from the SeniorDev kit checkout)
  install --target <dir> [--claude] [--force] [--dry-run]   install / re-install into a project
  update  --target <dir> [--claude]                          update; never clobbers local edits
  global [--dry-run]                                         skills → ~/.agents/skills, GEMINI.md block
  new <recipe> <dir> [--dry-run]                             scaffold a starter (sd new --list)
  eval list | prepare <case> [--workspace dir] | run <case> --runner gemini|claude | grade <dir>
`;

async function main() {
  const [cmd, ...rest] = process.argv.slice(2);
  const a = parseArgs(rest);
  const root = a.flags.root ? a.flags.root : findProjectRoot();
  // Remember every project sd is used in, for the all-projects portfolio (never fails the command).
  if (cmd && !['help', '--help', '-h', 'version', '--version', 'portfolio', 'sync', 'eval', 'new', 'global'].includes(cmd)) {
    try { (await import('./lib/portfolio.mjs')).registerProject(a.flags.target && (cmd === 'install' || cmd === 'update') ? (await import('node:path')).resolve(a.flags.target) : root); } catch { /* best effort */ }
  }

  switch (cmd) {
    case undefined: case 'help': case '--help': case '-h': log(HELP); return 0;
    case 'version': case '--version': log(VERSION); return 0;

    case 'init': {
      const { existsSync, cpSync } = await import('node:fs');
      const { join } = await import('node:path');
      const nb = join(root, '.notebook');
      if (existsSync(nb)) { log(`.notebook/ already exists in ${root}`); return 0; }
      cpSync(join(KIT_ROOT, '.agents', 'templates', 'notebook'), nb, { recursive: true });
      log(`created ${nb}`); return 0;
    }
    case 'test': {
      const { runTest } = await import('./lib/testrun.mjs');
      const r = await runTest(root, { scope: a.flags.scope, notes: a.flags.notes, cmd: a.rest, quiet: !!a.flags.quiet });
      return r.code === 0 ? 0 : r.code || 1;
    }
    case 'check': {
      const { check } = await import('./lib/check.mjs');
      const r = check(root, { staged: !!a.flags.staged, strict: !!a.flags.strict, since: typeof a.flags.since === 'string' ? a.flags.since : null });
      for (const i of r.info) log(`  info  ${i}`);
      for (const w of r.warnings) log(`  warn  ${w}`);
      for (const e of r.errors) log(`  ERROR ${e}`);
      log(r.errors.length ? `\nsd check: ${r.errors.length} error(s)` : `sd check: OK (${r.warnings.length} warning(s))`);
      return r.errors.length ? 1 : 0;
    }
    case 'bug': { const m = await import('./lib/entries.mjs'); log(m.addBug(root, a._.join(' '), a.flags)); return 0; }
    case 'adr': { const m = await import('./lib/entries.mjs'); log(m.addAdr(root, a._.join(' '), a.flags)); return 0; }
    case 'learn': { const m = await import('./lib/entries.mjs'); log(m.addLearning(root, a._.join(' '), a.flags)); return 0; }
    case 'log': { const m = await import('./lib/entries.mjs'); log(m.addLog(root, a._.join(' '), a.flags)); return 0; }
    case 'share': {
      const m = await import('./lib/shared.mjs');
      const res = m.shareFromProject(root, a.flags.all ? true : a._.join(' '), { tags: a.flags.tags });
      for (const r of res) log(r.added ? `shared: ${r.line}` : `already shared: ${r.line}`);
      log(`Shared memory: ${m.sharedFile()}`);
      return 0;
    }
    case 'shared': {
      const m = await import('./lib/shared.mjs');
      const rel = a.flags.all ? m.readShared() : m.relevantShared(root, Number(a.flags.limit) || 50);
      if (!rel.length) { log(`No shared lessons${a.flags.all ? '' : ' match this project'} yet (${m.sharedFile()})`); return 0; }
      for (const l of rel) log(`- ${l.text}  [${l.tags.join(', ')}] (from ${l.project}, ${l.date})`);
      return 0;
    }
    case 'state': { const m = await import('./lib/entries.mjs'); m.touchState(root); log('STATE.md stamped'); return 0; }
    case 'search': {
      const { search } = await import('./lib/search.mjs');
      const hits = search(root, a._.join(' '), Number(a.flags.limit) || 8);
      if (!hits.length) { log('no matches'); return 0; }
      for (const h of hits) log(`${h.score.toFixed(2).padStart(6)}  ${h.file}:${h.line}  ${h.title}`);
      return 0;
    }
    case 'context': { const { context } = await import('./lib/search.mjs'); log(context(root)); return 0; }

    case 'detect': {
      const m = await import('./lib/detect.mjs');
      const d = m.detect(root);
      log(m.formatDetection(d));
      if (a.flags.verify) await m.verify(root, d);
      if (a.flags.write) { m.writeProject(root, d); log('PROJECT.md updated'); }
      return 0;
    }
    case 'shot': { const m = await import('./lib/shot.mjs'); return m.shot(root, a._[0], a.flags); }
    case 'dashboard': { const m = await import('./lib/dashboard.mjs'); return m.dashboard(root, a.flags); }
    case 'deploy': { const m = await import('./lib/deploy.mjs'); return m.deploy(root, a.flags); }
    case 'audit': { const m = await import('./lib/audit.mjs'); return m.audit(root, a.flags); }
    case 'pr': { const m = await import('./lib/release.mjs'); return m.prCmd(root, a.flags); }
    case 'changelog': { const m = await import('./lib/release.mjs'); return m.changelogCmd(root, a.flags); }
    case 'portfolio': { const m = await import('./lib/portfolio.mjs'); return m.portfolio(a.flags); }
    case 'sync': { const m = await import('./lib/portfolio.mjs'); return m.syncCmd(a._, a.flags); }
    case 'hooks': { const m = await import('./lib/hooks.mjs'); return m.hooksCmd(root, a._[0], a.flags); }
    case 'hook': { const m = await import('./lib/hooks.mjs'); return m.hookEvent(root, a._[0], a.flags); }
    case 'ci': { const m = await import('./lib/hooks.mjs'); return m.addCi(root, a.flags); }
    case 'mcp': { const m = await import('./lib/mcp-presets.mjs'); return m.mcpCmd(root, a._, a.flags); }
    case 'mcp-serve': { const m = await import('./lib/mcp-server.mjs'); return m.serve(root); }

    case 'install': case 'update': {
      const m = await import('./lib/install.mjs');
      if (!a.flags.target) throw new SdError(`Usage: sd ${cmd} --target <project dir> [--claude]`);
      const r = m.sync(a.flags.target, { claude: !!a.flags.claude, force: !!a.flags.force, dryRun: !!a.flags['dry-run'] });
      m.printReport(r, a.flags['dry-run'] ? `${cmd} (dry run)` : cmd);
      if (!a.flags['dry-run']) log('Next: open the project in Antigravity and type /start');
      return 0;
    }
    case 'global': {
      const m = await import('./lib/install.mjs');
      const r = m.installGlobal({ home: a.flags.home || undefined, dryRun: !!a.flags['dry-run'] });
      m.printReport(r, 'global skills'); log(`~/.gemini/GEMINI.md: ${r.gemini}`);
      return 0;
    }
    case 'new': { const m = await import('./lib/starters.mjs'); return m.newCmd(a._, a.flags); }
    case 'eval': { const m = await import('./lib/evals.mjs'); return m.evalCmd(a._, a.flags); }
    default:
      log(`Unknown command: ${cmd}\n`); log(HELP); return 2;
  }
}

main().then((code) => { process.exitCode = code ?? 0; }).catch((e) => {
  if (e instanceof SdError) { console.error(`sd: ${e.message}`); process.exitCode = 2; }
  else { console.error(e); process.exitCode = 1; }
});
