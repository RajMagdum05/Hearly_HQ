import assert from 'node:assert/strict';
import fs from 'node:fs';
import { spawnSync } from 'node:child_process';
import path from 'node:path';

function getPcm(file) {
  const wav = fs.readFileSync(file);
  assert.equal(wav.toString('ascii', 0, 4), 'RIFF');
  for (let offset = 12; offset + 8 <= wav.length;) {
    const id = wav.toString('ascii', offset, offset + 4);
    const size = wav.readUInt32LE(offset + 4);
    if (id === 'fmt ') {
      assert.equal(wav.readUInt16LE(offset + 8), 1);
      assert.equal(wav.readUInt16LE(offset + 10), 1);
      assert.equal(wav.readUInt32LE(offset + 12), 22050);
      assert.equal(wav.readUInt16LE(offset + 22), 16);
    }
    if (id === 'data') return wav.subarray(offset + 8, offset + 8 + size);
    offset += 8 + size + (size % 2);
  }
  throw new Error(`Missing PCM data in ${file}`);
}

export function narrate(info, out) {
  const cues = info.timeline.filter(entry => entry.what.startsWith('say: '));
  const temp = fs.mkdtempSync(path.resolve('.tmp/whiteboard-voice-'));
  const script = path.join(temp, 'lines.json');
  fs.writeFileSync(script, JSON.stringify(cues.map(cue => cue.what.slice(5))));
  const ttsSource = fs.readFileSync('tools/speak-local.ps1', 'utf8');
  const tts = spawnSync('powershell.exe', ['-NoProfile', '-Command', `& { ${ttsSource}\n } -TextFile $env:HEARLY_TTS_INPUT -OutputDirectory $env:HEARLY_TTS_OUTPUT`], {
    windowsHide: true, encoding: 'utf8', env: { ...process.env, HEARLY_TTS_INPUT: script, HEARLY_TTS_OUTPUT: temp },
  });
  if (tts.status !== 0) throw new Error(tts.stderr || tts.error?.message || 'Local speech generation failed');
  const rate = 22050;
  const buffer = Buffer.alloc(44 + Math.ceil(info.T * rate) * 2);
  buffer.write('RIFF'); buffer.writeUInt32LE(buffer.length - 8, 4);
  buffer.write('WAVEfmt ', 8); buffer.writeUInt32LE(16, 16);
  buffer.writeUInt16LE(1, 20); buffer.writeUInt16LE(1, 22);
  buffer.writeUInt32LE(rate, 24); buffer.writeUInt32LE(rate * 2, 28);
  buffer.writeUInt16LE(2, 32); buffer.writeUInt16LE(16, 34);
  buffer.write('data', 36); buffer.writeUInt32LE(buffer.length - 44, 40);
  cues.forEach((cue, i) => {
    const pcm = getPcm(path.join(temp, `${i}.wav`));
    assert.ok(pcm.some(byte => byte !== 0), `Narration line ${i + 1} has no audio`);
    const start = Math.round(cue.t * rate);
    const available = Math.floor(((cues[i + 1]?.t ?? info.T) - cue.t - 0.04) * rate);
    const samples = Math.min(available, pcm.length / 2);
    assert.ok(samples > 0 && pcm.length > 1000);
    // Fit a line into its cue window without clipping the last words.
    for (let sample = 0; sample < samples; sample++) {
      const from = Math.floor(sample * (pcm.length / 2) / samples);
      buffer.writeInt16LE(pcm.readInt16LE(from * 2), 44 + (start + sample) * 2);
    }
  });
  fs.writeFileSync(`${out}/narration.wav`, buffer);
  return `data:audio/wav;base64,${buffer.toString('base64')}`;
}

