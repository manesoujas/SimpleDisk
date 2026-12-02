// sd detect: figure out the stack and its commands from manifests, optionally verify them and fill PROJECT.md.
import { existsSync, readdirSync } from 'node:fs';
import { join, basename, sep } from 'node:path';
import { readText, writeText, notebookDir, today, log, readTestRows } from './util.mjs';

const has = (root, f) => existsSync(join(root, f));
const json = (root, f) => { try { return JSON.parse(readText(join(root, f))); } catch { return null; } };

const JS_FRAMEWORKS = [
  ['next', 'Next.js'], ['nuxt', 'Nuxt'], ['@sveltejs/kit', 'SvelteKit'], ['svelte', 'Svelte'], ['vue', 'Vue'],
  ['@angular/core', 'Angular'], ['react-native', 'React Native'], ['expo', 'Expo'], ['react', 'React'],
  ['astro', 'Astro'], ['@remix-run/react', 'Remix'], ['solid-js', 'Solid'], ['vite', 'Vite'],
  ['express', 'Express'], ['fastify', 'Fastify'], ['hono', 'Hono'], ['@nestjs/core', 'NestJS'],
  ['electron', 'Electron'], ['@tauri-apps/api', 'Tauri'], ['prisma', 'Prisma'], ['drizzle-orm', 'Drizzle'],
  ['tailwindcss', 'Tailwind CSS'], ['vitest', 'Vitest'], ['jest', 'Jest'], ['@playwright/test', 'Playwright'],
  ['cypress', 'Cypress'], ['typescript', 'TypeScript'], ['ai', 'Vercel AI SDK'], ['@anthropic-ai/sdk', 'Anthropic SDK'],
  ['@google/genai', 'Google GenAI SDK'],
];
const DART_PACKAGES = [['flutter_riverpod', 'Riverpod'], ['riverpod', 'Riverpod'], ['provider', 'Provider'], ['flutter_bloc', 'Bloc'],
  ['get', 'GetX'], ['go_router', 'go_router'], ['dio', 'Dio'], ['http', 'http'], ['firebase_core', 'Firebase'],
  ['cloud_firestore', 'Firestore'], ['supabase_flutter', 'Supabase'], ['shared_preferences', 'shared_preferences'],
  ['hive', 'Hive'], ['drift', 'Drift'], ['sqflite', 'sqflite'], ['camera', 'camera'], ['freezed_annotation', 'Freezed']];
const PY_FRAMEWORKS = [['fastapi', 'FastAPI'], ['django', 'Django'], ['flask', 'Flask'], ['sqlalchemy', 'SQLAlchemy'],
  ['pydantic', 'Pydantic'], ['pytest', 'pytest'], ['ruff', 'Ruff'], ['mypy', 'mypy'], ['polars', 'Polars'], ['pandas', 'pandas'],
  ['langchain', 'LangChain'], ['anthropic', 'Anthropic SDK'], ['google-genai', 'Google GenAI SDK']];

export function detect(root) {
  const d = { name: basename(root), stacks: [], frameworks: [], commands: {}, infra: [], notes: [] };
  const set = (k, v) => { if (v && !d.commands[k]) d.commands[k] = v; };

  // JavaScript / TypeScript
  const pkg = json(root, 'package.json');
  if (pkg) {
    const pm = has(root, 'pnpm-lock.yaml') ? 'pnpm' : has(root, 'yarn.lock') ? 'yarn' : (has(root, 'bun.lockb') || has(root, 'bun.lock')) ? 'bun' : 'npm';
    const run = (s) => (pm === 'npm' ? `npm run ${s}` : `${pm} ${s}`);
    d.stacks.push(`Node.js (${pm})`);
    if (pkg.name) d.name = pkg.name;
    const deps = { ...pkg.dependencies, ...pkg.devDependencies };
    for (const [dep, label] of JS_FRAMEWORKS) if (deps[dep]) d.frameworks.push(`${label} ${String(deps[dep]).replace(/^[\^~]/, '')}`);
    const s = pkg.scripts || {};
    set('install', pm === 'npm' ? (has(root, 'package-lock.json') ? 'npm ci' : 'npm install') : `${pm} install`);
    set('dev', s.dev ? run('dev') : s.start ? run('start') : null);
    set('test', s.test && !/no test specified/.test(s.test) ? (pm === 'npm' ? 'npm test' : `${pm} test`) : null);
    set('e2e', ['test:e2e', 'e2e', 'playwright'].map((k) => (s[k] ? run(k) : null)).find(Boolean) || (deps['@playwright/test'] ? 'npx playwright test' : null));
    set('lint', s.lint ? run('lint') : null);
    set('typecheck', ['typecheck', 'type-check', 'tsc', 'check-types'].map((k) => (s[k] ? run(k) : null)).find(Boolean) || (has(root, 'tsconfig.json') ? 'npx tsc --noEmit' : null));
    set('build', s.build ? run('build') : null);
  }

  // Python
  if (has(root, 'pyproject.toml') || has(root, 'requirements.txt')) {
    const text = ['pyproject.toml', 'requirements.txt', 'requirements-dev.txt'].map((f) => readText(join(root, f))).join('\n');
    // Native separators: cmd.exe cannot run ".venv/Scripts/python.exe" (it reads "/Scripts" as a switch).
    const venvPy = (['.venv/Scripts/python.exe', '.venv/bin/python.exe', '.venv/bin/python'].find((p) => has(root, p)) || '.venv/bin/python').split('/').join(sep);
    const runner = has(root, 'uv.lock') ? 'uv run ' : has(root, 'poetry.lock') ? 'poetry run ' : has(root, '.venv') ? `${venvPy} -m ` : '';
    d.stacks.push(`Python${runner.startsWith('uv') ? ' (uv)' : runner.startsWith('poetry') ? ' (poetry)' : runner ? ' (venv)' : ''}`);
    for (const [dep, label] of PY_FRAMEWORKS) if (new RegExp(`["'\\s^]${dep}\\b`, 'mi').test(text)) d.frameworks.push(label);
    set('install', has(root, 'uv.lock') ? 'uv sync' : has(root, 'poetry.lock') ? 'poetry install' : `${runner || 'python -m '}pip install -r requirements.txt${has(root, 'requirements-dev.txt') ? ' -r requirements-dev.txt' : ''}`);
    if (/fastapi/i.test(text)) set('dev', `${runner}fastapi dev${has(root, 'app/main.py') ? ' app/main.py' : ''}`);
    // The python executable itself (runner may be "<venv python> -m ", which cannot run a script file)
    const pyExe = runner.startsWith('uv') ? 'uv run python' : runner.startsWith('poetry') ? 'poetry run python' : runner ? venvPy : 'python';
    if (/django/i.test(text) || has(root, 'manage.py')) set('dev', `${pyExe} manage.py runserver`);
    set('test', `${runner}pytest`);
    if (/ruff/i.test(text)) set('lint', `${runner}ruff check .`);
    if (/mypy/i.test(text)) set('typecheck', `${runner}mypy .`);
  }

  // Others
  if (has(root, 'go.mod')) { d.stacks.push('Go'); set('test', 'go test ./...'); set('lint', 'go vet ./...'); set('build', 'go build ./...'); }
  if (has(root, 'Cargo.toml')) { d.stacks.push('Rust'); set('test', 'cargo test'); set('lint', 'cargo clippy -- -D warnings'); set('build', 'cargo build'); }
  if (has(root, 'pom.xml')) { d.stacks.push('Java (Maven)'); set('test', 'mvn -q test'); set('build', 'mvn -q package'); }
  if (has(root, 'build.gradle') || has(root, 'build.gradle.kts')) { d.stacks.push('JVM (Gradle)'); const g = process.platform === 'win32' ? 'gradlew.bat' : './gradlew'; set('test', `${g} test`); set('build', `${g} build`); }
  if (readdirSync(root).some((f) => /\.(sln|csproj)$/.test(f))) { d.stacks.push('.NET'); set('test', 'dotnet test'); set('build', 'dotnet build'); }
  if (has(root, 'pubspec.yaml')) {
    const pub = readText(join(root, 'pubspec.yaml'));
    const flutter = /^\s+sdk:\s*flutter\b/m.test(pub) || /^flutter:/m.test(pub);
    const nm = pub.match(/^name:\s*([\w-]+)/m); if (nm && !pkg) d.name = nm[1];
    d.stacks.push(flutter ? 'Flutter' : 'Dart');
    // Popular packages → frameworks (they drive skill hints and shared-memory tags)
    const deps = pub.split(/^dev_dependencies:/m)[0];
    for (const [dep, label] of DART_PACKAGES) if (new RegExp(`^\\s+${dep}:`, 'm').test(deps)) d.frameworks.push(label);
    if (/^\s+flutter_test:/m.test(pub)) d.frameworks.push('flutter_test');
    set('install', flutter ? 'flutter pub get' : 'dart pub get');
    if (flutter) set('dev', has(root, 'web') ? 'flutter run -d chrome' : 'flutter run');
    set('test', flutter ? 'flutter test' : 'dart test');
    set('lint', flutter ? 'flutter analyze' : 'dart analyze');
    set('format', 'dart format --output=none --set-exit-if-changed lib test');
    if (flutter && has(root, 'web')) set('build', 'flutter build web');
  }
  if (has(root, 'composer.json')) { d.stacks.push('PHP'); set('install', 'composer install'); set('test', 'vendor/bin/phpunit'); }
  if (has(root, 'Gemfile')) { d.stacks.push('Ruby'); set('install', 'bundle install'); set('test', has(root, 'spec') ? 'bundle exec rspec' : 'bundle exec rake test'); }

  // Infra
  if (has(root, 'Dockerfile')) d.infra.push('Docker');
  if (has(root, 'docker-compose.yml') || has(root, 'compose.yaml') || has(root, 'docker-compose.yaml')) d.infra.push('Docker Compose');
  if (has(root, '.github/workflows')) d.infra.push('GitHub Actions');
  if (has(root, 'vercel.json') || has(root, '.vercel')) d.infra.push('Vercel');
  if (readdirSync(root).some((f) => f.endsWith('.tf'))) d.infra.push('Terraform');
  if (has(root, '.env.example')) d.notes.push('Env vars documented in .env.example');
  if (!d.stacks.length) d.notes.push('No known manifest found: fill PROJECT.md by hand (/onboard).');
  d.verified = {};
  return d;
}

const ORDER = ['install', 'dev', 'test', 'e2e', 'lint', 'format', 'typecheck', 'build'];
const LABEL = { install: 'Install', dev: 'Dev server', test: 'Unit tests', e2e: 'E2E tests', lint: 'Lint', format: 'Format check', typecheck: 'Type-check', build: 'Build' };

export function formatDetection(d) {
  const lines = [`Project: ${d.name}`, `Stack: ${d.stacks.join(', ') || 'unknown'}`];
  if (d.frameworks.length) lines.push(`Frameworks: ${d.frameworks.join(', ')}`);
  if (d.infra.length) lines.push(`Infra: ${d.infra.join(', ')}`);
  for (const k of ORDER) if (d.commands[k]) lines.push(`  ${LABEL[k].padEnd(11)} ${d.commands[k]}`);
  for (const n of d.notes) lines.push(`Note: ${n}`);
  return lines.join('\n');
}

/** Run the safe commands (not install/dev/e2e) and log each to TEST-LOG via sd test. */
export async function verify(root, d) {
  const { runTest } = await import('./testrun.mjs');
  for (const k of ['lint', 'format', 'typecheck', 'test', 'build']) {
    if (!d.commands[k]) continue;
    log(`\n[sd detect] verifying ${k}: ${d.commands[k]}`);
    const r = await runTest(root, { scope: `detect:${k}`, cmd: [d.commands[k]], quiet: true, notes: 'auto-verified by sd detect' });
    d.verified[k] = r.ok ? today() : `❌ failed ${today()}`;
  }
}

function replaceSection(text, heading, body) {
  const re = new RegExp(`(^## ${heading}[^\\n]*\\n)([\\s\\S]*?)(?=^## |(?![\\s\\S]))`, 'm');
  return re.test(text) ? text.replace(re, `$1${body}\n`) : `${text.replace(/\n*$/, '\n')}\n## ${heading}\n${body}\n`;
}

export function writeProject(root, d) {
  const p = join(notebookDir(root), 'PROJECT.md');
  let text = readText(p, `# Project: ${d.name}\n`);
  text = text.replace('# Project: <name>', `# Project: ${d.name}`);
  const stack = ['| Layer | Tech |', '|-------|------|',
    `| Languages / runtimes | ${d.stacks.join(', ') || '?'} |`,
    `| Frameworks & libraries | ${d.frameworks.join(', ') || '?'} |`,
    `| Infra | ${d.infra.join(', ') || '?'} |`].join('\n');
  // "Last verified" = this run's result, else the latest passing TEST-LOG row for the same command.
  const rows = readTestRows(root);
  const lastPass = (cmd) => rows.filter((r) => r.method === `\`${cmd}\`` && r.result.includes('✅')).map((r) => r.date).sort().at(-1);
  const cmds = ['| Purpose | Command | Last verified |', '|---------|---------|---------------|',
    ...ORDER.filter((k) => d.commands[k]).map((k) => `| ${LABEL[k]} | \`${d.commands[k]}\` | ${d.verified[k] || lastPass(d.commands[k]) || 'not yet'} |`)].join('\n');
  text = replaceSection(text, 'Stack', `\n${stack}\n`);
  text = replaceSection(text, 'Commands', ` (detected by sd ${today()})\n${cmds}\n`);
  writeText(p, text);
}
