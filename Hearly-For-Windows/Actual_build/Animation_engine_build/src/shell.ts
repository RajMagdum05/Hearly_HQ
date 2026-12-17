// The fixed frame every scene shares: app window, notepad, conversation dock.
// Markup and colours copied from the reference scenes.
import type { Scenario } from './types';

export const NS = 'http://www.w3.org/2000/svg';
export const mk = <K extends keyof SVGElementTagNameMap>(tag: K, at: Record<string, string | number>, par?: Element | null): SVGElementTagNameMap[K] => {
  const e = document.createElementNS(NS, tag);
  for (const k in at) e.setAttribute(k, String(at[k]));
  if (par) par.appendChild(e);
  return e;
};
export const txt = (par: Element, x: number, y: number, s: string | number, at: Record<string, string | number> = {}) => {
  const e = mk('text', Object.assign({ x, y }, at), par);
  e.textContent = String(s);
  return e;
};
const esc = (s: string) => s.replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]!));

export function buildShell(svg: SVGSVGElement, sc: Scenario) {
  const lines = (sc.screenLines ?? []).map(l => `<text ${l.id ? `id="scr-${esc(l.id)}"` : ''} x="${l.x}" y="${l.y}" font-family="Consolas,ui-monospace,monospace" font-size="${l.size ?? 26}" fill="${l.color ?? '#d7dae0'}">${esc(l.text)}</text>`).join('');
  svg.setAttribute('viewBox', '0 0 1600 1000');
  svg.innerHTML = `
<defs>
 <pattern id="dots" width="22" height="22" patternUnits="userSpaceOnUse"><rect width="22" height="22" fill="#fbfaf5"/><circle cx="11" cy="11" r="1.1" fill="#d9d4c6"/></pattern>
 <filter id="lift" x="-10%" y="-10%" width="120%" height="125%"><feDropShadow dx="0" dy="10" stdDeviation="14" flood-color="#1b1a16" flood-opacity=".28"/></filter>
 <filter id="glow" x="-60%" y="-60%" width="220%" height="220%"><feGaussianBlur stdDeviation="4" result="b"/><feMerge><feMergeNode in="b"/><feMergeNode in="SourceGraphic"/></feMerge></filter>
 <clipPath id="boardClip"><rect x="30" y="70" width="1010" height="660"/></clipPath>
 <clipPath id="paperClip"><rect x="1070" y="86" width="500" height="644"/></clipPath>
 <linearGradient id="curl" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#ece7da"/><stop offset="1" stop-color="#d8d1c0"/></linearGradient>
</defs>
<rect width="1600" height="1000" fill="#e2dccf"/>
<g id="win" filter="url(#lift)">
 <rect x="30" y="30" width="1010" height="700" rx="14" fill="#1f2124"/>
 <path d="M44 30 H1026 A14 14 0 0 1 1040 44 V70 H30 V44 A14 14 0 0 1 44 30 Z" fill="#f0efec"/>
</g>
<circle cx="56" cy="50" r="6" fill="#d0ceca"/><circle cx="76" cy="50" r="6" fill="#d0ceca"/><circle cx="96" cy="50" r="6" fill="#d0ceca"/>
<text x="535" y="56" text-anchor="middle" font-family="system-ui,sans-serif" font-size="15" font-weight="600" fill="#45464b">${esc(sc.windowTitle)}</text>
<g clip-path="url(#boardClip)">${lines}</g>
${sc.screen ? `<image href="${esc(sc.screen)}" x="30" y="30" width="1010" height="700" preserveAspectRatio="none"/>` : ''}
<g id="ann" fill="none" stroke="#5b9dff" stroke-linecap="round" stroke-linejoin="round" filter="url(#glow)"></g>
<g id="ptr" opacity="0">
 <g id="ptrLabel"><rect id="ptrBg" x="24" y="24" rx="14" height="30" width="130" fill="#3a56d4"/><text id="ptrTx" x="38" y="45" font-family="Kalam" font-weight="700" font-size="18" fill="#fff"></text></g>
 <path d="M0 0 L26 11 L13 14 L9 28 Z" fill="#5b9dff" stroke="#fff" stroke-width="2.5" stroke-linejoin="round" filter="url(#glow)"/>
</g>
<g id="pad">
 <rect x="1076" y="44" width="488" height="694" rx="18" fill="#e9e4d7"/>
 <rect x="1073" y="38" width="494" height="696" rx="18" fill="#f1ede3"/>
 <g filter="url(#lift)"><rect x="1070" y="30" width="500" height="700" rx="18" fill="url(#dots)"/></g>
 <path d="M1088 30 H1552 A18 18 0 0 1 1570 48 V86 H1070 V48 A18 18 0 0 1 1088 30 Z" fill="#16182b"/>
 <g id="logo"><circle cx="1104" cy="58" r="15" fill="#3a56d4"/><g id="logoBars" fill="#fff"></g></g>
 <text x="1128" y="67" font-family="Kalam" font-weight="700" font-size="26" fill="#fbfaf5">hearly</text>
 <text id="padState" x="1212" y="65" font-family="system-ui,sans-serif" font-size="13" fill="#9ea3c2">listening</text>
 <g id="tabs"></g>
 <path d="M1528 86 V140 L1540 130 L1552 140 V86 Z" fill="#ff6b5a"/>
 <g clip-path="url(#paperClip)" id="pages"></g>
 <path d="M1570 690 V712 A18 18 0 0 1 1552 730 H1530 Z" fill="url(#curl)"/>
 <text id="foot" x="1096" y="714" font-family="system-ui,sans-serif" font-size="13" fill="#a19b8b"></text>
 <g id="pen" opacity="0"><path d="M0 0 L8 -26 L18 -22 L6 4 Z" fill="#3a56d4" stroke="#1d2b7a" stroke-width="1.5"/><path d="M0 0 L3 -9 L7 -7 Z" fill="#16182b"/></g>
</g>
<rect x="30" y="752" width="1540" height="232" rx="18" fill="#16182b"/>
<g id="dock"></g>
<g id="measure" opacity="0"></g>`;
  const $ = (id: string) => svg.querySelector('#' + id) as SVGElement;
  return $;
}
