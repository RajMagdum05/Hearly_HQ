// Opens a reference scene with its SVG pinned to 1600x1000 page pixels, so
// page pixels == SVG units. Shared by the capture and scoring scripts.
import path from 'node:path';
import { pathToFileURL } from 'node:url';
export const REF_DIR = path.resolve('../../Local/Hearly-Animation-Engine/Hearly-Scenes');
export const SCENES = ['scene-1-why-did-that-number-leave', 'scene-2-missed-reasoning', 'scene-3-silent-editor', 'scene-4-forgotten-moment', 'scene-5-missed-decision', 'scene-6-picture-it', 'scene-7-quiz-me', 'scene-8-meeting-recap'];
export async function openRef(browser, scene) {
  const page = await browser.newPage({ viewport: { width: 1600, height: 1000 }, deviceScaleFactor: 1, reducedMotion: 'no-preference' });
  await page.goto(pathToFileURL(path.join(REF_DIR, scene, 'play.html')).href, { waitUntil: 'domcontentloaded' });
  await page.waitForFunction(() => typeof window.__seek === 'function');
  await page.evaluate(() => document.fonts.ready);
  await page.addStyleTag({ content: 'svg#s{position:fixed!important;left:0;top:0;width:1600px!important;height:1000px!important;z-index:999}' });
  await page.evaluate(() => window.__seek(0));
  return page;
}
export async function pinSvg(page) {
  await page.addStyleTag({ content: 'svg#s{position:fixed!important;left:0;top:0;width:1600px!important;height:1000px!important;z-index:999}' });
}
import os from 'node:os';
// Uses the Chromium build already on this PC (Playwright's downloaded 1255 build).
export const launchOpts = { executablePath: path.join(process.env.LOCALAPPDATA || os.homedir(), 'ms-playwright/chromium_headless_shell-1255/chrome-headless-shell-win64/chrome-headless-shell.exe') };
// C: is full on this PC, so the browser keeps its temp files on R:.
const TMP = path.resolve('.tmp');
launchOpts.env = { ...process.env, TEMP: TMP, TMP };
launchOpts.args = ['--disk-cache-dir=' + TMP];
