// Pulls the embedded Kalam and Caveat woff2 files out of a reference play.html.
import fs from 'node:fs';
const src = process.argv[2];
const html = fs.readFileSync(src, 'utf8');
const re = /@font-face\{font-family:(\w+);font-weight:(\d+);src:url\(data:font\/woff2;base64,([^)]+)\)/g;
let m, css = '';
while ((m = re.exec(html))) {
  const name = `${m[1]}-${m[2]}.woff2`;
  fs.writeFileSync(`harness/fonts/${name}`, Buffer.from(m[3], 'base64'));
  css += `@font-face{font-family:${m[1]};font-weight:${m[2]};src:url(fonts/${name}) format("woff2")}\n`;
  console.log(name);
}
fs.writeFileSync('harness/fonts.css', css);
