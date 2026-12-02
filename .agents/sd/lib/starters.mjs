// sd new <recipe> <dir>: scaffold with the OFFICIAL generator (so it never goes stale), then layer on
// tests, E2E, CI, git hooks and the engineering notebook, so a project starts at a senior standard on day one.
import { existsSync, readdirSync, cpSync, rmSync } from 'node:fs';
import { join, resolve, basename } from 'node:path';
import { spawnSync, execSync } from 'node:child_process';
import { KIT_ROOT, SdError, log, shellQuote } from './util.mjs';

const OVERLAYS = join(KIT_ROOT, 'starters');
const hasCmd = (c) => { try { execSync(process.platform === 'win32' ? `where ${c}` : `command -v ${c}`, { stdio: 'ignore' }); return true; } catch { return false; } };
/** The venv's interpreter. Layout differs: python.org → Scripts/python.exe, MSYS2/Linux/macOS → bin/python(.exe). */
export function venvPython(dir) {
  for (const rel of ['.venv/Scripts/python.exe', '.venv/bin/python.exe', '.venv/bin/python']) if (existsSync(join(dir, rel))) return join(dir, rel);
  return join(dir, process.platform === 'win32' ? '.venv/Scripts/python.exe' : '.venv/bin/python');
}
const VENV_PY = '<venv-python>'; // resolved when the step runs (the venv does not exist yet when steps are planned)

const JS_TEST_DEPS = 'vitest @vitejs/plugin-react jsdom @testing-library/react @testing-library/jest-dom @testing-library/user-event @playwright/test playwright-core axe-core';
const jsScripts = (extra = []) => [
  ['npm', ['pkg', 'set', 'scripts.test=vitest run', 'scripts.test:watch=vitest', 'scripts.e2e=playwright test', 'scripts.typecheck=tsc --noEmit', ...extra]],
];

export const RECIPES = {
  nextjs: {
    about: 'Next.js (App Router, TypeScript, Tailwind, ESLint) + Vitest + Testing Library + Playwright',
    overlay: 'web-ts',
    steps: (name) => [
      ['npx', ['--yes', 'create-next-app@latest', name, '--typescript', '--eslint', '--tailwind', '--app', '--src-dir', '--import-alias', '@/*', '--use-npm', '--no-turbopack', '--skip-install'], { cwd: '..' }],
      ['npm', ['install']],
      ['npm', ['install', '-D', ...JS_TEST_DEPS.split(' ')]],
      ...jsScripts(),
    ],
    appUrl: 'http://localhost:3000',
    devCmd: 'npm run dev',
  },
  'vite-react': {
    about: 'Vite + React + TypeScript + Vitest + Testing Library + Playwright',
    overlay: 'web-ts',
    steps: (name) => [
      ['npm', ['create', 'vite@latest', name, '--', '--template', 'react-ts'], { cwd: '..' }],
      ['npm', ['install']],
      ['npm', ['install', '-D', ...JS_TEST_DEPS.split(' ')]],
      ...jsScripts(),
    ],
    appUrl: 'http://localhost:5173',
    devCmd: 'npm run dev',
  },
  fastapi: {
    about: 'FastAPI + pydantic + pytest + httpx + ruff + mypy (uv if installed, else venv + pip)',
    overlay: 'fastapi',
    steps: () => (hasCmd('uv')
      ? [['uv', ['init', '--app', '--no-readme', '.']], ['uv', ['add', 'fastapi[standard]', 'pydantic-settings']], ['uv', ['add', '--dev', 'pytest', 'httpx', 'ruff', 'mypy']]]
      // Windows: prefer the official py launcher (MSYS2/Cygwin pythons lack prebuilt wheels and fail to compile).
      : [process.platform === 'win32' && hasCmd('py') ? ['py', ['-3', '-m', 'venv', '.venv']] : ['python', ['-m', 'venv', '.venv']], [VENV_PY, ['-m', 'pip', 'install', '-q', '-r', 'requirements.txt', '-r', 'requirements-dev.txt']]]),
    preOverlay: true,
    appUrl: 'http://localhost:8000/docs',
    devCmd: hasCmd('uv') ? 'uv run fastapi dev app/main.py' : `${process.platform === 'win32' ? '.venv\\Scripts\\python' : '.venv/bin/python'} -m fastapi dev app/main.py`,
  },
  flutter: {
    about: 'Flutter app (flutter create) + strict analysis + unit/widget test layout',
    overlay: 'flutter',
    steps: (name) => [
      ['flutter', ['create', '--org', 'com.example', '--project-name', dartName(name), name], { cwd: '..' }],
      ['flutter', ['pub', 'get']],
    ],
    appUrl: 'http://localhost:8080 (flutter run -d web-server --web-port 8080)',
    devCmd: 'flutter run',
  },
  expo: {
    about: 'Expo (React Native, TypeScript) + Jest (jest-expo) + React Native Testing Library',
    overlay: 'expo',
    steps: (name) => [
      ['npx', ['--yes', 'create-expo-app@latest', name, '--template', 'blank-typescript', '--no-install'], { cwd: '..' }],
      ['npm', ['install']],
      ['npm', ['install', '-D', 'jest-expo', 'jest', '@testing-library/react-native', '@types/jest']],
      ['npm', ['pkg', 'set', 'scripts.test=jest', 'scripts.typecheck=tsc --noEmit', 'jest.preset=jest-expo']],
    ],
    appUrl: 'http://localhost:8081 (npx expo start --web)',
    devCmd: 'npx expo start',
  },
  express: {
    about: 'Express API in TypeScript + zod validation + helmet + Vitest + Supertest',
    overlay: 'express-ts',
    preOverlay: true,
    steps: () => [
      ['npm', ['install', 'express', 'zod', 'helmet']],
      ['npm', ['install', '-D', 'typescript', 'tsx', 'vitest@^3', 'supertest', '@types/express', '@types/supertest', '@types/node']],
    ],
    appUrl: 'http://localhost:3000/health',
    devCmd: 'npm run dev',
  },
  django: {
    about: 'Django (django-admin startproject) + pytest-django + ruff, in a venv',
    overlay: 'django',
    preOverlay: true,
    steps: () => [
      process.platform === 'win32' && hasCmd('py') ? ['py', ['-3', '-m', 'venv', '.venv']] : ['python', ['-m', 'venv', '.venv']],
      [VENV_PY, ['-m', 'pip', 'install', '-q', '-r', 'requirements.txt', '-r', 'requirements-dev.txt']],
      [VENV_PY, ['-m', 'django', 'startproject', 'config', '.']],
    ],
    appUrl: 'http://localhost:8000/admin/',
    devCmd: `${process.platform === 'win32' ? '.venv\\Scripts\\python' : '.venv/bin/python'} manage.py runserver`,
  },
  'spring-boot': {
    about: 'Spring Boot (start.spring.io: Gradle, Java 17, web + actuator + validation) with its JUnit test',
    overlay: null,
    steps: (name) => [
      ['curl', ['-fsSL', '-o', 'starter.zip', `https://start.spring.io/starter.zip?type=gradle-project&language=java&javaVersion=17&dependencies=web,actuator,validation&name=${encodeURIComponent(name)}&artifactId=${encodeURIComponent(dartName(name))}&packageName=com.example.${dartName(name)}`]],
      ['tar', ['-xf', 'starter.zip']],
      [REMOVE, ['starter.zip']],
    ],
    appUrl: 'http://localhost:8080/actuator/health',
    devCmd: process.platform === 'win32' ? 'gradlew.bat bootRun' : './gradlew bootRun',
  },
};

/** A valid Dart/Java identifier from a folder name: "My App 2" → "my_app_2". */
export function dartName(name) {
  const n = String(name).toLowerCase().replace(/[^a-z0-9]+/g, '_').replace(/^_+|_+$/g, '') || 'app';
  return /^[0-9]/.test(n) ? `app_${n}` : n;
}
const REMOVE = '<remove-file>';

function run(cmd, args, cwd, dryRun) {
  // npm/npx/uv are .cmd shims on Windows and need a shell; real executables (node, git, python) must not
  // get one, or paths with spaces (C:\Program Files\..., C:\Users\First Last\...) get split.
  const shell = process.platform === 'win32' && /^(npm|npx|uv|pnpm|yarn|flutter|dart)$/.test(cmd);
  const finalArgs = shell ? args.map(shellQuote) : args;
  log(`  $ ${[cmd, ...args].map(shellQuote).join(' ')}`);
  if (dryRun) return;
  if (cmd === REMOVE) { for (const f of args) rmSync(join(cwd, f), { force: true }); return; }
  // A relative executable path (.venv/Scripts/python) must be resolved against the step's cwd ourselves.
  const exe = cmd === VENV_PY ? venvPython(cwd) : /[\\/]/.test(cmd) ? resolve(cwd, cmd) : cmd;
  const r = spawnSync(exe, finalArgs, { cwd, stdio: 'inherit', shell });
  if (r.status !== 0) throw new SdError(`Step failed (${r.error ? r.error.message : `exit ${r.status}`}): ${cmd} ${args.join(' ')}`);
}

export async function newCmd(args, flags) {
  const [recipe, target] = args;
  if (!recipe || flags.list || recipe === 'list') {
    log('Recipes:'); for (const [k, v] of Object.entries(RECIPES)) log(`  ${k.padEnd(11)} ${v.about}`);
    log('\nUsage: sd new <recipe> <dir> [--dry-run]'); return 0;
  }
  const r = RECIPES[recipe];
  if (!r) throw new SdError(`Unknown recipe "${recipe}". Run: sd new --list`);
  if (!target) throw new SdError('Usage: sd new <recipe> <dir>');
  const dir = resolve(target);
  const name = basename(dir);
  const dryRun = !!flags['dry-run'];
  if (existsSync(dir) && readdirSync(dir).length) throw new SdError(`${dir} exists and is not empty`);
  log(`Scaffolding ${recipe} → ${dir}${dryRun ? ' (dry run)' : ''}`);

  const sd = join(KIT_ROOT, '.agents', 'sd', 'sd.mjs');
  const overlay = () => { log(`  overlay starters/${r.overlay}`); if (!dryRun) cpSync(join(OVERLAYS, r.overlay), dir, { recursive: true, force: true }); };

  if (!dryRun && r.preOverlay) cpSync(join(OVERLAYS, r.overlay), dir, { recursive: true });
  else if (r.preOverlay) log(`  overlay starters/${r.overlay}`);
  for (const [cmd, a, opt = {}] of r.steps(name)) {
    const cwd = opt.cwd === '..' ? resolve(dir, '..') : dir;
    if (!dryRun && opt.cwd !== '..' && !existsSync(dir)) (await import('node:fs')).mkdirSync(dir, { recursive: true });
    run(cmd, a, cwd, dryRun);
  }
  if (!r.preOverlay && r.overlay) overlay();

  // The SeniorDev layer
  if (!existsSync(join(dir, '.git'))) run('git', ['init', '-q'], dir, dryRun);
  run(process.execPath, [sd, 'install', '--target', dir], dir, dryRun);
  run(process.execPath, [sd, 'detect', '--write', '--verify'], dir, dryRun);
  run(process.execPath, [sd, 'ci'], dir, dryRun);
  run(process.execPath, [sd, 'hooks', 'install', '--git'], dir, dryRun);
  run(process.execPath, [sd, 'adr', `Project scaffolded with the ${recipe} starter`,
    '--context', 'New project; wanted tests, E2E, CI and the engineering notebook from day one',
    '--decision', `Official generator + SeniorDev overlay (${r.about})`,
    '--alternatives', 'Hand-rolled setup; community templates (go stale)',
    '--consequences', 'Standard layout; upgrade via the official tools'], dir, dryRun);

  log(`\nDone. Next:\n  cd ${target}\n  ${r.devCmd}        # then: node .agents/sd/sd.mjs shot ${r.appUrl}\n  Open the folder in Antigravity and type /start`);
  return 0;
}
