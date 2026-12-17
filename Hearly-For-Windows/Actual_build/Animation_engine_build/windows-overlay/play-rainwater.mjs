import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { mkdir, readFile, rm, writeFile } from 'node:fs/promises';
import path from 'node:path';
import { createInterface } from 'node:readline';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { setTimeout as delay } from 'node:timers/promises';
import { chromium } from 'playwright';
import { PNG } from 'pngjs';

const root = fileURLToPath(new URL('..', import.meta.url));
process.chdir(root);
const { launchOpts } = await import('../tools/refpage.mjs');
const verify = process.argv.includes('--verify');
const windowFlag = process.argv.indexOf('--window');
const target = windowFlag < 0 ? null : process.argv[windowFlag + 1];
const previewFlag = process.argv.indexOf('--preview');
const preview = previewFlag < 0 ? 'out/floating-review/preview.html' : process.argv[previewFlag + 1];
const captureFlag = process.argv.indexOf('--capture');
const liveCapture = captureFlag < 0 ? null : process.argv[captureFlag + 1];
if (windowFlag >= 0 && (!target || !/^\d+$/.test(target))) throw new Error('--window requires the decimal HWND of the rainwater source.');
if (verify && (target || previewFlag >= 0)) throw new Error('Verification uses the original rainwater test fixture.');
if (!preview) throw new Error('--preview requires a floating lesson HTML file.');
if (captureFlag >= 0 && !liveCapture) throw new Error('--capture requires a PNG output path.');
const controlled = verify || (!target && Boolean(liveCapture));

const output = path.resolve('out/windows-overlay');
await mkdir(output, { recursive: true });
const screenshot = liveCapture ? path.resolve(liveCapture) : path.join(output, 'desktop-rainwater.png');
const viewerImage = path.join(output, 'rainwater-source.png');
const build = spawn('dotnet', ['build', 'windows-overlay/Hearly.AnimationOverlay.csproj', '-c', 'Release', '-p:NuGetAudit=false', '--nologo'], {
  windowsHide: true, stdio: 'inherit', env: { ...process.env, DOTNET_CLI_HOME: path.resolve('.tmp/dotnet'), DOTNET_CLI_TELEMETRY_OPTOUT: '1', DOTNET_SKIP_FIRST_TIME_EXPERIENCE: '1' },
});
const [buildStatus] = await once(build, 'close');
if (buildStatus) throw new Error(`Windows overlay build failed (${buildStatus}).`);

const exe = path.resolve('windows-overlay/bin/Release/net10.0-windows/Hearly.AnimationOverlay.exe');
const report = { viewer: [], overlay: [], pointer: null, frames: 0 };
function narrationFrom(wav, time) {
  if (time <= 0) return wav;
  assert.equal(wav.toString('ascii', 36, 40), 'data');
  const sampleBytes = wav.readUInt16LE(32);
  const sampleOffset = Math.round(time * wav.readUInt32LE(24)) * sampleBytes;
  const audio = wav.subarray(44 + sampleOffset);
  const result = Buffer.concat([wav.subarray(0, 44), audio]);
  result.writeUInt32LE(result.length - 8, 4);
  result.writeUInt32LE(audio.length, 40);
  return result;
}

function startNative(args, log, env = process.env) {
  const child = spawn(exe, args, { windowsHide: true, stdio: ['pipe', 'pipe', 'inherit'], env });
  child.stdin.on('error', () => {});
  const lines = createInterface({ input: child.stdout });
  lines.on('line', line => log.push(line));
  const exited = once(child, 'close');
  async function waitFor(predicate) {
    for (let i = 0; i < 100; i++) {
      const line = log.find(predicate);
      if (line) return line;
      if (child.exitCode !== null) throw new Error(`Native process exited (${child.exitCode}) while waiting for ${args[0]}.`);
      await delay(50);
    }
    throw new Error(`Timed out waiting for ${args[0]}.`);
  }
  async function close() {
    child.stdin.end();
    const stopped = await Promise.race([exited.then(() => true), delay(2500, false, { ref: false })]);
    if (!stopped) child.kill();
  }
  return { child, waitFor, close, exited };
}

const browser = await chromium.launch(launchOpts);
let viewer, overlay, narrationPath;
try {
  const page = await browser.newPage({ viewport: { width: 1200, height: 621 }, deviceScaleFactor: 1 });
  await page.goto(pathToFileURL(path.resolve(preview)).href);
  await page.waitForFunction(() => window.floatingPreview && document.querySelector('#pad-handle'));
  const info = await page.evaluate(() => window.floatingPreview.load(0));
  const startTurn = await page.evaluate(() => window.FLOATING_RUNS[0].startTurn);
  const lessonStart = info.timeline.find(entry => entry.what === `turn ${startTurn}`)?.t ?? 0;
  if (verify) assert.equal(info.actions, 13);
  assert.deepEqual(info.skipped, []);
  const aspect = await page.evaluate(() => (window.FLOATING_RUNS[0].stageHeight ?? 828) / 1600);
  await page.setViewportSize({ width: 1200, height: Math.round(1200 * aspect) });
  const data = await page.evaluate(() => window.FLOATING_RUNS[0].sourceImage.split(',')[1]);
  const narration = await page.evaluate(() => window.FLOATING_RUNS[0].narration);
  if (narration) {
    narrationPath = path.join(output, `narration-${process.pid}.wav`);
    await writeFile(narrationPath, narrationFrom(Buffer.from(narration.split(',')[1], 'base64'), lessonStart));
  }
  if (!target) {
    await writeFile(viewerImage, Buffer.from(data, 'base64'));
    viewer = startNative(['viewer', viewerImage, ...(controlled ? ['--verify'] : [])], report.viewer);
  }
  const hwnd = target ?? (await viewer.waitFor(line => /^ready \d+$/.test(line))).split(' ')[1];
  if (target) {
    const probePath = path.join(output, `probe-${process.pid}.png`);
    try {
      const probe = spawn(exe, ['probe', hwnd, probePath], { windowsHide: true, stdio: 'inherit' });
      const [status] = await once(probe, 'close');
      if (status) throw new Error('The target could not be brought to the foreground.');
      const desktop = PNG.sync.read(await readFile(probePath));
      const source = PNG.sync.read(Buffer.from(data, 'base64'));
      const chart = await page.evaluate(() => window.FLOATING_RUNS[0].scenario.targets.chart);
      if (!chart) throw new Error('An external-window lesson requires a chart target for frame matching.');
      const [x0, x1, y0, y1] = [chart.x / 1600, (chart.x + chart.w) / 1600, chart.y / (1600 * aspect), (chart.y + chart.h) / (1600 * aspect)];
      let ink = 0, matched = 0;
      for (let y = Math.ceil(y0 * source.height); y < y1 * source.height; y += 2) {
        for (let x = Math.ceil(x0 * source.width); x < x1 * source.width; x += 2) {
          const index = 4 * (y * source.width + x);
          const pixel = source.data.subarray(index, index + 3);
          if (Math.max(...pixel) - Math.min(...pixel) < 26 || Math.min(...pixel) > 168) continue;
          ink++;
          const dx = Math.round(x * desktop.width / source.width);
          const dy = Math.round(y * desktop.height / source.height);
          const matches = [-2, 0, 2].some(j => [-2, 0, 2].some(i => {
            const start = 4 * ((dy + j) * desktop.width + dx + i);
            return pixel.every((value, channel) => Math.abs(value - desktop.data[start + channel]) < 35);
          }));
          if (matches) matched++;
        }
      }
      if (ink < 50 || matched / ink < 0.70) throw new Error('The current window has moved past the matching whiteboard frame.');
      report.frameMatch = { matched, ink };
      console.log(`Matched ${matched} of ${ink} whiteboard ink samples in the live target.`);
    } finally {
      await rm(probePath, { force: true });
    }
  }
  const overlayEnv = narrationPath ? { ...process.env, HEARLY_OVERLAY_NARRATION: narrationPath } : process.env;
  const captureArgs = verify || liveCapture ? [screenshot, ...(controlled ? ['--controlled'] : [])] : [];
  overlay = startNative(['overlay', hwnd, ...captureArgs], report.overlay, overlayEnv);
  const ready = await overlay.waitFor(line => line.startsWith('ready '));
  const [, , styleText, foregroundPreserved] = ready.split(' ');
  const requiredStyle = 0x08080028;
  assert.equal(Number(styleText) & requiredStyle, requiredStyle);
  assert.equal(foregroundPreserved, 'True');
  const initial = verify ? await overlay.waitFor(line => line.startsWith('bounds ')) : null;
  await page.addStyleTag({ content: `
    html, body, main, #stage { margin: 0; width: 100%; height: 100%; background: transparent; overflow: hidden; }
    main { position: relative; }
    nav, #source, #source-text { display: none; }
    #stage { aspect-ratio: auto; }
    #caption { position: absolute; bottom: 18px; left: 50%; translate: -50%; width: max-content; max-width: 86%; min-height: 0; background: #151723ec; border-radius: 10px; text-align: center; }
    #caption:empty { display: none; }
  ` });

  const mark = info.timeline.find(cue => cue.what === 'mark box on bar_6');
  let captured = false;
  let moved = false;
  const start = performance.now();
  const frameInterval = 1000 / 20;
  const send = async buffer => {
    if (overlay.child.exitCode !== null || overlay.child.stdin.destroyed) return false;
    return new Promise(resolve => overlay.child.stdin.write(buffer, error => resolve(!error)));
  };
  for (;;) {
    const frameStart = performance.now();
    const t = Math.min(info.T, lessonStart + (frameStart - start) / 1000);
    const capture = !captured && ((verify && t >= mark.t + 2.15) || (liveCapture && t >= info.T - 0.4));
    if (verify && !moved && t > 7) {
      viewer.child.stdin.write('move\n');
      moved = true;
    }
    const pointer = await page.evaluate(time => {
      window.floatingPreview.seek(time);
      const ptr = document.querySelector('#ptr');
      const drawn = [...document.querySelectorAll('#ann path')].filter(el => el.getAttribute('d') && Number(el.getAttribute('opacity')) > 0.1);
      return { label: ptr.querySelector('#ptrTx').textContent, opacity: Number(ptr.getAttribute('opacity')), marks: drawn.length };
    }, t);
    const png = await page.screenshot({ omitBackground: true, animations: 'allow' });
    const header = Buffer.alloc(4);
    header.writeInt32LE(png.length | (capture ? 0x40000000 : 0));
    if (!await send(Buffer.concat([header, png]))) break;
    report.frames++;
    if (capture) {
      if (verify) {
        assert.equal(pointer.label, 'height = 1');
        assert.equal(pointer.marks, 4);
        assert.ok(pointer.opacity > 0.8);
      }
      report.pointer = { t, ...pointer };
      await overlay.waitFor(line => line === 'captured');
      captured = true;
    }
    if (t === info.T) break;
    await delay(Math.max(0, frameInterval - (performance.now() - frameStart)));
  }
  if (verify) {
    assert.ok(report.frames > 80 && captured);
    assert.ok(report.viewer.includes('moved'));
    assert.ok(report.overlay.some(line => line.startsWith('bounds ') && line !== initial));
    const desktop = PNG.sync.read(await readFile(screenshot));
    const sample = (x, y) => {
      const offset = 4 * (Math.floor(y * desktop.height / 828) * desktop.width + Math.floor(x * desktop.width / 1600));
      return [...desktop.data.subarray(offset, offset + 3)];
    };
    const paper = sample(1480, 460);
    assert.ok(paper[0] > 225 && paper[1] > 225 && paper[2] > 200, `No desktop notepad at the expected position: ${paper}`);
    const source = PNG.sync.read(await readFile(viewerImage));
    const background = sample(80, 470);
    const sourceOffset = 4 * (Math.floor(470 * source.height / 828) * source.width + Math.floor(80 * source.width / 1600));
    assert.ok(background.every((value, i) => Math.abs(value - source.data[sourceOffset + i]) < 16), 'The underlying rainwater source is absent from the desktop capture.');
    let blue = 0;
    for (let y = 300; y < 375; y += 2) for (let x = 575; x < 692; x += 2) {
      const [r, g, b] = sample(x, y);
      if (b > 175 && r < 175 && b - g > 28 && g - r > 28) blue++;
    }
    assert.ok(blue > 20, `No desktop pointer or marker pixels at the expected position: ${blue}`);
    report.desktopPixels = { paper, background, blueMarkSamples: blue };
    await writeFile(path.join(output, 'verification.json'), JSON.stringify(report, null, 2) + '\n');
    console.log(`Windows overlay verified at ${report.frames} frames. Captured ${screenshot}`);
  } else if (liveCapture && captured) {
    if (narrationPath) assert.ok(report.overlay.includes('narrating'));
    await writeFile(`${screenshot}.json`, JSON.stringify(report, null, 2) + '\n');
    console.log(`Played ${report.frames} lesson frames over the ${target ? 'video window' : 'pinned screenshot window'}. Captured ${screenshot}`);
    await delay(3500);
  } else if (viewer && overlay.child.exitCode === null) {
    console.log('Close the rainwater source window to dismiss the overlay.');
    await viewer.exited;
  }
} finally {
  if (overlay) await overlay.close();
  if (viewer) await viewer.close();
  await browser.close();
  if (narrationPath) await rm(narrationPath, { force: true });
}
