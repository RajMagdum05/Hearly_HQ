// For each reference scene: an image of the app window (for the harness) and every
// text on it with its box (to define live targets).
import fs from 'node:fs';
import { chromium } from 'playwright';
import { openRef, SCENES, launchOpts } from './refpage.mjs';
const browser = await chromium.launch(launchOpts);
const all = {};
for (const sc of SCENES) {
  const page = await openRef(browser, sc);
  await page.evaluate(() => window.__seek(0.2));
  await page.waitForTimeout(100);
  // hide marks and pointer so the window image is clean
  await page.evaluate(() => { for (const id of ['ann', 'ptr', 'chip', 'bridge']) { const e = document.getElementById(id); if (e) e.style.display = 'none'; } });
  await page.screenshot({ path: `harness/screens/${sc.split('-').slice(0, 2).join('-')}.png`, clip: { x: 30, y: 30, width: 1010, height: 700 } });
  all[sc] = await page.evaluate(() => [...document.querySelectorAll('svg#s text')].map(e => { const b = e.getBoundingClientRect(); return { id: e.id || '', text: e.textContent.trim(), x: Math.round(b.x), y: Math.round(b.y), w: Math.round(b.width), h: Math.round(b.height) }; }).filter(r => r.text && r.x < 1045 && r.y < 735 && r.w > 0 && r.y > 60));
  await page.close();
  console.log(sc, all[sc].length);
}
fs.writeFileSync('scenarios/ref-texts.json', JSON.stringify(all, null, 1));
await browser.close();
