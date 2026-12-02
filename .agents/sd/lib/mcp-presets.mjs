// sd mcp add|list|remove: one-command MCP setup for Antigravity (global ~/.gemini/config/mcp_config.json)
// and Claude Code (project .mcp.json). Merges; never overwrites an existing entry unless --force; backs up first.
import { existsSync, copyFileSync } from 'node:fs';
import { join } from 'node:path';
import { homedir } from 'node:os';
import { readText, writeText, SdError, log, today, SD_DIR } from './util.mjs';

export const PRESETS = {
  context7: {
    about: 'Up-to-date, version-specific library docs (stops the agent guessing APIs from memory)',
    entry: () => ({ command: 'npx', args: ['-y', '@upstash/context7-mcp'] }),
  },
  playwright: {
    about: 'Browser automation and testing (Antigravity also has its own built-in browser)',
    entry: () => ({ command: 'npx', args: ['@playwright/mcp@latest'] }),
  },
  github: {
    about: "GitHub issues, PRs, reviews and Actions via GitHub's hosted MCP server",
    entry: (target) => (target === 'claude'
      ? { type: 'http', url: 'https://api.githubcopilot.com/mcp/', headers: { Authorization: 'Bearer ${GITHUB_PAT}' } }
      : { serverUrl: 'https://api.githubcopilot.com/mcp/', headers: { Authorization: 'Bearer YOUR_GITHUB_PAT' } }),
    after: (target) => (target === 'claude'
      ? 'Set the GITHUB_PAT environment variable to a GitHub token yourself (Claude Code expands ${GITHUB_PAT}).'
      : 'Open the config file and replace YOUR_GITHUB_PAT with your own GitHub token yourself, then restart Antigravity.'),
  },
  notebook: {
    about: 'This project\'s SeniorDev engineering notebook as MCP tools (search, run_tests, add_bug, ...)',
    entry: (target) => (target === 'claude'
      ? { command: 'node', args: ['.agents/sd/sd.mjs', 'mcp-serve'] }
      : { command: 'node', args: [join(SD_DIR, 'sd.mjs'), 'mcp-serve'] }),
    after: (target) => (target === 'claude' ? '' : 'Antigravity MCP config is global: notebook tools accept a "project" argument (the workspace path).'),
  },
};

export function configPath(target, root, flags = {}) {
  if (flags.config && flags.config !== true) return flags.config;
  if (target === 'claude') return join(root, '.mcp.json');
  return join(flags.home && flags.home !== true ? flags.home : homedir(), '.gemini', 'config', 'mcp_config.json');
}

function load(p) {
  const t = readText(p).trim();
  if (!t) return { mcpServers: {} };
  try { const j = JSON.parse(t); j.mcpServers ||= {}; return j; } catch { throw new SdError(`${p} is not valid JSON; fix it first (nothing was changed)`); }
}

export function addServers(names, target, root, flags = {}) {
  const p = configPath(target, root, flags);
  const cfg = load(p);
  const notes = [];
  for (const n of names) {
    const preset = PRESETS[n];
    if (!preset) throw new SdError(`Unknown preset "${n}". Available: ${Object.keys(PRESETS).join(', ')}`);
    const key = n === 'notebook' ? 'seniordev-notebook' : n;
    if (cfg.mcpServers[key] && !flags.force) { notes.push(`skip  ${key} (already configured; --force to replace)`); continue; }
    cfg.mcpServers[key] = preset.entry(target);
    notes.push(`add   ${key}: ${preset.about}`);
    const after = preset.after?.(target);
    if (after) notes.push(`      → ${after}`);
  }
  if (existsSync(p)) copyFileSync(p, `${p}.bak-${today()}`);
  writeText(p, JSON.stringify(cfg, null, 2) + '\n');
  return { path: p, notes };
}

export function mcpCmd(root, args, flags) {
  const [sub, ...names] = args;
  const targets = [flags.claude ? 'claude' : null, flags.antigravity || !flags.claude ? 'antigravity' : null].filter(Boolean);
  if (sub === 'list') {
    for (const t of targets) {
      const p = configPath(t, root, flags);
      const servers = existsSync(p) ? Object.keys(load(p).mcpServers) : [];
      log(`${t} (${p}): ${servers.length ? servers.join(', ') : 'none'}`);
    }
    log(`\nPresets: ${Object.entries(PRESETS).map(([k, v]) => `\n  ${k.padEnd(11)} ${v.about}`).join('')}`);
    return 0;
  }
  if (sub === 'remove') {
    for (const t of targets) {
      const p = configPath(t, root, flags);
      if (!existsSync(p)) continue;
      const cfg = load(p);
      for (const n of names) delete cfg.mcpServers[n === 'notebook' ? 'seniordev-notebook' : n];
      writeText(p, JSON.stringify(cfg, null, 2) + '\n');
      log(`removed ${names.join(', ')} from ${p}`);
    }
    return 0;
  }
  if (sub !== 'add' || !names.length) throw new SdError('Usage: sd mcp add <context7|playwright|github|notebook ...> [--antigravity] [--claude] [--force]\n       sd mcp list | sd mcp remove <name>');
  for (const t of targets) {
    const r = addServers(names, t, root, flags);
    log(`${t}: ${r.path}`);
    for (const n of r.notes) log(`  ${n}`);
  }
  log('Restart Antigravity (or reload MCP servers) to pick up changes.');
  return 0;
}
