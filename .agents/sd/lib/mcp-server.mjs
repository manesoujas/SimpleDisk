// sd mcp-serve: a zero-dependency MCP server (stdio, JSON-RPC 2.0, newline-delimited) exposing the notebook.
// Lets Antigravity / Claude / any MCP client search and write the notebook through tools instead of raw file edits.
import { createInterface } from 'node:readline';
import { existsSync } from 'node:fs';
import { join } from 'node:path';
import { VERSION, readTestRows, output } from './util.mjs';
import { search, context } from './search.mjs';
import { check } from './check.mjs';
import { addBug, addAdr, addLearning, addLog } from './entries.mjs';
import { runTest } from './testrun.mjs';

const str = (description) => ({ type: 'string', description });

export const TOOLS = [
  { name: 'notebook_context', description: 'Compact summary of the project notebook: current state, open bugs, last test runs, recent learnings. Call at the start of work.', inputSchema: { type: 'object', properties: {} } },
  { name: 'notebook_search', description: 'Search all notebook entries (bugs, decisions, learnings, test log, sessions) with BM25 ranking. Use before debugging ("have we seen this error?") or deciding.', inputSchema: { type: 'object', properties: { query: str('Words to search for'), limit: { type: 'number', description: 'Max results (default 8)' } }, required: ['query'] } },
  { name: 'notebook_check', description: 'Check that the notebook is current and honest (fixed bugs have root cause + regression test, notebook updated with code, no secrets).', inputSchema: { type: 'object', properties: {} } },
  { name: 'notebook_recent_tests', description: 'The most recent TEST-LOG rows.', inputSchema: { type: 'object', properties: { limit: { type: 'number', description: 'Rows (default 10)' } } } },
  { name: 'run_tests', description: 'Run a verification command in the project, and log its REAL result (exit code, pass/fail counts) to TEST-LOG.md. Prefer this over running tests directly.', inputSchema: { type: 'object', properties: { command: str('Full command line, e.g. "npm test -- auth"'), scope: str('Short label, e.g. "auth unit"'), notes: str('Optional note') }, required: ['command'] } },
  { name: 'add_bug', description: 'Open a new BUG entry, or update one by id (e.g. mark fixed with root cause and regression test).', inputSchema: { type: 'object', properties: { symptom: str('One-line symptom (new bug)'), id: str('Existing id to update, e.g. BUG-003'), reproduce: str('Exact steps or failing test'), cause: str('Root cause with file:line'), fix: str('What changed'), test: str('Regression test name/path'), status: str('open | fixed | wont-fix') } } },
  { name: 'add_decision', description: 'Record an architecture/design decision (ADR).', inputSchema: { type: 'object', properties: { title: str('Decision title'), context: str('Forces at play'), decision: str('What was chosen'), alternatives: str('What else was considered'), consequences: str('Trade-offs, when to revisit') }, required: ['title', 'decision'] } },
  { name: 'add_learning', description: 'Record a reusable lesson as a rule: "Always/Never X because Y".', inputSchema: { type: 'object', properties: { rule: str('The rule'), section: str('Codebase | Tooling | Process'), source: str('e.g. BUG-007'), global: { type: 'boolean', description: 'Also save to shared memory so ALL projects on this PC learn it (use for lessons not specific to this codebase)' } }, required: ['rule'] } },
  { name: 'log_session', description: "Append an entry to today's session log.", inputSchema: { type: 'object', properties: { title: str('Short title'), intent: str('Goal and why'), actions: str('Files/commands'), result: str('What happened, with evidence'), next: str('Next step') }, required: ['title'] } },
];

for (const tool of TOOLS) {
  tool.inputSchema.properties.project = str('Absolute path of the project/workspace (defaults to the server working directory)');
}

const text = (t) => ({ content: [{ type: 'text', text: t }] });

export async function callTool(root, name, args = {}) {
  if (args.project) {
    if (!existsSync(join(args.project, '.notebook'))) throw new Error(`No .notebook/ in ${args.project}. Run: node .agents/sd/sd.mjs init`);
    root = args.project;
  }
  switch (name) {
    case 'notebook_context': return text(context(root));
    case 'notebook_search': {
      const hits = search(root, String(args.query || ''), Number(args.limit) || 8);
      return text(hits.length ? hits.map((h) => `${h.file}:${h.line} (score ${h.score.toFixed(2)})\n${h.text.trim().slice(0, 600)}`).join('\n\n---\n\n') : 'No matches.');
    }
    case 'notebook_check': {
      const r = check(root);
      return text([...r.errors.map((e) => `ERROR ${e}`), ...r.warnings.map((w) => `warn ${w}`), ...r.info.map((i) => `info ${i}`)].join('\n') || 'OK');
    }
    case 'notebook_recent_tests': {
      const rows = readTestRows(root).slice(-(Number(args.limit) || 10));
      return text(rows.map((r) => `${r.date} | ${r.scope} | ${r.method} | ${r.result} | ${r.evidence}`).join('\n') || 'No test runs logged yet.');
    }
    case 'run_tests': {
      const r = await runTest(root, { cmd: [String(args.command)], scope: args.scope, notes: args.notes || '', quiet: true });
      const last = readTestRows(root).at(-1);
      return { ...text(`${last.result} (${last.evidence})`), isError: !r.ok };
    }
    case 'add_bug': return text(addBug(root, args.symptom || '', args));
    case 'add_decision': return text(addAdr(root, args.title, args));
    case 'add_learning': return text(addLearning(root, args.rule, args));
    case 'log_session': return text(`logged to ${addLog(root, args.title, args)}`);
    default: throw Object.assign(new Error(`Unknown tool: ${name}`), { code: -32602 });
  }
}

/** Handle one JSON-RPC message; returns a response object or null for notifications. */
export async function handle(root, msg) {
  const { id, method, params } = msg;
  const reply = (result) => ({ jsonrpc: '2.0', id, result });
  const fail = (code, message) => ({ jsonrpc: '2.0', id, error: { code, message } });
  if (id === undefined || id === null) return null; // notification (e.g. notifications/initialized)
  try {
    switch (method) {
      case 'initialize':
        return reply({
          protocolVersion: params?.protocolVersion || '2025-06-18',
          capabilities: { tools: {} },
          serverInfo: { name: 'seniordev-notebook', version: VERSION },
          instructions: 'Engineering notebook for this project. Call notebook_context first; log every verification with run_tests; record bugs, decisions and learnings as you work.',
        });
      case 'ping': return reply({});
      case 'tools/list': return reply({ tools: TOOLS });
      case 'tools/call':
        try { return reply(await callTool(root, params?.name, params?.arguments || {})); }
        catch (e) { return e.code === -32602 ? fail(-32602, e.message) : reply({ ...text(`Error: ${e.message}`), isError: true }); }
      default: return fail(-32601, `Method not found: ${method}`);
    }
  } catch (e) { return fail(-32603, e.message); }
}

export function serve(root) {
  // Logs go to stderr: stdout is reserved for protocol messages.
  if (!existsSync(join(root, '.notebook'))) console.error(`[seniordev-notebook] warning: no .notebook/ in ${root}`);
  output.toStderr = true; // stdout carries JSON-RPC only
  const rl = createInterface({ input: process.stdin });
  let chain = Promise.resolve();
  rl.on('line', (line) => {
    if (!line.trim()) return;
    chain = chain.then(async () => {
      let msg;
      try { msg = JSON.parse(line); } catch { process.stdout.write(JSON.stringify({ jsonrpc: '2.0', id: null, error: { code: -32700, message: 'Parse error' } }) + '\n'); return; }
      const res = await handle(root, msg);
      if (res) process.stdout.write(JSON.stringify(res) + '\n');
    });
  });
  return new Promise((resolveP) => rl.on('close', () => { chain.then(() => resolveP(0)); }));
}
