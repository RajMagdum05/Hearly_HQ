// Speaks every line of the chosen runs with a voice, and writes harness/voice/<voice>.js:
// window.VOICE[<voice>][<line text>] = { src, dur, words: [[word, seconds], ...] }
// usage: node tools/voice-build.mjs <chatterbox|kokoro|win> [run-name-filter]
import fs from 'node:fs';
import path from 'node:path';
import vm from 'node:vm';
import crypto from 'node:crypto';
import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const workspaceVoice = path.resolve(root, '../../Local/animation-artifacts/voice');
const voiceRoot = process.env.HEARLY_ANIMATION_VOICE_DIR ??
  (fs.existsSync(path.join(root, 'voice/models')) ? path.join(root, 'voice') : workspaceVoice);
const prov = process.argv[2] ?? 'win';
const filter = process.argv[3] ?? 'fixture';
const ctx = { window: {} };
vm.runInNewContext(fs.readFileSync(path.join(root, 'harness/runs.js'), 'utf8'), ctx);
const runs = ctx.window.RUNS.filter(r => r.name.includes(filter));
const texts = new Set();
for (const r of runs) for (const tu of r.turns) for (const b of tu.lesson.beats) for (const s of b.segments) {
  texts.add(s.say);
  if (s.if_target_missing) texts.add(s.if_target_missing.say);
}
const outDir = path.join(root, 'harness/voice', prov);
fs.mkdirSync(outDir, { recursive: true });
const id = t => crypto.createHash('sha1').update(t).digest('hex').slice(0, 12);
const todo = [...texts].filter(t => !fs.existsSync(path.join(outDir, id(t) + '.json'))).map(t => ({ id: id(t), text: t }));
const linesFile = path.join(root, '.tmp', `voice-lines-${prov}.json`);
fs.mkdirSync(path.dirname(linesFile), { recursive: true });
fs.writeFileSync(linesFile, JSON.stringify(todo));
const t0 = Date.now();
if (todo.length) {
  if (prov === 'win') execFileSync('powershell', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', path.join(root, 'tools/voice-win.ps1'), linesFile, outDir], { stdio: 'inherit' });
  else if (prov === 'kokoro') execFileSync(path.join(voiceRoot, '.venv/Scripts/python.exe'), [path.join(root, 'tools/voice-kokoro.py'), linesFile, outDir], { stdio: 'inherit', env: { ...process.env, PYTHONIOENCODING: 'utf-8', HEARLY_ANIMATION_VOICE_DIR: voiceRoot } });
  else if (prov === 'chatterbox') execFileSync(path.join(voiceRoot, '.venv-cb/Scripts/python.exe'), [path.join(root, 'tools/voice-chatterbox.py'), linesFile, outDir], { stdio: 'inherit', env: { ...process.env, PYTHONIOENCODING: 'utf-8', HEARLY_ANIMATION_VOICE_DIR: voiceRoot } });
  else throw new Error('unknown voice ' + prov);
}
const map = {};
let audio = 0, work = 0;
for (const t of texts) {
  const j = JSON.parse(fs.readFileSync(path.join(outDir, id(t) + '.json'), 'utf8').replace(/^﻿/, ''));
  map[t] = { src: `voice/${prov}/${id(t)}.wav`, dur: j.dur, words: j.words };
  audio += j.dur; work += (j.ms ?? 0) / 1000;
}
fs.writeFileSync(path.join(root, 'harness/voice', prov + '.js'), `window.VOICE = window.VOICE || {};\nwindow.VOICE[${JSON.stringify(prov)}] = ${JSON.stringify(map)};\n`);
console.log(`${prov}: ${texts.size} lines (${todo.length} new) · ${audio.toFixed(1)} s of speech · ${work.toFixed(1)} s to make · ${((Date.now() - t0) / 1000).toFixed(1)} s this run`);
