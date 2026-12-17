// Plays a run with a voice in real time and reports how well the clock follows the audio,
// and where each word-anchored move lands against its word.
// usage: node tools/voicecheck.mjs <win|kokoro> "<run name>" [seconds]
import { chromium } from 'playwright';
import { launchOpts } from './refpage.mjs';

const [voice = 'win', run = 'fixture · scene-1', secs = '20'] = process.argv.slice(2);
const browser = await chromium.launch({ ...launchOpts, args: [...(launchOpts.args || []), '--autoplay-policy=no-user-gesture-required'] });
const page = await browser.newPage({ viewport: { width: 1300, height: 900 } });
await page.goto('http://127.0.0.1:5180/index.html?run=' + encodeURIComponent(run));
await page.waitForFunction(() => window.__info);
const info = await page.evaluate(v => window.__voice(v), voice);
const lines = info.lines.filter(l => l.src).length;
const hits = info.onHits;
const far = hits.filter(h => h.word >= 0 && Math.abs(h.at + 0.1 - h.word) > 0.1);
const missed = hits.filter(h => h.word < 0);
await page.evaluate(() => { window.__drift = []; window.__play(); });
const t0 = Date.now();
await page.waitForTimeout(+secs * 1000);
const r = await page.evaluate(() => { const d = window.__drift.slice(10); window.__pause(); return { t: window.__t(), n: d.length, max: Math.max(...d.map(Math.abs)), mean: d.reduce((a, b) => a + Math.abs(b), 0) / (d.length || 1) }; });
console.log(JSON.stringify({ run, voice, lines, T: +info.T.toFixed(1), clockAfter: +r.t.toFixed(2), wall: (Date.now() - t0) / 1000, audioFrames: r.n, driftMeanMs: +(r.mean * 1000).toFixed(1), driftMaxMs: +(r.max * 1000).toFixed(1), wordMoves: hits.length, offWord: far.length, wordNotFound: missed.map(h => h.on) }));
await Promise.race([browser.close(), new Promise(r => setTimeout(r, 3000))]);
process.exit(0);
