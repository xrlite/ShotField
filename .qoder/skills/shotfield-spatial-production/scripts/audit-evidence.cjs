#!/usr/bin/env node
'use strict';

// Read-only ShotField evidence audit. No Unity, ADB, CLI, network, or writes.
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const zlib = require('node:zlib');

const PACKAGE_ID = 'com.haoyunlai.shotfield';
const PNG_LIMIT = 64 * 1024 * 1024;
const APK_LIMIT = 512 * 1024 * 1024;
const MAX_ITEMS = 100;
const MAX_OUTPUT_CHECKS = 200;
const BUCKETS = new Set(['simulator-verified', 'pending-real-device', 'unverified']);

function optionsOf(argv) {
  const options = { json: false, selfTest: false, manifest: null };
  for (let i = 0; i < argv.length; i += 1) {
    const arg = argv[i];
    if (arg === '--json') options.json = true;
    else if (arg === '--self-test') options.selfTest = true;
    else if (arg === '--manifest') {
      if (!argv[i + 1] || argv[i + 1].startsWith('--')) throw new Error('MISSING_VALUE: --manifest');
      options.manifest = path.resolve(argv[++i]);
    } else if (arg === '--help' || arg === '-h') options.help = true;
    else throw new Error(`UNKNOWN_ARGUMENT: ${arg}`);
  }
  return options;
}

function sha256(buffer) {
  return crypto.createHash('sha256').update(buffer).digest('hex');
}

function hashFile(file) {
  const hash = crypto.createHash('sha256');
  const fd = fs.openSync(file, 'r');
  const chunk = Buffer.alloc(1024 * 1024);
  try {
    for (;;) {
      const read = fs.readSync(fd, chunk, 0, chunk.length, null);
      if (read === 0) break;
      hash.update(chunk.subarray(0, read));
    }
  } finally { fs.closeSync(fd); }
  return hash.digest('hex');
}

function crc32(buffer) {
  let crc = 0xffffffff;
  for (const byte of buffer) {
    crc ^= byte;
    for (let bit = 0; bit < 8; bit += 1) crc = (crc >>> 1) ^ ((crc & 1) ? 0xedb88320 : 0);
  }
  return (crc ^ 0xffffffff) >>> 0;
}

function pngChunk(type, data) {
  const name = Buffer.from(type, 'ascii');
  const length = Buffer.alloc(4);
  length.writeUInt32BE(data.length);
  const crc = Buffer.alloc(4);
  crc.writeUInt32BE(crc32(Buffer.concat([name, data])));
  return Buffer.concat([length, name, data, crc]);
}

function inspectPng(buffer) {
  const signature = Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]);
  if (buffer.length < 33 || !buffer.subarray(0, 8).equals(signature)) return { ok: false, reason: 'INVALID_PNG_SIGNATURE' };
  let offset = 8;
  let width;
  let height;
  let bitDepth;
  let colorType;
  let interlace;
  let sawHeader = false;
  let sawData = false;
  let sawEnd = false;
  const idat = [];
  while (offset + 12 <= buffer.length) {
    const length = buffer.readUInt32BE(offset);
    const end = offset + 12 + length;
    if (end > buffer.length) return { ok: false, reason: 'TRUNCATED_PNG_CHUNK' };
    const type = buffer.toString('ascii', offset + 4, offset + 8);
    const data = buffer.subarray(offset + 8, offset + 8 + length);
    const expectedCrc = buffer.readUInt32BE(offset + 8 + length);
    if (crc32(buffer.subarray(offset + 4, offset + 8 + length)) !== expectedCrc) return { ok: false, reason: `PNG_CRC:${type}` };
    if (!sawHeader && type !== 'IHDR') return { ok: false, reason: 'PNG_HEADER_NOT_FIRST' };
    if (type === 'IHDR') {
      if (length !== 13 || sawHeader) return { ok: false, reason: 'INVALID_PNG_IHDR' };
      width = data.readUInt32BE(0);
      height = data.readUInt32BE(4);
      bitDepth = data[8];
      colorType = data[9];
      interlace = data[12];
      sawHeader = true;
    } else if (type === 'IDAT') { sawData = true; idat.push(data); }
    else if (type === 'IEND') { if (length !== 0) return { ok: false, reason: 'INVALID_PNG_IEND' }; sawEnd = true; offset = end; break; }
    offset = end;
  }
  if (!sawHeader || !sawData || !sawEnd || offset !== buffer.length) return { ok: false, reason: 'INCOMPLETE_PNG' };
  if (!width || !height || width > 32768 || height > 32768) return { ok: false, reason: 'INVALID_PNG_DIMENSIONS' };
  const channels = { 0: 1, 2: 3, 3: 1, 4: 2, 6: 4 }[colorType];
  if (!channels) return { ok: false, reason: `UNSUPPORTED_PNG_COLOR_TYPE:${colorType}` };
  if (interlace !== 0 && interlace !== 1) return { ok: false, reason: 'INVALID_PNG_INTERLACE' };
  if (interlace === 0) {
    const rowBytes = Math.ceil(width * channels * bitDepth / 8);
    const expected = (rowBytes + 1) * height;
    if (expected > PNG_LIMIT * 2) return { ok: false, reason: 'PNG_DECOMPRESSION_LIMIT' };
    try { zlib.inflateSync(Buffer.concat(idat), { maxOutputLength: expected + 1 }); }
    catch { return { ok: false, reason: 'INVALID_PNG_IDAT' }; }
  }
  return { ok: true, width, height, bitDepth, colorType, interlace, note: 'structure and IDAT checked; visual inspection still required' };
}

function inspectElfPrefix(buffer) {
  if (buffer.length < 52 || buffer.toString('ascii', 0, 4) !== '\x7fELF') return { ok: false, reason: 'NOT_ELF' };
  if (buffer[4] !== 2) return { ok: false, reason: 'NOT_ELF64' };
  if (buffer[5] !== 1) return { ok: false, reason: 'NOT_LITTLE_ENDIAN_ELF' };
  const machine = buffer.readUInt16LE(18);
  if (machine !== 183) return { ok: false, reason: `ELF_MACHINE_${machine}; expected AArch64=183` };
  return { ok: true, elf: 'ELF64', abi: 'AArch64' };
}

function inspectApk(buffer) {
  if (buffer.length < 22 || buffer.readUInt32LE(0) !== 0x04034b50) return { ok: false, reason: 'INVALID_APK_ZIP' };
  const lower = Math.max(0, buffer.length - 65557);
  let eocd = -1;
  for (let i = buffer.length - 22; i >= lower; i -= 1) {
    if (buffer.readUInt32LE(i) === 0x06054b50 && i + 22 + buffer.readUInt16LE(i + 20) <= buffer.length) { eocd = i; break; }
  }
  if (eocd < 0) return { ok: false, reason: 'APK_EOCD_NOT_FOUND' };
  const disk = buffer.readUInt16LE(eocd + 4);
  const centralDisk = buffer.readUInt16LE(eocd + 6);
  const entriesOnDisk = buffer.readUInt16LE(eocd + 8);
  const totalEntries = buffer.readUInt16LE(eocd + 10);
  const centralSize = buffer.readUInt32LE(eocd + 12);
  const centralOffset = buffer.readUInt32LE(eocd + 16);
  if (disk !== 0 || centralDisk !== 0 || entriesOnDisk !== totalEntries) return { ok: false, reason: 'MULTIDISK_APK_UNSUPPORTED' };
  if (totalEntries === 0xffff || centralSize === 0xffffffff || centralOffset === 0xffffffff) return { ok: false, reason: 'ZIP64_APK_UNSUPPORTED' };
  if (centralOffset + centralSize > eocd) return { ok: false, reason: 'INVALID_APK_CENTRAL_DIRECTORY' };

  const entries = [];
  let cursor = centralOffset;
  for (let index = 0; index < totalEntries; index += 1) {
    if (cursor + 46 > buffer.length || buffer.readUInt32LE(cursor) !== 0x02014b50) return { ok: false, reason: `APK_CENTRAL_ENTRY_${index}` };
    const flags = buffer.readUInt16LE(cursor + 8);
    const method = buffer.readUInt16LE(cursor + 10);
    const compressedSize = buffer.readUInt32LE(cursor + 20);
    const uncompressedSize = buffer.readUInt32LE(cursor + 24);
    const nameLength = buffer.readUInt16LE(cursor + 28);
    const extraLength = buffer.readUInt16LE(cursor + 30);
    const commentLength = buffer.readUInt16LE(cursor + 32);
    const localOffset = buffer.readUInt32LE(cursor + 42);
    const name = buffer.toString('utf8', cursor + 46, cursor + 46 + nameLength);
    if (flags & 1) return { ok: false, reason: `ENCRYPTED_APK_ENTRY:${name}` };
    if (compressedSize === 0xffffffff || uncompressedSize === 0xffffffff || localOffset === 0xffffffff) return { ok: false, reason: 'ZIP64_APK_ENTRY_UNSUPPORTED' };
    cursor += 46 + nameLength + extraLength + commentLength;
    entries.push({ name, method, compressedSize, uncompressedSize, localOffset });
  }
  if (cursor !== centralOffset + centralSize) return { ok: false, reason: 'APK_CENTRAL_DIRECTORY_SIZE_MISMATCH' };

  const nativeEntries = entries.filter((entry) => /^lib\/[^/]+\/[^/]+\.so$/.test(entry.name));
  const abis = [...new Set(nativeEntries.map((entry) => entry.name.split('/')[1]))].sort();
  const libraries = [];
  const failures = [];
  const totalNativeSize = nativeEntries.reduce((sum, entry) => sum + entry.uncompressedSize, 0);
  if (totalNativeSize > 1024 * 1024 * 1024) failures.push('APK_NATIVE_DECOMPRESSION_LIMIT');
  for (const entry of nativeEntries) {
    if (entry.uncompressedSize > APK_LIMIT) { failures.push(`${entry.name}: NATIVE_DECOMPRESSION_LIMIT`); continue; }
    const local = entry.localOffset;
    if (local + 30 > buffer.length || buffer.readUInt32LE(local) !== 0x04034b50) { failures.push(`${entry.name}: INVALID_LOCAL_HEADER`); continue; }
    const nameLength = buffer.readUInt16LE(local + 26);
    const extraLength = buffer.readUInt16LE(local + 28);
    const start = local + 30 + nameLength + extraLength;
    const end = start + entry.compressedSize;
    if (end > buffer.length) { failures.push(`${entry.name}: TRUNCATED_DATA`); continue; }
    let prefix;
    try {
      const data = buffer.subarray(start, end);
      const native = entry.method === 0 ? data : zlib.inflateRawSync(data, { maxOutputLength: entry.uncompressedSize });
      if (native.length !== entry.uncompressedSize) throw new Error('SIZE_MISMATCH');
      prefix = native.subarray(0, 64);
    } catch { failures.push(`${entry.name}: INVALID_DEFLATE`); continue; }
    const elf = inspectElfPrefix(prefix);
    if (!elf.ok) failures.push(`${entry.name}: ${elf.reason}`);
    else libraries.push({ name: entry.name, elf: elf.elf, abi: elf.abi });
  }
  if (abis.length !== 1 || abis[0] !== 'arm64-v8a') failures.push(`ABI_SET=${abis.join(',') || '<none>'}; expected arm64-v8a only`);
  for (const required of ['libil2cpp.so', 'libunity.so', 'libmain.so']) {
    if (!nativeEntries.some((entry) => entry.name === `lib/arm64-v8a/${required}`)) failures.push(`MISSING_REQUIRED_LIBRARY:${required}`);
  }
  const names = nativeEntries.map((entry) => entry.name);
  if (new Set(names).size !== names.length) failures.push('DUPLICATE_NATIVE_LIBRARY');
  return { ok: failures.length === 0, abis, libraries, failures, note: 'ZIP ABI/ELF checked; package manifest and APK signature require device/tool readback' };
}

function isInside(root, candidate) {
  const relative = path.relative(root, candidate);
  return relative === '' || (!relative.startsWith(`..${path.sep}`) && relative !== '..' && !path.isAbsolute(relative));
}

function realPath(file) {
  const resolved = fs.realpathSync(file);
  return process.platform === 'win32' ? resolved.toLowerCase() : resolved;
}

function resolveEvidencePath(raw, manifestDir, workspaceRoot) {
  if (typeof raw !== 'string' || !raw.trim()) throw new Error('INVALID_EVIDENCE_PATH');
  if (/[<>]|\.\.\./.test(raw)) throw new Error(`PLACEHOLDER_PATH:${raw}`);
  const resolved = path.resolve(manifestDir, raw);
  const root = realPath(workspaceRoot);
  if (!isInside(root, resolved)) throw new Error(`PATH_OUTSIDE_WORKSPACE:${resolved}`);
  if (!fs.existsSync(resolved)) throw new Error(`MISSING_EVIDENCE:${resolved}`);
  const stat = fs.statSync(resolved);
  if (!stat.isFile()) throw new Error(`NOT_A_FILE:${resolved}`);
  const real = realPath(resolved);
  if (!isInside(root, real)) throw new Error(`SYMLINK_OUTSIDE_WORKSPACE:${resolved}`);
  if (/(^|\/)(\.env(?:\..*)?|ai_credentials\.json|.*_config\.local\.json|.*\.(?:keystore|jks|p12|pfx|pem|key))$/i.test(resolved)) throw new Error(`SENSITIVE_FILENAME:${resolved}`);
  return { resolved, real, size: stat.size };
}

function validateSemantics(manifest, context) {
  const failures = [];
  const warn = [];
  if (manifest.schema !== 1) failures.push('SCHEMA_EXPECTED_1');
  if (!/^[A-Za-z0-9][A-Za-z0-9._-]{2,80}$/.test(manifest.run_id || '')) failures.push('INVALID_RUN_ID');
  if (!/^[0-9a-f]{7,40}$/i.test(manifest.source_commit || '')) failures.push('INVALID_SOURCE_COMMIT');
  if (manifest.package_id !== PACKAGE_ID) failures.push(`PACKAGE_EXPECTED_${PACKAGE_ID}`);
  if (!manifest.device || !['emulator', 'real-device'].includes(manifest.device.type) || !manifest.device.id) failures.push('INVALID_DEVICE');
  if (!Array.isArray(manifest.acceptance) || manifest.acceptance.length === 0) failures.push('EMPTY_ACCEPTANCE');
  if (Array.isArray(manifest.controller_walkthrough) && manifest.controller_walkthrough.length > MAX_ITEMS) failures.push(`TOO_MANY_WALKTHROUGH_ITEMS:${manifest.controller_walkthrough.length}`);
  if (Array.isArray(manifest.acceptance) && manifest.acceptance.length > MAX_ITEMS) failures.push(`TOO_MANY_ACCEPTANCE_ITEMS:${manifest.acceptance.length}`);
  const walkthrough = (manifest.controller_walkthrough || []).slice(0, MAX_ITEMS);
  const acceptance = (manifest.acceptance || []).slice(0, MAX_ITEMS);

  const screenshotModes = new Set((manifest.screenshots || []).slice(0, MAX_ITEMS).map((entry) => entry.mode));
  const logKinds = new Set((manifest.logs || []).map((entry) => entry.kind));
  const trio = {
    capture: screenshotModes.has('spatial'),
    log: logKinds.has('runtime') || logKinds.has('crash'),
    perf: (manifest.performance || []).some((entry) => entry.source === 'pico-cli-perf' && entry.path),
  };
  if (!trio.capture) failures.push('TRIO_MISSING:capture-spatial-png');
  if (!trio.log) failures.push('TRIO_MISSING:runtime-or-crash-log');
  if (!trio.perf) failures.push('TRIO_MISSING:pico-cli-perf');
  if (!logKinds.has('build')) failures.push('BUILD_LOG_MISSING');

  const passByAcceptance = new Map();
  for (const step of walkthrough) {
    if (!step.id || !step.action || !step.expected || !step.observed || !['pass', 'fail', 'blocked'].includes(step.status)) failures.push(`INVALID_WALKTHROUGH:${step.id || '<missing>'}`);
    if (step.status === 'pass' && (!Array.isArray(step.evidence) || step.evidence.length === 0)) failures.push(`WALKTHROUGH_PASS_WITHOUT_EVIDENCE:${step.id}`);
    if (step.status === 'pass') for (const id of step.acceptance_ids || []) passByAcceptance.set(id, step.id);
  }
  const ids = new Set();
  for (const row of acceptance) {
    if (!row.id || ids.has(row.id)) failures.push(`DUPLICATE_OR_MISSING_ACCEPTANCE_ID:${row.id || '<missing>'}`);
    ids.add(row.id);
    if (!BUCKETS.has(row.bucket)) failures.push(`INVALID_BUCKET:${row.id}`);
    if (!Array.isArray(row.evidence) || row.evidence.length === 0) failures.push(`ACCEPTANCE_WITHOUT_EVIDENCE:${row.id}`);
    if (row.bucket === 'pending-real-device' && !row.reason) failures.push(`PENDING_WITHOUT_REASON:${row.id}`);
    if (row.bucket === 'simulator-verified') {
      if (manifest.device?.type !== 'emulator') failures.push(`SIMULATOR_VERIFIED_ON_NON_EMULATOR:${row.id}`);
      if (!trio.capture || !trio.log || !trio.perf) failures.push(`SIMULATOR_VERIFIED_WITHOUT_TRIO:${row.id}`);
      if (!passByAcceptance.has(row.id)) failures.push(`SIMULATOR_VERIFIED_WITHOUT_PASSED_WALKTHROUGH:${row.id}`);
      if (/(90\s*fps|帧率|立体|眼动|手势|捏合|近场|VST|MR|透视|联机|硬件编码|MediaCodec)/i.test(row.item || '')) failures.push(`REAL_DEVICE_ONLY_ITEM_IN_SIMULATOR_BUCKET:${row.id}`);
    }
  }
  if (manifest.device?.type === 'real-device' && !walkthrough.some((step) => step.status === 'pass')) warn.push('REAL_DEVICE_HAS_NO_PASSED_CONTROLLER_STEP');
  if ((manifest.screenshots || []).some((entry) => entry.mode === 'play-mode' || entry.mode === 'scene-view')) warn.push('EDITOR_SCREENSHOTS_DO_NOT_COUNT_AS_DEVICE_CAPTURE');
  return { failures, warn, trio };
}

function auditManifest(manifestPath) {
  const checks = [];
  const artifacts = new Map();
  const add = (id, ok, detail, level = 'FAIL') => checks.push({ id, status: ok ? 'PASS' : level, detail });
  const fail = (id, reason) => checks.push({ id, status: 'FAIL', detail: reason });
  let manifest;
  try {
    manifest = JSON.parse(fs.readFileSync(manifestPath, 'utf8').replace(/^\uFEFF/, ''));
  } catch (error) { fail('manifest:json', error.code === 'ENOENT' ? `MISSING_MANIFEST:${manifestPath}` : `INVALID_JSON:${error.message}`); return { checks, artifacts }; }
  const manifestDir = path.dirname(manifestPath);
  if (!manifest.workspace_root) { fail('manifest:workspace-root', 'MISSING_WORKSPACE_ROOT'); return { checks, artifacts }; }
  let workspaceRoot;
  try { workspaceRoot = path.resolve(manifestDir, manifest.workspace_root); realPath(workspaceRoot); }
  catch (error) { fail('manifest:workspace-root', `INVALID_WORKSPACE_ROOT:${error.message}`); return { checks, artifacts }; }

  const inspectArtifact = (kind, entry, index) => {
    const id = `${kind}[${index}]`;
    try {
      const file = resolveEvidencePath(entry?.path, manifestDir, workspaceRoot);
      const actualHash = hashFile(file.resolved);
      const declared = entry.sha256 || null;
      const hashOk = !declared || (/^[0-9a-f]{64}$/i.test(declared) && declared.toLowerCase() === actualHash);
      add(`${id}:hash`, hashOk, declared ? `declared=${declared}; actual=${actualHash}` : `computed=${actualHash}`);
      if (!hashOk) return;
      const artifact = { kind, path: file.resolved, size: file.size, sha256: actualHash, entry };
      artifacts.set(file.real, artifact);
      if (kind === 'screenshot') {
        add(`${id}:png-limit`, file.size <= PNG_LIMIT, `bytes=${file.size}; limit=${PNG_LIMIT}`);
        if (file.size <= PNG_LIMIT) {
          const png = inspectPng(fs.readFileSync(file.resolved));
          add(`${id}:png`, png.ok, png.ok ? `${png.width}x${png.height}; ${png.note}` : png.reason);
          if (png.ok) {
            artifact.width = png.width; artifact.height = png.height;
            if ((entry.width && entry.width !== png.width) || (entry.height && entry.height !== png.height)) fail(`${id}:dimensions`, 'DECLARED_DIMENSIONS_MISMATCH');
            if (entry.mode === 'spatial' && (png.width !== 1920 || png.height !== 1080)) checks.push({ id: `${id}:spatial-size`, status: 'WARN', detail: `${png.width}x${png.height}; route default=1920x1080` });
          }
        }
        if (!['play-mode', 'scene-view', 'spatial', 'flat', 'window'].includes(entry.mode)) fail(`${id}:mode`, `INVALID_MODE:${entry.mode}`);
      } else if (kind === 'apk') {
        add(`${id}:apk-limit`, file.size <= APK_LIMIT, `bytes=${file.size}; limit=${APK_LIMIT}`);
        if (file.size <= APK_LIMIT) {
          const apk = inspectApk(fs.readFileSync(file.resolved));
          add(`${id}:apk`, apk.ok, apk.ok ? `abis=${apk.abis.join(',')}; native_libraries=${apk.libraries.length}; ${apk.note}` : apk.failures.join('; ') || apk.reason);
          if (apk.ok) artifact.nativeLibraries = apk.libraries.map((library) => library.name);
        }
      } else {
        add(`${id}:nonempty`, file.size > 0, `bytes=${file.size}`);
        if (kind === 'log' && !['build', 'runtime', 'crash'].includes(entry.kind)) fail(`${id}:kind`, `INVALID_LOG_KIND:${entry.kind}`);
        if (kind === 'performance' && !['pico-cli-perf', 'unity-profiler', 'other'].includes(entry.source)) fail(`${id}:source`, `INVALID_PERF_SOURCE:${entry.source}`);
        if (kind === 'performance' && entry.source === 'pico-cli-perf' && !/\.perfetto-trace$/i.test(entry.path || '')) fail(`${id}:trace-extension`, 'PICO_CLI_PERF_REQUIRES_.perfetto-trace');
      }
    } catch (error) { fail(id, error.message); }
  };

  if (manifest.apk && typeof manifest.apk === 'object') inspectArtifact('apk', manifest.apk, 0);
  else fail('apk', 'MISSING_APK');
  for (const [kind, key] of [['screenshot', 'screenshots'], ['log', 'logs'], ['performance', 'performance']]) {
    if (!Array.isArray(manifest[key])) { fail(key, 'MISSING_ARRAY'); continue; }
    if (manifest[key].length > MAX_ITEMS) { fail(key, `TOO_MANY_ITEMS:${manifest[key].length}; limit=${MAX_ITEMS}`); continue; }
    manifest[key].forEach((entry, index) => inspectArtifact(kind, entry, index));
  }
  if (Array.isArray(manifest.controller_walkthrough) && manifest.controller_walkthrough.length > MAX_ITEMS) fail('controller_walkthrough', `TOO_MANY_ITEMS:${manifest.controller_walkthrough.length}; limit=${MAX_ITEMS}`);
  if (Array.isArray(manifest.acceptance) && manifest.acceptance.length > MAX_ITEMS) fail('acceptance', `TOO_MANY_ITEMS:${manifest.acceptance.length}; limit=${MAX_ITEMS}`);

  let semantics;
  try { semantics = validateSemantics(manifest, { artifacts }); }
  catch (error) { fail('manifest:semantics', error.message); semantics = { failures: [], warn: [], trio: {} }; }
  for (const failure of semantics.failures) fail('rule', failure);
  for (const warning of semantics.warn) checks.push({ id: 'warning', status: 'WARN', detail: warning });

  const expectedPaths = [];
  const collect = (entry) => { if (entry && typeof entry.path === 'string') expectedPaths.push(entry.path); };
  collect(manifest.apk);
  for (const key of ['screenshots', 'logs', 'performance']) for (const entry of (manifest[key] || []).slice(0, MAX_ITEMS)) collect(entry);
  for (const step of (manifest.controller_walkthrough || []).slice(0, MAX_ITEMS)) for (const evidence of step.evidence || []) expectedPaths.push(evidence);
  for (const row of (manifest.acceptance || []).slice(0, MAX_ITEMS)) for (const evidence of row.evidence || []) expectedPaths.push(evidence);
  for (const [index, raw] of expectedPaths.entries()) {
    try {
      const file = resolveEvidencePath(raw, manifestDir, workspaceRoot);
      add(`reference[${index}]`, artifacts.has(file.real), artifacts.has(file.real) ? file.resolved : 'REFERENCED_FILE_NOT_DECLARED_AS_ARTIFACT');
    } catch (error) { fail(`reference[${index}]`, error.message); }
  }
  return { checks, artifacts, trio: semantics.trio, manifest };
}

function makePng(width = 1, height = 1) {
  const ihdr = Buffer.alloc(13);
  ihdr.writeUInt32BE(width, 0); ihdr.writeUInt32BE(height, 4); ihdr[8] = 8; ihdr[9] = 2;
  return Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), pngChunk('IHDR', ihdr), pngChunk('IDAT', zlib.deflateSync(Buffer.from([0, 255, 0, 0]))), pngChunk('IEND', Buffer.alloc(0))]);
}

function makeElf(machine = 183) {
  const elf = Buffer.alloc(64);
  elf.write('\x7fELF', 0, 'ascii'); elf[4] = 2; elf[5] = 1; elf.writeUInt16LE(machine, 18);
  return elf;
}

function makeZip(entries) {
  const locals = [];
  const centrals = [];
  let offset = 0;
  for (const entry of entries) {
    const name = Buffer.from(entry.name);
    const data = entry.data;
    const local = Buffer.alloc(30);
    local.writeUInt32LE(0x04034b50, 0); local.writeUInt16LE(20, 4); local.writeUInt32LE(crc32(data), 14); local.writeUInt32LE(data.length, 18); local.writeUInt32LE(data.length, 22); local.writeUInt16LE(name.length, 26);
    locals.push(local, name, data);
    const central = Buffer.alloc(46);
    central.writeUInt32LE(0x02014b50, 0); central.writeUInt16LE(20, 4); central.writeUInt16LE(20, 6); central.writeUInt32LE(crc32(data), 16); central.writeUInt32LE(data.length, 20); central.writeUInt32LE(data.length, 24); central.writeUInt16LE(name.length, 28); central.writeUInt32LE(offset, 42);
    centrals.push(central, name);
    offset += 30 + name.length + data.length;
  }
  const centralBuffer = Buffer.concat(centrals);
  const eocd = Buffer.alloc(22);
  eocd.writeUInt32LE(0x06054b50, 0); eocd.writeUInt16LE(entries.length, 8); eocd.writeUInt16LE(entries.length, 10); eocd.writeUInt32LE(centralBuffer.length, 12); eocd.writeUInt32LE(offset, 16);
  return Buffer.concat([...locals, centralBuffer, eocd]);
}

function selfTest() {
  const tests = [];
  const check = (id, ok, detail) => tests.push({ id, status: ok ? 'PASS' : 'FAIL', detail });
  const png = makePng();
  check('png:valid', inspectPng(png).ok && inspectPng(png).width === 1, 'signed/CRC/IDAT accepted');
  const damaged = Buffer.from(png); damaged[40] ^= 1;
  check('png:crc-reject', !inspectPng(damaged).ok, 'damaged chunk rejected');
  check('elf:aarch64', inspectElfPrefix(makeElf()).ok, 'AArch64 accepted');
  check('elf:x86-reject', !inspectElfPrefix(makeElf(62)).ok, 'x86 rejected');
  const names = ['libil2cpp.so', 'libunity.so', 'libmain.so'];
  const apk = makeZip(names.map((name) => ({ name: `lib/arm64-v8a/${name}`, data: makeElf() })));
  check('apk:valid', inspectApk(apk).ok && inspectApk(apk).libraries.length === 3, 'ARM64 APK accepted');
  const badApk = makeZip([{ name: 'lib/arm64-v8a/libil2cpp.so', data: makeElf(62) }]);
  check('apk:abi-and-required-reject', !inspectApk(badApk).ok && inspectApk(badApk).failures.length >= 2, 'wrong ELF and missing libraries rejected');
  const manifest = {
    schema: 1, run_id: 'self-test', source_commit: 'abcdef0', package_id: PACKAGE_ID,
    device: { type: 'emulator', id: 'emulator-5554' }, screenshots: [{ mode: 'spatial' }],
    logs: [{ kind: 'runtime' }, { kind: 'build' }], performance: [{ source: 'pico-cli-perf', path: 'trace.perfetto-trace' }],
    controller_walkthrough: [{ id: 'w1', status: 'pass', action: 'a', expected: 'e', observed: 'o', evidence: ['p'], acceptance_ids: ['v1'] }],
    acceptance: [
      { id: 'v1', item: 'capture shot', bucket: 'simulator-verified', evidence: ['p'] },
      { id: 'v2', item: '90fps', bucket: 'simulator-verified', evidence: ['p'] },
    ],
  };
  const semantic = validateSemantics(manifest, {});
  check('semantics:reject-90fps', semantic.failures.some((failure) => failure.startsWith('REAL_DEVICE_ONLY_ITEM')), '90fps cannot be simulator-verified');
  manifest.acceptance[1].bucket = 'pending-real-device'; manifest.acceptance[1].reason = 'requires thermal SoC';
  check('semantics:valid-three-buckets', validateSemantics(manifest, {}).failures.length === 0, 'valid emulator and pending rows accepted');
  manifest.controller_walkthrough = [];
  check('semantics:require-walkthrough', validateSemantics(manifest, {}).failures.some((failure) => failure.includes('WITHOUT_PASSED_WALKTHROUGH')), 'receipt alone cannot upgrade');
  check('path:boundary', isInside('F:/pico', 'F:/pico/05/a.log') && !isInside('F:/pico', 'F:/pico-other/a.log'), 'workspace boundary enforced');
  return tests;
}

function emit(checks, options, title, extra = {}) {
  const failed = checks.filter((check) => check.status === 'FAIL').length;
  const warned = checks.filter((check) => check.status === 'WARN').length;
  const prioritized = [...checks.filter((check) => check.status === 'FAIL'), ...checks.filter((check) => check.status === 'WARN'), ...checks.filter((check) => check.status === 'PASS')];
  const visible = prioritized.slice(0, MAX_OUTPUT_CHECKS);
  const omitted = checks.length - visible.length;
  const report = { tool: title, ok: failed === 0, summary: { pass: checks.length - failed - warned, warn: warned, fail: failed }, ...extra, omitted_checks: omitted, checks: visible };
  if (options.json) process.stdout.write(`${JSON.stringify(report, null, 2)}\n`);
  else {
    process.stdout.write(`${title}: ${report.ok ? 'PASS' : 'FAIL'} (${report.summary.pass} pass, ${warned} warn, ${failed} fail)\n`);
    for (const check of visible) process.stdout.write(`${check.status.padEnd(4)} ${check.id}: ${check.detail}\n`);
    if (omitted) process.stdout.write(`OUTPUT_TRUNCATED: ${omitted} lower-priority checks omitted; summary includes all.\n`);
    process.stdout.write('BOUNDARY: file audit only; no visual, runtime, package-signature, or device validation is implied.\n');
  }
  return report.ok ? 0 : 1;
}

function main() {
  const options = optionsOf(process.argv.slice(2));
  if (options.help) {
    process.stdout.write('Usage: node audit-evidence.cjs --manifest <evidence.json> [--json]\n       node audit-evidence.cjs --self-test [--json]\nRead-only; never creates evidence or starts a device.\n');
    return 0;
  }
  if (options.selfTest) return emit(selfTest(), options, 'shotfield-evidence-self-test');
  if (!options.manifest) throw new Error('MISSING_ARGUMENT: --manifest');
  const result = auditManifest(options.manifest);
  return emit(result.checks, options, 'shotfield-evidence-audit', { trio: result.trio || {} });
}

if (require.main === module) {
  try { process.exitCode = main(); }
  catch (error) { process.stdout.write(`FAIL shotfield-evidence-audit: ${error.message}\n`); process.exitCode = 1; }
}

module.exports = { inspectPng, inspectApk, inspectElfPrefix, validateSemantics, auditManifest, selfTest };
