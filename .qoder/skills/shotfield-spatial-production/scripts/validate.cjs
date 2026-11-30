#!/usr/bin/env node
'use strict';

// Read-only validator for the project skill and ShotField Android settings.
// It never starts Unity, an emulator, or a device command other than --version.
const fs = require('node:fs');
const path = require('node:path');
const { spawnSync } = require('node:child_process');

const SKILL_DIR = path.resolve(__dirname, '..');
const DEFAULT_PROJECT = path.resolve(SKILL_DIR, '../../../../ShotField');
const NAME_PATTERN = /^[a-z0-9]+(?:-[a-z0-9]+)*$/;

function optionsOf(argv) {
  const options = { json: false, cli: false, selfTest: false, project: DEFAULT_PROJECT };
  for (let i = 0; i < argv.length; i += 1) {
    const arg = argv[i];
    if (arg === '--json') options.json = true;
    else if (arg === '--cli') options.cli = true;
    else if (arg === '--self-test') options.selfTest = true;
    else if (arg === '--project') {
      if (!argv[i + 1] || argv[i + 1].startsWith('--')) throw new Error('MISSING_VALUE: --project');
      options.project = path.resolve(argv[++i]);
    } else if (arg === '--help' || arg === '-h') options.help = true;
    else throw new Error(`UNKNOWN_ARGUMENT: ${arg}`);
  }
  return options;
}

function parseFrontmatter(text) {
  const normalized = text.replace(/^\uFEFF/, '').replace(/\r\n/g, '\n');
  const match = /^---\n([\s\S]*?)\n---(?:\n|$)/.exec(normalized);
  if (!match) throw new Error('INVALID_FRONTMATTER: missing delimiters');
  const fields = {};
  for (const line of match[1].split('\n')) {
    const field = /^(name|description):\s*(.*)$/.exec(line);
    if (!field) continue;
    if (Object.hasOwn(fields, field[1])) throw new Error(`DUPLICATE_FIELD: ${field[1]}`);
    fields[field[1]] = field[2].trim();
  }
  const body = normalized.slice(match[0].length);
  return { fields, body, lineCount: body.split('\n').length };
}

function validateSkill(skillDir = SKILL_DIR) {
  const checks = [];
  const add = (id, ok, detail, level = 'FAIL') => checks.push({ id, status: ok ? 'PASS' : level, detail });
  const skillPath = path.join(skillDir, 'SKILL.md');
  const referencePath = path.join(skillDir, 'references', 'evidence-and-commands.md');
  const scriptPaths = ['validate.cjs', 'audit-evidence.cjs'].map((name) => path.join(skillDir, 'scripts', name));

  for (const file of [skillPath, referencePath, ...scriptPaths]) {
    add(`file:${path.relative(skillDir, file).replaceAll('\\', '/')}`, fs.existsSync(file), fs.existsSync(file) ? 'present' : 'missing');
  }
  if (!fs.existsSync(skillPath)) return checks;

  const text = fs.readFileSync(skillPath, 'utf8');
  add('encoding:utf8', !text.includes('\uFFFD') && !text.includes('\0'), 'UTF-8 without replacement characters or NUL');
  let parsed;
  try {
    parsed = parseFrontmatter(text);
  } catch (error) {
    add('frontmatter', false, error.message);
    return checks;
  }
  const name = parsed.fields.name || '';
  const description = parsed.fields.description || '';
  add('frontmatter:name', NAME_PATTERN.test(name) && name === path.basename(skillDir), `name=${name || '<missing>'}`);
  add('frontmatter:description', description.length > 0 && description.length <= 1024, `length=${description.length}; limit=1024`);
  add('skill:lines', parsed.lineCount < 500, `body_lines=${parsed.lineCount}; limit<500`);
  add('skill:no-todo', !text.includes(`TO${''}DO:`), 'no unresolved TODO markers');
  add('skill:resources', fs.existsSync(referencePath) && scriptPaths.every((file) => fs.existsSync(file)), 'one reference and two scripts present');
  const entries = fs.existsSync(skillDir) ? fs.readdirSync(skillDir, { withFileTypes: true }) : [];
  const extras = entries.filter((entry) => !['SKILL.md', 'scripts', 'references'].includes(entry.name));
  add('skill:no-extras', extras.length === 0, extras.length ? extras.map((entry) => entry.name).join(',') : 'no README/CHANGELOG/placeholder files');
  return checks;
}

function blockValue(text, key) {
  const escaped = key.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
  const match = new RegExp(`^  ${escaped}:\\n((?:    .*\\n?)*)`, 'm').exec(text);
  return match ? match[1] : '';
}

function scalar(text, key) {
  const match = new RegExp(`^  ${key}:\\s*(.*?)\\s*$`, 'm').exec(text);
  return match ? match[1] : '';
}

function validateProject(projectDir) {
  const checks = [];
  const add = (id, ok, detail, level = 'FAIL') => checks.push({ id, status: ok ? 'PASS' : level, detail });
  const ascii = [...projectDir].every((char) => char.charCodeAt(0) < 128);
  add('project:ascii-path', ascii, projectDir);
  const projectSettings = path.join(projectDir, 'ProjectSettings', 'ProjectSettings.asset');
  const buildSettings = path.join(projectDir, 'ProjectSettings', 'EditorBuildSettings.asset');
  const versionPath = path.join(projectDir, 'ProjectSettings', 'ProjectVersion.txt');
  for (const [id, file] of [['settings', projectSettings], ['build-settings', buildSettings], ['version', versionPath]]) {
    add(`project:${id}`, fs.existsSync(file), file);
  }
  if (![projectSettings, buildSettings, versionPath].every((file) => fs.existsSync(file))) return checks;

  const settings = fs.readFileSync(projectSettings, 'utf8');
  const build = fs.readFileSync(buildSettings, 'utf8');
  const version = fs.readFileSync(versionPath, 'utf8');
  const editorVersion = /m_EditorVersion:\s*(\S+)/.exec(version)?.[1] || '<missing>';
  add('unity:version', /^6000\./.test(editorVersion), editorVersion, 'WARN');
  const backend = /^\s+Android:\s*(\d+)\s*$/m.exec(blockValue(settings, 'scriptingBackend'))?.[1];
  add('android:il2cpp', backend === '1', `scriptingBackend.Android=${backend || '<missing>'}; expected=1`);
  const architectures = scalar(settings, 'AndroidTargetArchitectures');
  add('android:arm64-only', architectures === '2', `AndroidTargetArchitectures=${architectures || '<missing>'}; expected=2`);
  const packageId = /^\s+Android:\s*(\S+)\s*$/m.exec(blockValue(settings, 'applicationIdentifier'))?.[1];
  add('android:package', packageId === 'com.haoyunlai.shotfield', `package=${packageId || '<missing>'}`);
  add('android:bundle-version', scalar(settings, 'bundleVersion').length > 0, `bundleVersion=${scalar(settings, 'bundleVersion') || '<missing>'}`);
  add('android:min-sdk', Number(scalar(settings, 'AndroidMinSdkVersion')) >= 29, `minSdk=${scalar(settings, 'AndroidMinSdkVersion') || '<missing>'}; expected>=29`);

  const scenes = [...build.matchAll(/m_Scenes:\s*\n((?:  - [\s\S]*?(?=  m_|$))*)/g)].flatMap((match) =>
    [...match[1].matchAll(/enabled:\s*(\d+)[\s\S]*?path:\s*(\S+)/g)].map((entry) => ({ enabled: entry[1] === '1', path: entry[2] })));
  const enabled = scenes.filter((scene) => scene.enabled);
  add('scene:single-entry', enabled.length === 1 && enabled[0].path === 'Assets/Scenes/SC01_Main.unity', enabled.map((scene) => scene.path).join(',') || '<none>');
  add('scene:asset-exists', fs.existsSync(path.join(projectDir, 'Assets', 'Scenes', 'SC01_Main.unity')), 'Assets/Scenes/SC01_Main.unity');
  return checks;
}

function validateCli() {
  const result = spawnSync('pico-cli', ['--version'], { encoding: 'utf8', timeout: 15000, windowsHide: true, shell: true });
  if (result.error) return [{ id: 'cli:version', status: 'FAIL', detail: `NOT_RUNNABLE: ${result.error.code || result.error.message}` }];
  const output = `${result.stdout || ''}\n${result.stderr || ''}`.trim();
  const version = /pico-cli\/(\d+\.\d+\.\d+)/.exec(output)?.[1] || '<unparsed>';
  const ok = result.status === 0 && version === '0.7.0';
  return [{ id: 'cli:version', status: ok ? 'PASS' : 'WARN', detail: `exit=${result.status}; version=${version}; calibrated=0.7.0` }];
}

function selfTest() {
  const tests = [];
  const check = (id, ok, detail) => tests.push({ id, status: ok ? 'PASS' : 'FAIL', detail });
  const good = parseFrontmatter('---\nname: demo-skill\ndescription: demo\n---\nbody\n');
  check('parse:valid', good.fields.name === 'demo-skill' && good.body === 'body\n', 'valid frontmatter');
  let rejected = false;
  try { parseFrontmatter('---\nname: bad\ndescription: first\ndescription: second\n---\nbody'); } catch { rejected = true; }
  check('parse:duplicate-description', rejected, 'duplicate rejected');
  check('name:pattern', NAME_PATTERN.test('shotfield-spatial-production') && !NAME_PATTERN.test('Bad_Name'), 'hyphen-case enforced');
  check('line:limit', 'x\n'.repeat(499).split('\n').length - 1 < 500 && 'x\n'.repeat(500).split('\n').length - 1 >= 500, '500-line boundary');
  check('settings:block', /^\s+Android:\s*1\s*$/m.test(blockValue('  scriptingBackend:\n    Android: 1\n', 'scriptingBackend')), 'nested Android field');
  return tests;
}

function emit(checks, options, title) {
  const failed = checks.filter((check) => check.status === 'FAIL').length;
  const warned = checks.filter((check) => check.status === 'WARN').length;
  const report = { tool: title, ok: failed === 0, summary: { pass: checks.length - failed - warned, warn: warned, fail: failed }, checks };
  if (options.json) process.stdout.write(`${JSON.stringify(report, null, 2)}\n`);
  else {
    process.stdout.write(`${title}: ${report.ok ? 'PASS' : 'FAIL'} (${report.summary.pass} pass, ${warned} warn, ${failed} fail)\n`);
    for (const check of checks) process.stdout.write(`${check.status.padEnd(4)} ${check.id}: ${check.detail}\n`);
    if (!report.ok) process.stdout.write('NEXT: resolve FAIL checks or report the blocker; do not start Unity or a device.\n');
  }
  return report.ok ? 0 : 1;
}

function main() {
  const options = optionsOf(process.argv.slice(2));
  if (options.help) {
    process.stdout.write('Usage: node validate.cjs [--project <path>] [--cli] [--json] [--self-test]\nRead-only; does not start Unity or an emulator.\n');
    return 0;
  }
  if (options.selfTest) return emit(selfTest(), options, 'shotfield-validate-self-test');
  const checks = [...validateSkill(), ...validateProject(options.project)];
  if (options.cli) checks.push(...validateCli());
  return emit(checks, options, 'shotfield-static-validation');
}

if (require.main === module) {
  try { process.exitCode = main(); }
  catch (error) { process.stdout.write(`FAIL shotfield-static-validation: ${error.message}\n`); process.exitCode = 1; }
}

module.exports = { parseFrontmatter, blockValue, scalar, validateSkill, validateProject, selfTest };
