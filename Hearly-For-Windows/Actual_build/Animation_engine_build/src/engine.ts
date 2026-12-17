// Hearly notepad engine: model lesson -> timed drawing -> render(t).
// render(t) is a pure function of t, like the reference scenes, so scrubbing,
// replay and audio sync all use the same path.
import { back, braceP, checkP, cl, ellP, eio, eo, head, lerp, lineP, pr, quadP, rectP, rng, setBoil, sketch, tip, underP, type Pt } from './sketch';
import { buildShell, mk, txt } from './shell';
import type { Action, Box, Conversation, LiveTarget, Segment, Turn } from './types';
import { columnHeights, validColumnFill } from './columns';

export const INK = '#1f2547', BLUE = '#3a56d4', RED = '#d6402f', ORANGE = '#e8590c', GREEN = '#2b8a3e', GREY = '#7d7867', HL = '#ffcf4d', BEIGE = '#cfc9b8', PAPER = '#fbfaf5';
const ROLE_COLOR: Record<string, string> = { focus: BLUE, in: ORANGE, out: RED, wrong: RED, good: GREEN, note: GREY };

// timing, measured from scene 1 (see PLAN.md "timing")
export const TIMING = {
  // scene 1's lines: about 1.25 s plus 36 characters a second (the real voice replaces this)
  charsPerSec: 36, lineBase: 1.25, minLine: 1.4, lineGap: 0.4,
  learnerType: 1.3, think: 2.6, titleAt: 0.3, firstLine: 1.4, nextQuestion: 0.8,
  pageIn: 0.7, pageOut: 0.55,
};

// notepad geometry
const TEXT_KINDS = new Set(['label', 'equation', 'code', 'quote', 'heading', 'lead']);
const PX0 = 1100, PX1 = 1548, FLOW0 = 160, PAGE_BOTTOM = 700, GAP = 14, SEG_GAP = 24;

const right0 = (a: Action) => !!a.right_of;
const sh = (s: string) => s.replace(/(^|[\s(\[,=:+*/])-(?=\d)/g, '$1−');

interface Stroke { el: SVGPathElement; pts: Pt[] | (() => Pt[]); a: number; b: number; seed: number; R: number; passes?: number }
interface Write { el: SVGTextElement; a: number; b: number; clip?: { r: SVGRectElement; b: DOMRect } }
interface Obj {
  id: string; kind: string; page: number; g: SVGGElement;
  box: Box; parts: Box[]; texts: SVGTextElement[]; partTexts: SVGTextElement[]; partStrokes: Stroke[];
  frameOf?: string; moves?: { a: number; from: [number, number]; to: [number, number] }[]; range?: [number, number];
  columns?: { heights: number[]; filled: number[]; baseline: number; unit: number; liftEnds: number[] };
  stroke?: Stroke; cursorY?: number; parentCard?: Obj; dimmed?: boolean; pad?: [number, number]; tb?: Box; line?: { x: number; base: number; size: number; weight: number; s: string }; nl?: { y: number; xs: number[] }; st?: Stairs; hits?: { quoteEnd: number[]; y: number[] }; mom?: { n: number; y: number; boxes: Box[] }; nest?: { x0: number; y0: number; n: number; key?: { g: SVGGElement; x: number; y: number; travel: { a: number; dx: number; dy: number }[] }; c?: Pt }; story?: { y: number; n: number }; answered?: boolean; quiz?: boolean; vEnd?: number[]; first?: boolean; sum?: { base: number; y: number; cols: Map<string, number> };
}
interface Mark { kind: string; a: number; d: number; tgt: LiveTarget; el: SVGPathElement; seed: number; gone: number; dim: number }
interface Ptr { on: number; a: number; b: number; at: Pt; label: string; gone: number; off: number }
interface Stairs { N: number; x0: number[]; x1: number[]; y: number[]; fs: number; drawn: number; hops: { a: number; to: number }[]; show: number; dot: SVGCircleElement }
interface Page { g: SVGGElement; a: number; b: number; title: string; source?: string }
interface DockTurn { who: 'L' | 'H'; a: number; text?: string; lines?: [number, number, string, [string, number][]][]; g?: SVGGElement; bg?: SVGRectElement; lab?: SVGTextElement; tx?: SVGTextElement; bars?: SVGRectElement[]; cur?: number; sp?: SVGTSpanElement[]; fullW?: number }

export interface CompiledInfo { T: number; pages: number; actions: number; skipped: string[]; branches: string[]; overflowPages: number; timeline: { t: number; what: string }[]; lines: { start: number; end: number; say: string; src?: string }[]; pageStarts: number[]; onHits: { on: string; word: number; at: number; op: string }[] }
// what a voice made for one line: its audio, its length and when each word starts (seconds from the line start)
export interface VoiceLine { src?: string; dur: number; words: [string, number][] }
export type VoiceMap = Record<string, VoiceLine>;

export class Engine {
  svg: SVGSVGElement;
  $!: (id: string) => SVGElement;
  T = 0;
  t = 0;
  info!: CompiledInfo;
  private SK: Stroke[] = [];
  private WR: Write[] = [];
  private DYN: ((t: number) => Pt | null | void)[] = [];
  private colorTracks = new Map<Element, { base: string; ch: [number, string][] }>();
  private opTracks = new Map<Element, { base: number; ch: [number, number, number][] }>();
  private objs = new Map<string, Obj>();
  private marks: Mark[] = [];
  private ptrs: Ptr[] = [];
  private pages: Page[] = [];
  private dock: DockTurn[] = [];
  private seedN = 1;
  private bars: SVGRectElement[] = [];
  private tabs: { c: SVGCircleElement; tx: SVGTextElement }[] = [];
  private conv!: Conversation;
  private clips = 0;
  private voice: VoiceMap | null = null;

  constructor(svg: SVGSVGElement) { this.svg = svg; }

  // ---------- public
  load(conv: Conversation, voice?: VoiceMap) {
    this.conv = conv; this.voice = voice ?? null;
    this.SK = []; this.WR = []; this.DYN = []; this.colorTracks.clear(); this.opTracks.clear(); this.objs.clear();
    this.marks = []; this.ptrs = []; this.pages = []; this.dock = []; this.seedN = 1; this.clips = 0; this.cardFlow = []; this.lastOut = null; this.tray = null; this.asks = []; this.lastSum = null; this.bars = [];
    this.$ = buildShell(this.svg, conv.scenario);
    for (let i = 0; i < 3; i++) this.bars.push(mk('rect', { x: 1096 + i * 6, width: 3.5, rx: 1.75 }, this.$('logoBars')));
    this.info = { T: 0, pages: 0, actions: 0, skipped: [], branches: [], overflowPages: 0, timeline: [], lines: [], pageStarts: [], onHits: [] };
    this.compile();
    // pages are measured with everything visible, then text clips are prepared
    this.pages.forEach(p => (p.g.style.display = ''));
    this.WR.forEach(w => this.prepClip(w));
    const n = this.pages.length;
    this.tabs = this.pages.map((_, i) => {
      const x = 1508 - (n - 1 - i) * 26;
      const g = mk('g', {}, this.$('tabs'));
      return { c: mk('circle', { cx: x, cy: 58, r: 10 }, g), tx: txt(g, x, 63, i + 1, { 'text-anchor': 'middle', 'font-family': 'system-ui,sans-serif', 'font-size': 12, 'font-weight': 700 }) };
    });
    this.dock.forEach(tu => { if (tu.who === 'L') { tu.tx!.textContent = tu.text!; tu.fullW = tu.tx!.getComputedTextLength(); tu.tx!.textContent = ''; } });
    this.info.T = this.T; this.info.pages = this.pages.length; this.info.pageStarts = this.pages.map(p => p.a);
    this.render(0);
    return this.info;
  }

  // ---------- measuring
  private measure(s: string, size: number, weight = 400, family = 'Kalam') {
    const e = txt(this.$('measure'), 0, 0, s, { 'font-family': family, 'font-size': size, 'font-weight': weight });
    const w = e.getComputedTextLength();
    e.remove();
    return w;
  }
  private wrap(s: string, size: number, weight: number, maxW: number): string[] {
    const words = s.split(/\s+/).filter(Boolean), out: string[] = [];
    let line = '';
    for (const w of words) {
      const cand = line ? line + ' ' + w : w;
      if (line && this.measure(cand, size, weight) > maxW) { out.push(line); line = w; } else line = cand;
    }
    if (line) out.push(line);
    return out.length ? out : [''];
  }

  // ---------- primitives (mirror the reference helpers)
  private stroke(par: Element, pts: Pt[] | (() => Pt[]), a: number, b: number, st: Record<string, string | number> = {}): Stroke {
    const R = Number(st.R ?? 1.5), passes = st.passes !== undefined ? Number(st.passes) : undefined;
    delete st.R; delete st.passes;
    const el = mk('path', Object.assign({ fill: 'none', stroke: INK, 'stroke-width': 2.4, 'stroke-linecap': 'round', 'stroke-linejoin': 'round' }, st), par);
    const it: Stroke = { el, pts, a, b, seed: this.seedN++, R, passes };
    this.SK.push(it);
    return it;
  }
  private write(par: Element, x: number, y: number, s: string, a: number, b: number, at: Record<string, string | number> = {}) {
    const el = txt(par, x, y, sh(s), Object.assign({ 'font-family': 'Kalam', 'font-size': 26, fill: INK }, at));
    this.WR.push({ el, a, b });
    return el;
  }
  private prepClip(w: Write) {
    const b = w.el.getBBox(), id = 'c' + this.clips++;
    const cp = mk('clipPath', { id }, this.svg.querySelector('defs'));
    const r = mk('rect', { x: b.x - 6, y: b.y - 14, height: b.height + 28, width: 0 }, cp);
    w.el.setAttribute('clip-path', `url(#${id})`);
    w.clip = { r, b };
  }
  private reveal(w: Write, p: number): Pt | null {
    if (!w.clip) return null;
    const wd = (w.clip.b.width + 12) * p;
    w.clip.r.setAttribute('width', String(wd));
    return [w.clip.b.x - 6 + wd, w.clip.b.y + w.clip.b.height * 0.8];
  }
  private color(el: Element, t: number, c: string) {
    let tr = this.colorTracks.get(el);
    if (!tr) { tr = { base: el.getAttribute('fill') ?? INK, ch: [] }; this.colorTracks.set(el, tr); }
    tr.ch.push([t, c]);
  }
  private fade(el: Element, t: number, to: number, d = 0.4) {
    let tr = this.opTracks.get(el);
    if (!tr) { tr = { base: Number(el.getAttribute('opacity') ?? 1), ch: [] }; this.opTracks.set(el, tr); }
    tr.ch.push([t, to, d]);
  }

  // ---------- compile
  private compile() {
    const sc = this.conv.scenario;
    let t = 0.4;
    let curPage = -1;
    let flowY = FLOW0;
    let lastNode: Obj | null = null;
    let prevTurnEnd = 0;
    let curSource: string | undefined;
    let lastFlowKind = '', lastFlowPage = -1;

    const newPage = (title: string, at: number, cont = false, plain = false, bare = false) => {
      if (this.pages.length) this.pages[this.pages.length - 1].b = at;
      const g = mk('g', {}, this.$('pages'));
      this.pages.push({ g, a: at, b: 1e9, title, source: curSource });
      curPage = this.pages.length - 1;
      const tt = cont ? title + ' (cont.)' : title;
      const tw = Math.min(this.measure(sh(tt), 30, 700), PX1 - PX0);
      const d = cl(tt.length * 0.04, 0.6, 1.2);
      if (!bare) this.write(g, PX0, 134, tt, at + TIMING.titleAt, at + TIMING.titleAt + d, { 'font-weight': 700, 'font-size': 30 });
      if (!plain && !bare) this.stroke(g, underP(PX0, PX0 + tw + 8, 146), at + TIMING.titleAt + d - 0.05, at + TIMING.titleAt + d + 0.2, { stroke: BLUE, 'stroke-width': 2.2 });
      flowY = bare ? FLOW0 - 56 : FLOW0; lastNode = null;
      if (cont) this.info.overflowPages++;
      this.info.timeline.push({ t: at, what: `page ${curPage + 1}: ${title}` });
    };

    // reserve vertical space; flips to a continuation page when full
    const place = (h: number, at: number, opt: { below?: string; x?: number; y?: number; hold?: boolean } = {}): { x: number; y: number; g: SVGGElement } => {
      for (const cf of this.cardFlow) if (cf.page === curPage) flowY = Math.max(flowY, cf.card.box.y + cf.card.box.h + GAP);
      let y = Math.max(flowY, opt.y ?? 0), x = opt.x ?? PX0;
      if (opt.below && this.objs.has(opt.below)) { const o = this.objs.get(opt.below)!; if (o.page === curPage) { y = Math.max(y, o.box.y + o.box.h + GAP); x = o.box.x; } }
      if (h > 0 && y + h > PAGE_BOTTOM && flowY > FLOW0 + 1) { newPage(this.pages[curPage].title, at - 0.75, true); y = FLOW0; }
      flowY = Math.max(flowY, opt.hold ? y : y + h + GAP);
      return { x, y, g: this.pages[curPage].g };
    };

    const turns = this.conv.turns;
    turns.forEach((turn, ti) => {
      // learner bubble
      const own = !turn.question;
      // a page that hands the learner a try ("your turn") keeps its title plain; other Hearly-led pages are underlined
      const plainTitle = own && /your turn/i.test(turn.source ?? '');
      const qa = ti === 0 ? 0.4 : prevTurnEnd + (own ? 0.2 : TIMING.nextQuestion);
      if (!own) this.dock.push({ who: 'L', a: qa, text: sh(turn.question) });
      // a reply to Hearly's own question comes back quickly (scene 2 "4 leaves?", scene 3 "0, 1, 2…")
      const prevSays = ti ? turns[ti - 1].lesson.beats.flatMap(b => b.segments.map(sg => sg.say ?? '')) : [];
      const answersHer = /\?\s*$/.test(prevSays[prevSays.length - 1] ?? '');
      const H = own ? qa + 0.4 : qa + (turn.question.length < 16 || answersHer ? 1.4 : turn.question.length > 55 ? 2.8 : TIMING.think);
      this.asks.forEach(q => { if (q.off === undefined) q.off = qa; });
      const hd: DockTurn = { who: 'H', a: H, lines: [] };
      this.dock.push(hd);
      // the live marks from the turn before settle
      this.marks.forEach(m => { if (m.dim > 1e8) m.dim = qa; });
      this.ptrs.forEach(p => { if (p.off > 1e8) p.off = qa; });

      const title = turn.lesson.title || shortTitle(turn.question);
      curSource = turn.source ?? sc.source;
      this.info.timeline.push({ t: H, what: `turn ${ti + 1}` });
      // a follow-up that builds on objects already drawn stays on their page
      const prevIds = new Set(this.objs.keys());
      const refs = turn.lesson.beats.flatMap(b => b.segments.flatMap(sg => sg.actions ?? [])).flatMap(x => [x.object, x.from, x.to, x.op === 'show' ? undefined : x.row, x.right_of, x.below, x.in, x.op === 'move' ? x.id : undefined]);
      const builds = curPage >= 0 && (refs.some(r => r && prevIds.has(r.split(':')[0])) || (!!turn.lesson.title && turn.lesson.title === this.pages[curPage]?.title && ti > 0));
      if (builds) this.info.timeline.push({ t: H, what: `page ${curPage + 1} continues` }); else {
        const first = turn.lesson.beats[0]?.segments[0]?.actions?.[0];
        const bare = !!first && first.op === 'show' && first.kind === 'question' && String(Array.isArray(first.content) ? first.content[0] : first.content ?? '').split('|')[0].trim() === title.trim();
        newPage(title, H, false, plainTitle, bare);
      }
      // the first answer opens after a longer look; later ones start sooner, a reply to her own question sooner still
      t = H + (own ? 0.4 : answersHer ? 0.5 : TIMING.firstLine);
      let turnEnd = 0;
      const missing = new Set(turn.missing ?? []);

      const segs: Segment[] = turn.lesson.beats.flatMap(b => b.segments);
      for (const seg0 of segs) {
        let seg: { say: string; actions: Action[] } = seg0;
        if (seg0.if_target_missing) {
          const tg = seg0.if_target_missing.target;
          if (missing.has(tg) || !sc.targets[tg]) { seg = seg0.if_target_missing; this.info.branches.push(`turn ${ti + 1}: target ${tg} missing, alternate line used`); }
        }
        const say = sh(seg.say);
        // with a voice, the line lasts as long as its audio and each word sits where the voice says it
        const vl = this.voice?.[seg.say];
        const speak = vl ? vl.dur : Math.max(TIMING.minLine, TIMING.lineBase + say.length / TIMING.charsPerSec);
        const start = t, end = start + speak;
        const words: [string, number][] = vl ? vl.words.map(([w, o]) => [w, start + o] as [string, number]) : wordTimes(say, start, end);
        this.info.lines.push({ start, end, say, src: vl?.src });
        hd.lines!.push([start, end, say, words]);
        this.info.timeline.push({ t: start, what: `say: ${say}` });
        let c = start + 0.15, lastStart = start, prevText = false, firstShow = true;
        for (const a of seg.actions ?? []) {
          // screen marks run beside the notepad drawing, from the start of their line (as in the references)
          const side = a.op === 'mark';
          // two lines of text in one spoken line sit closer together (scene 1, page 2)
          const isText = a.op === 'show' && TEXT_KINDS.has(a.kind ?? '') && !a.right_of && !a.in && !a.below;
          if (isText && prevText) flowY -= 12;
          // a label under the label of the line before stays close too (scene 4, page 2)
          else if (isText && a.kind === 'label' && a.role !== 'note' && lastFlowKind === 'label' && lastFlowPage === curPage) flowY -= 8;
          const segFirst = firstShow && a.op === 'show';
          if (a.op === 'show') firstShow = false;
          if (a.op === 'show' && !a.right_of && !a.in) { lastFlowKind = a.role === 'note' ? 'note' : a.kind ?? ''; lastFlowPage = curPage; }
          if (!side) prevText = isText;
          let at = side ? start + 0.1 : c;
          if (a.on) { const w = findWord(words, a.on); if (w !== null) { at = Math.max(start, w - 0.1); this.info.onHits.push({ on: a.on, word: w, at, op: a.op + (a.id ? ' ' + a.id : a.object ? ' ' + a.object : '') }); } else this.info.onHits.push({ on: a.on, word: -1, at, op: a.op }); }
          const d = this.action(a, at, { turn, ti, missing, place, newPage: (tt: string, when: number, plain?: boolean) => newPage(tt, when, false, !!plain), setFlow: (y: number) => { flowY = y; }, getLastNode: () => lastNode, setLastNode: (o: Obj | null) => (lastNode = o), page: () => curPage, H, segFirst, atTop: () => flowY <= FLOW0 + 1, pull: (dy: number) => { flowY -= dy; } });
          this.info.actions++;
          if (side) turnEnd = Math.max(turnEnd, at + d); else { c = Math.max(c, at + d * 0.75); lastStart = Math.max(lastStart, at); turnEnd = Math.max(turnEnd, at + d); }
        }
        t = Math.max(end + TIMING.lineGap, lastStart + 0.3);
        turnEnd = Math.max(turnEnd, c);
      }
      for (const f of this.objs.values()) {
        if (!f.frameOf || !f.moves?.length || f.dimmed) continue;
        const row = this.objs.get(f.frameOf)!;
        const far = Math.max(f.range![1], ...f.moves.map(m => m.to[1]));
        row.partStrokes.forEach((st, i) => { if (i > far) { st.el.setAttribute('opacity', '0.45'); row.partTexts[i]?.setAttribute('opacity', '0.45'); } });
        f.dimmed = true;
      }
      prevTurnEnd = Math.max(t, turnEnd + 0.4);
    });
    this.marks.forEach(m => { if (m.dim > 1e8) m.dim = 1e9; });
    this.T = prevTurnEnd + 1.2;

    // dock elements, as in the reference
    const dockG = this.$('dock');
    this.dock.forEach(tu => {
      tu.g = mk('g', { opacity: 0 }, dockG);
      if (tu.who === 'L') {
        tu.bg = mk('rect', { height: 50, rx: 25, fill: '#eef0ff' }, tu.g);
        tu.lab = txt(tu.g, 0, 0, sc.learner ?? 'Learner', { 'font-family': 'system-ui,sans-serif', 'font-size': 12, 'font-weight': 700, fill: '#8f95c4', 'text-anchor': 'end' });
        tu.tx = txt(tu.g, 0, 0, '', { 'font-family': 'system-ui,sans-serif', 'font-size': 19, fill: '#16182b' });
      } else {
        tu.bars = []; for (let i = 0; i < 5; i++) tu.bars.push(mk('rect', { width: 4, rx: 2, fill: '#7f97ff' }, tu.g));
        tu.lab = txt(tu.g, 0, 0, 'Hearly', { 'font-family': 'system-ui,sans-serif', 'font-size': 12, 'font-weight': 700, fill: '#7f97ff' });
        tu.tx = txt(tu.g, 0, 0, '', { 'font-family': 'Kalam', 'font-size': 27, fill: '#fbfaf5' });
        tu.cur = -1;
      }
    });
    // live marks
    this.marks.forEach(m => { m.el = mk('path', { 'stroke-width': m.kind === 'ring' ? 4.5 : 4 }, this.$('ann')); });
  }

  // one model action -> drawing items. Returns how long it takes to draw.
  private action(a: Action, at: number, ctx: { turn: Turn; ti: number; missing: Set<string>; newPage: (title: string, at: number, plain?: boolean) => void; setFlow: (y: number) => void; place: (h: number, at: number, o?: { below?: string; x?: number; y?: number; hold?: boolean }) => { x: number; y: number; g: SVGGElement }; getLastNode: () => Obj | null; setLastNode: (o: Obj | null) => void; page: () => number; H: number; segFirst?: boolean; atTop: () => boolean; pull: (dy: number) => void }): number {
    const sc = this.conv.scenario;
    const roleC = (r?: string, dflt = BLUE) => (r ? ROLE_COLOR[r] ?? dflt : dflt);
    const content = (): string[] => (Array.isArray(a.content) ? a.content.map(String) : a.content === undefined ? [] : [String(a.content)]);
    const newObj = (kind: string, g: SVGGElement, box: Box): Obj => {
      const og = mk('g', {}, g);
      const o: Obj = { id: a.id ?? `_${this.seedN}`, kind, page: ctx.page(), g: og, box, parts: [], texts: [], partTexts: [], partStrokes: [] };
      this.objs.set(o.id, o);
      return o;
    };
    const resolve = (ref?: string): { o: Obj; box: Box; part?: number; sub?: boolean } | null => {
      if (!ref) return null;
      const [base, idx] = ref.split(':');
      const o = this.objs.get(base);
      if (!o) return null;
      if (idx !== undefined && o.parts[Number(idx)]) return { o, box: o.parts[Number(idx)], part: Number(idx) };
      if (idx !== undefined && isNaN(Number(idx)) && o.line) {
        const L = o.line, k = L.s.indexOf(idx);
        if (k >= 0) return { o, box: { x: L.x + this.measure(L.s.slice(0, k), L.size, L.weight), y: L.base - 0.78 * L.size, w: this.measure(idx, L.size, L.weight), h: 0.95 * L.size }, sub: true };
      }
      if (o.frameOf) return { o, box: this.frameBox(o, at) };
      return { o, box: o.box };
    };
    const textsOf = (r: { o: Obj; part?: number }) => (r.part !== undefined ? [r.o.partTexts[r.part]].filter(Boolean) : r.o.texts.concat(r.o.partTexts));
    const skip = (why: string) => { this.info.skipped.push(`turn ${ctx.ti + 1}: ${a.op} ${why}`); return 0; };
    const inCard = a.in ? this.objs.get(a.in) : undefined;

    // a card grows to hold what is put in it, and so do the cards around it
    const grow = (c: Obj) => {
      c.box.h = Math.max(c.box.h, c.cursorY! - c.box.y + 6);
      const pc = c.parentCard;
      if (pc) { pc.cursorY = Math.max(pc.cursorY!, c.box.y + c.box.h + 12); grow(pc); }
    };
    // places a block of height h, honouring `in` (card) and `below`
    const block = (h: number, x0?: number) => {
      if (inCard && inCard.cursorY !== undefined) {
        const y = inCard.cursorY; inCard.cursorY += h + 10;
        grow(inCard);
        ctx.place(0, at, { hold: true }); // keeps the page flow below the card
        return { x: inCard.box.x + 20, y, g: inCard.g.parentNode as SVGGElement };
      }
      return ctx.place(h, at, { below: a.below, x: x0 });
    };

    switch (a.op) {
      case 'page': {
        // forced new page with its own title
        ctx.newPage(a.title ?? a.text ?? 'Next', at, true);
        if (a.label) this.pages[this.pages.length - 1].source = a.label;
        return TIMING.titleAt + 0.9;
      }
      case 'show': {
        const kind = a.kind!;
        if (kind === 'columns') {
          const heights = columnHeights(a.content);
          if (!heights) return skip('columns require 1 to 12 heights from 0 to 12');
          if (a.in || a.right_of) return skip('columns require their own row of the notepad');
          const highest = Math.max(1, ...heights);
          const unit = Math.floor(Math.min(49, (PX1 - PX0 - 24) / heights.length, 245 / highest));
          const width = unit * heights.length;
          const pl = ctx.place(highest * unit + 80, at, { below: a.below });
          const x = PX0 + (PX1 - PX0 - width) / 2;
          const baseline = pl.y + highest * unit + 34;
          const o = newObj(kind, pl.g, { x, y: pl.y + 34, w: width, h: highest * unit });
          o.columns = { heights, filled: [...heights], baseline, unit, liftEnds: [] };
          this.stroke(o.g, lineP(x - 10, baseline + 1, x + width + 10, baseline + 1), at, at + 0.42, { R: 0.7 });
          heights.forEach((height, index) => {
            const left = x + index * unit;
            const start = at + 0.2 + index * 0.1;
            const liftEnd = start + height * 0.1 + 0.28;
            o.columns!.liftEnds.push(liftEnd);
            o.parts.push({ x: left + 1, y: baseline - Math.max(height, 0.25) * unit, w: unit - 2, h: Math.max(height, 0.25) * unit });
            for (let block = 0; block < height; block++) {
              const y = baseline - (block + 1) * unit;
              const square = mk('rect', { x: left + 1.2, y: y + 1.2, width: unit - 2.4, height: unit - 2.4, rx: 1.5, fill: '#e4d9be', opacity: 0, 'data-column-block': index }, o.g);
              const when = start + block * 0.1;
              this.fade(square, when, 1, 0.26);
              this.stroke(o.g, rectP(left + 1.2, y + 1.2, unit - 2.4, unit - 2.4), when, when + 0.27, { 'stroke-width': 1.7, R: 0.6 });
            }
            o.partTexts.push(this.write(o.g, left + unit / 2, baseline + 28, String(height), liftEnd - 0.18, liftEnd + 0.03, { 'text-anchor': 'middle', 'font-size': 23, 'font-weight': 700 }));
          });
          return Math.max(...o.columns.liftEnds) - at + 0.1;
        }
        if (kind === 'row' || kind === 'timeline') {
          let items = content();
          if (items.length === 1 && kind === 'row') items = items[0].split(/[,\s]+/).filter(Boolean);
          items = items.map(sh);
          const n = Math.max(1, items.length);
          if (kind === 'row') {
            // sizes as the references draw them:
            //  first row on a page: 8 cells 46 x 52 on 52 (scene 1), 4 cells 50 x 50 on 58 indented 30 (scene 2)
            //  later rows: 4 cells 44 x 46 on 50 (scene 1), 5 cells 56 x 56 on 64 (scene 2); a labelled answer row 40 x 38 on 46
            const first = ctx.atTop() && !inCard && !a.right_of;
            const afterQ = !first && !inCard && !a.right_of && [...this.objs.values()].some(x => x.kind === 'question' && x.page === ctx.page() && x === [...this.objs.values()].filter(y => y.page === ctx.page()).pop());
            const lab = a.label ? sh(a.label) : '';
            const labW = lab ? this.measure(lab, 23, 700) + 20 : 0;
            const small = !first && !!lab;
            const id = a.id ?? '';
            const later = ctx.turn.lesson.beats.flatMap(b => b.segments.flatMap(sg => sg.actions ?? []));
            const tagged = a.next !== undefined || later.some(x => x.op === 'highlight' && x.role === 'in' && (x.object ?? '').startsWith(id + ':'));
            const [W0, P0, H0, IND, FS] = afterQ ? [56, 64, 56, 30, 30] : inCard ? [40, 50, 40, 0, 24] : small ? [40, 46, 38, 12, 23] : n <= 4 ? (first ? [50, 58, 50, 30, 27] : [44, 50, 46, 12, 25]) : n === 5 ? [56, 64, 56, 12, 28] : [46, 52, 52, 12, 27];
            let fs = FS;
            const maxTw = Math.max(...items.map(s => this.measure(s, fs, 700)));
            let W = Math.max(W0, maxTw + 12), P = W + (P0 - W0);
            const avail = (inCard ? inCard.box.w - 40 : PX1 - PX0 - 20 - labW);
            if (n * P > avail) { P = avail / n; W = P - 6; fs = Math.max(16, Math.min(27, Math.floor(27 * W / (maxTw + 18)))); }
            const H = W < 40 && !small ? 34 : H0;
            const top = afterQ ? 16 : right0(a) || inCard ? 0 : first ? (tagged ? 46 : 16) : small ? 14 : tagged ? 44 : 2;
            const right = a.right_of ? resolve(a.right_of) : null;
            const pl = right ? { x: right.box.x + right.box.w + 24, y: right.box.y, g: right.o.g.parentNode as SVGGElement } : block(H + top + (inCard ? 0 : first ? 0 : small ? 12 : 34), PX0 + IND);
            const X = pl.x + (lab ? labW - 16 : 0) + (inCard ? 4 : 0), Y = pl.y + top;
            const o = newObj('row', pl.g, { x: X, y: Y, w: n * P - 6, h: H });
            o.first = first; o.quiz = afterQ;
            const cellC = a.role ? roleC(a.role) : INK;
            if (lab) o.texts.push(this.write(o.g, PX0, Y + H * 0.68, lab, at, at + 0.4, { 'font-size': 23, 'font-weight': 700 }));
            items.forEach((s, i) => {
              const st = this.stroke(o.g, rectP(X + i * P, Y, W, H), at + i * 0.1, at + 0.3 + i * 0.1, { 'stroke-width': a.role ? 2.4 : 2.2, stroke: cellC, 'stroke-dasharray': i === a.next || (a.end === 'open' && i === n - 1) ? '3 7' : 'none' });
              if (i === a.next) this.write(o.g, X + i * P + W / 2 - 20, Y - 14, 'next', at + 0.6, at + 0.9, { 'font-size': 19, fill: GREY });
              const tx = this.write(o.g, X + i * P + W / 2, Y + H * 0.72, s, at + 0.1 + i * 0.1, at + 0.35 + i * 0.1, { 'text-anchor': 'middle', 'font-weight': 700, 'font-size': fs, fill: cellC });
              o.parts.push({ x: X + i * P, y: Y, w: W, h: H });
              o.partTexts.push(tx); o.partStrokes.push(st);
            });
            return 0.35 + 0.1 * n;
          }
          // timeline: a line with ticks and labels underneath
          const pl = block(70);
          const x0 = pl.x + 10, x1 = (inCard ? inCard.box.x + inCard.box.w - 20 : PX1 - 10), y = pl.y + 22;
          const o = newObj('timeline', pl.g, { x: x0, y: pl.y, w: x1 - x0, h: 70 });
          this.stroke(o.g, lineP(x0, y, x1, y), at, at + 0.5, { 'stroke-width': 2.4 });
          this.stroke(o.g, [[x1 - 12, y - 7], [x1, y], [x1 - 12, y + 7]], at + 0.45, at + 0.6, { 'stroke-width': 2.4, R: 0.8, passes: 1 });
          const step = (x1 - x0 - 30) / Math.max(1, n - 1 || 1);
          items.forEach((s, i) => {
            const x = n === 1 ? (x0 + x1) / 2 : x0 + 12 + i * step;
            this.stroke(o.g, lineP(x, y - 9, x, y + 9), at + 0.5 + i * 0.1, at + 0.6 + i * 0.1, { 'stroke-width': 2.2, R: 0.8 });
            const fs = Math.min(19, Math.floor(19 * Math.min(1, (step - 6) / Math.max(1, this.measure(s, 19)))));
            const tx = this.write(o.g, x, y + 36, s, at + 0.55 + i * 0.1, at + 0.8 + i * 0.1, { 'text-anchor': 'middle', 'font-size': Math.max(13, fs) });
            const w = Math.min(step, this.measure(s, Math.max(13, fs)) + 8);
            o.parts.push({ x: x - w / 2, y: y + 16, w, h: 26 });
            o.partTexts.push(tx);
          });
          return 0.8 + 0.1 * n;
        }
        if (kind === 'numberline') {
          const items = content().map(sh), n = Math.max(2, items.length);
          const iv = !!a.range;
          const color = a.role ? roleC(a.role) : BLUE;
          const gapTop = ctx.atTop() ? 0 : -4;
          const H = iv ? 124 + gapTop : 150;
          const pl = block(H);
          const y = iv ? pl.y + gapTop + 84 : pl.y + 102;
          const sp = iv ? Math.min(84, (PX1 - PX0 - 110) / (n - 1)) : Math.min(92, (PX1 - PX0 - 80) / (n - 1));
          const xs = items.map((_, i) => PX0 + (iv ? 50 : 36) + i * sp);
          const o = newObj('numberline', pl.g, { x: PX0, y: pl.y, w: PX1 - PX0, h: H });
          o.nl = { y, xs };
          let d = 0;
          if (iv && a.label) { o.texts.push(this.write(o.g, PX0, y - 34, a.label, at, at + 0.5, { 'font-size': 26, 'font-weight': 700, fill: color })); d = 0.3; }
          this.stroke(o.g, lineP(iv ? PX0 + 20 : PX0 + 10, y, iv ? PX1 - 48 : PX1 - 8, y), at + d, at + d + 0.4, { 'stroke-width': iv ? 2 : 2.2 });
          items.forEach((s2, i) => {
            if (!iv) this.stroke(o.g, lineP(xs[i], y - 8, xs[i], y + 8), at + d + 0.2 + i * 0.05, at + d + 0.3 + i * 0.05, { 'stroke-width': 2.2 });
            o.partTexts.push(this.write(o.g, xs[i], y + (iv ? 34 : 38), s2, at + d + 0.3 + i * 0.06, at + d + 0.5 + i * 0.06, { 'text-anchor': 'middle', 'font-size': iv ? 22 : 26, 'font-weight': iv ? 400 : 700 }));
            o.parts.push({ x: xs[i] - 16, y: y - 10, w: 32, h: 20 });
          });
          if (iv) {
            const [r0, r1] = a.range!, open = a.end === 'open';
            const xa = xs[r0] ?? xs[0], xb = xs[r1] ?? xs[xs.length - 1], xe = open ? xb - sp * 0.25 : xb;
            this.stroke(o.g, lineP(xa, y, xe, y), at + d + 0.7, at + d + 1.3, { stroke: color, 'stroke-width': 7 });
            const dot = mk('circle', { cx: xb, cy: y, r: 10, fill: open ? PAPER : color, stroke: color, 'stroke-width': 3.5, opacity: 0 }, o.g);
            const da = at + d + 1.2;
            this.DYN.push(t => dot.setAttribute('opacity', String(pr(t, da, da + 0.3))));
            d += 1.5;
          } else d += 0.6;
          return d;
        }
        if (kind === 'hits') {
          // search hits: "18:42 | “quote” | detail" per row (scene 4, page 1); a hit struck out later is grey
          const rowsH = content().map(x => x.split('|').map(t => sh(t.trim())));
          const later = ctx.turn.lesson.beats.flatMap(b => b.segments.flatMap(sg => sg.actions ?? []));
          const pl = block(rowsH.length * 90 - 24);
          const o = newObj('hits', pl.g, { x: PX0, y: pl.y, w: PX1 - PX0, h: rowsH.length * 90 - 24 });
          o.hits = { quoteEnd: [], y: [] };
          rowsH.forEach(([tm, q, sub], i) => {
            const y = pl.y + 36 + 90 * i, aa = at + 0.6 * i;
            const struck = later.some(x => x.op === 'strike' && x.object === `${a.id}:${i}`);
            const col = struck ? GREY : INK;
            this.stroke(o.g, rectP(PX0, y - 28, 76, 38), aa, aa + 0.3, { 'stroke-width': 2, stroke: col });
            this.write(o.g, PX0 + 38, y - 2, tm ?? '', aa + 0.1, aa + 0.35, { 'text-anchor': 'middle', 'font-size': 20, 'font-weight': 700, fill: struck ? GREY : BLUE });
            o.partTexts.push(this.write(o.g, PX0 + 92, y - 2, q ?? '', aa + 0.2, aa + 0.7, { 'font-size': 22, fill: col }));
            if (sub) this.write(o.g, PX0 + 92, y + 26, sub, aa + 0.4, aa + 0.8, { 'font-size': 17, fill: GREY });
            o.parts.push({ x: PX0, y: y - 32, w: 426, h: 60 });
            o.hits!.quoteEnd.push(PX0 + 92 + this.measure(q ?? '', 22)); o.hits!.y.push(y);
          });
          return 0.6 * rowsH.length + 0.3;
        }
        if (kind === 'stairs') {
          // a staircase, one step per value (scene 4); a later stairs with row: <id> carries it on, dashed
          const items = content().map(sh);
          const base = a.row ? this.objs.get(a.row) : undefined;
          if (base && base.st) {
            const S = base.st, from = S.drawn, to = Math.min(S.N, from + items.length);
            const color = a.role ? roleC(a.role) : RED, pts: Pt[] = [];
            for (let i = from; i < to; i++) { pts.push([S.x0[i], S.y[i - 1]]); pts.push([S.x0[i], S.y[i]], [S.x1[i], S.y[i]]); }
            this.stroke(base.g, pts, at, at + 0.35 * (to - from), { 'stroke-width': 2.6, 'stroke-dasharray': '4 7', stroke: color });
            for (let i = from; i < to; i++) {
              base.partTexts.push(this.write(base.g, (S.x0[i] + S.x1[i]) / 2, S.y[i] + (S.fs > 22 ? 36 : 30), items[i - from], at + 0.2 + 0.35 * (i - from), at + 0.5 + 0.35 * (i - from), { 'text-anchor': 'middle', 'font-size': S.fs, 'font-weight': 700, fill: color }));
              base.parts.push({ x: S.x0[i], y: S.y[i] - 30, w: S.x1[i] - S.x0[i], h: 66 });
            }
            const e = 0.35 * (to - from);
            this.write(base.g, S.x1[to - 1] - 12, S.y[to - 1] + 52, '…', at + e + 0.2, at + e + 0.6, { 'font-size': 34, 'font-weight': 700, fill: color });
            // the walker keeps going, then drops off the end
            const cur = S.hops.length ? S.hops[S.hops.length - 1].to : 0;
            let tt = at;
            for (let i = Math.max(cur, from - 1) + 1; i < to; i++) { S.hops.push({ a: tt, to: i }); tt += 0.35; }
            S.hops.push({ a: tt + 0.2, to: -1 });
            S.drawn = to;
            return e + 0.6;
          }
          const later = ctx.turn.lesson.beats.flatMap(b => b.segments.flatMap(sg => sg.actions ?? []));
          const extra = later.filter(x => x.op === 'show' && x.kind === 'stairs' && x.row === a.id).reduce((n, x) => n + (Array.isArray(x.content) ? x.content.length : 1), 0);
          const N = items.length + extra;
          const notes = this.conv.turns.slice(ctx.ti).flatMap(tn => tn.lesson.beats.flatMap(b => b.segments.flatMap(sg => sg.actions ?? []))).some(x => x.op === 'note' && (x.object ?? '').startsWith((a.id ?? '') + ':'));
          const [w0, w, wl, rise, fs] = N <= 3 ? [120, 110, 130, 64, 26] : N === 4 ? [106, 96, 112, 66, 26] : N >= 6 ? [60, 60, 60, 40, 21] : [400 / N, 400 / N, 400 / N, 56, 24];
          const top = notes ? 50 : 30;
          const H = top + rise * (N - 1) + (fs > 22 ? 40 : 36) - 6;
          const pl = block(H);
          const y0 = pl.y + top;
          const S: Stairs = { N, x0: [], x1: [], y: [], fs, drawn: items.length, hops: [], show: at + 0.7, dot: mk('circle', { r: 12, fill: BLUE, opacity: 0 }, pl.g) as SVGCircleElement };
          for (let i = 0; i < N; i++) {
            S.x0.push(PX0 + 10 + (i ? w0 + (i - 1) * w : 0));
            S.x1.push(PX0 + 10 + w0 + i * w + (i === N - 1 ? wl - w : 0));
            S.y.push(y0 + rise * i);
          }
          const o = newObj('stairs', pl.g, { x: PX0 + 10, y: pl.y, w: S.x1[N - 1] - PX0 - 10, h: H });
          o.st = S;
          pl.g.appendChild(S.dot);
          const pts: Pt[] = [];
          for (let i = 0; i < items.length; i++) { if (i) pts.push([S.x0[i], S.y[i - 1]]); pts.push([S.x0[i], S.y[i]], [S.x1[i], S.y[i]]); }
          this.stroke(o.g, pts, at, at + 0.8, { 'stroke-width': 3 });
          items.forEach((v, i) => {
            o.partTexts.push(this.write(o.g, (S.x0[i] + S.x1[i]) / 2, S.y[i] + (fs > 22 ? 36 : 30), v, at + 0.2 + 0.13 * i, at + 0.4 + 0.13 * i, { 'text-anchor': 'middle', 'font-size': fs, 'font-weight': 700, fill: GREY }));
            o.parts.push({ x: S.x0[i], y: S.y[i] - 30, w: S.x1[i] - S.x0[i], h: 66 });
          });
          // the walker: a dot on the step being talked about; it hops, and turns orange on the way back up
          const C = (i: number) => (S.x0[i] + S.x1[i]) / 2;
          this.DYN.push(t => {
            const dot = S.dot;
            if (t < S.show) { dot.setAttribute('opacity', '0'); return; }
            let k = 0, x = C(0), y = S.y[0] - 14, back = false, gone = 0;
            for (const h of S.hops) {
              if (t < h.a) break;
              const u = eio(pr(t, h.a, h.a + 0.4));
              if (h.to < 0) { gone = u; x = C(k) + 40 * u; y = S.y[k] - 14 + 30 * u; break; }
              if (h.to < k) back = true;
              x = C(k) + (C(h.to) - C(k)) * u; y = S.y[k] - 14 + (S.y[h.to] - S.y[k]) * u - 22 * Math.sin(Math.PI * u);
              if (u >= 1) k = h.to;
            }
            dot.setAttribute('cx', x.toFixed(1)); dot.setAttribute('cy', y.toFixed(1));
            dot.setAttribute('opacity', String(pr(t, S.show, S.show + 0.2) * (1 - gone)));
            dot.setAttribute('fill', back ? ORANGE : BLUE);
          });
          return 0.9;
        }
        if (kind === 'recap') {
          // a meeting recap section (scene 8): first item the heading ("DECISIONS"), then rows
          // "text | chip | note | time"; the role colours the heading, its rule, chips and notes
          const items = content().map(x => sh(x));
          const head = items[0] ?? '', rows = items.slice(1).map(r => r.split('|').map(x => x.trim()));
          const col = roleC(a.role);
          const H = 35 + 33 * rows.length;
          const pl = block(H);
          const hy = pl.y + 18;
          const o = newObj('recap', pl.g, { x: PX0, y: pl.y, w: PX1 - PX0, h: H });
          this.write(o.g, PX0, hy, head, at, at + 0.4, { 'font-size': 16, 'font-weight': 700, fill: col, 'letter-spacing': 1.5 });
          this.stroke(o.g, lineP(PX0 + head.length * 12.5, hy - 5, PX1 - 12, hy - 6), at + 0.3, at + 0.6, { stroke: col, 'stroke-width': 1.4 });
          rows.forEach(([tx, chip, note, tm], i) => {
            const y = hy + 34 + 33 * i, aa = at + 0.4 + 1.0 * i;
            this.write(o.g, PX0, y, tx ?? '', aa, aa + 0.7, { 'font-size': 20 });
            let x = PX0 + this.measure(tx ?? '', 20) * 1.05 + 32;
            if (chip) {
              const w = this.measure(chip, 15, 700) + 26;
              this.stroke(o.g, rectP(x, y - 19, w, 26), aa + 0.6, aa + 0.9, { stroke: col, 'stroke-width': 1.8 });
              this.write(o.g, x + w / 2, y, chip, aa + 0.7, aa + 1.0, { 'text-anchor': 'middle', 'font-size': 15, 'font-weight': 700, fill: col });
              x += w + 12;
              if (note) this.write(o.g, x, y, note, aa + 0.9, aa + 1.2, { 'font-size': 15, fill: col });
            } else if (note) this.write(o.g, x, y, note, aa + 0.6, aa + 1.0, { 'font-size': 17, 'font-weight': 700, fill: col });
            if (tm) this.write(o.g, PX1 - 12, y, tm, aa + 0.7, aa + 1.0, { 'text-anchor': 'end', 'font-size': 15, fill: GREY });
            o.parts.push({ x: PX0, y: y - 22, w: PX1 - PX0, h: 30 });
          });
          return 0.4 + 1.0 * rows.length;
        }
        if (kind === 'said') {
          // "14:14 · You | “What format…”": who said it and when, then their words (scene 8). role note: plain grey words
          const [who, words] = content().join(' | ').split('|').map(x => sh(x.trim()));
          const pl = block(64);
          const y = pl.y + 28;
          const o = newObj('said', pl.g, { x: PX0 - 10, y: y - 22, w: 448, h: 64 });
          this.write(o.g, PX0, y, who ?? '', at, at + 0.3, { 'font-size': 15, 'font-weight': 700, fill: GREY });
          this.write(o.g, PX0, y + 28, words ?? '', at + 0.3, at + 1.2, { 'font-size': 19, fill: a.role === 'note' ? GREY : INK });
          o.line = { x: PX0, base: y + 28, size: 19, weight: 400, s: words ?? '' };
          return 1.2;
        }
        if (kind === 'question') {
          // "Q1 | The box moves right. / Which value leaves?": a numbered quiz question (scene 7)
          const [q, body] = content().join(' | ').split('|').map(x => sh(x.trim()));
          const lines = (body ?? '').split('/').map(x => x.trim()).filter(Boolean);
          const top = ctx.atTop() ? 30 : 66;
          const pl = block(top + 32 * (lines.length - 1) + 12);
          const base = pl.y + top;
          const o = newObj('question', pl.g, { x: PX0, y: base - 24, w: PX1 - PX0, h: 32 * lines.length });
          this.write(o.g, PX0, base, q ?? '', at, at + 0.3, { 'font-size': 24, 'font-weight': 700, fill: BLUE });
          lines.forEach((ln, k) => this.write(o.g, PX0 + 48, base + 32 * k, ln, at + 0.2 + 0.8 * k, at + 1.0 + 0.8 * k, { 'font-size': 22, fill: a.role === 'note' ? GREY : INK }));
          o.line = { x: PX0, base, size: 22, weight: 400, s: q ?? '' };
          return 0.2 + 0.8 * lines.length;
        }
        if (kind === 'dots') {
          // the quiz's question count, small rings after a line (scene 7)
          const r = a.right_of ? resolve(a.right_of) : null;
          if (!r?.o.line) return skip('dots need right_of a line');
          const base = r.o.line.base, g = r.o.g;
          const o = newObj('dots', g, { x: PX1 - 145, y: base - 21, w: 120, h: 30 });
          content().forEach((d, i) => {
            const x = PX1 - 130 + 44 * i;
            this.stroke(o.g, ellP(x, base - 6, 15, 15), at + 0.15 * i, at + 0.3 + 0.15 * i, { 'stroke-width': 2, stroke: GREY });
            this.write(o.g, x, base, sh(d), at + 0.1 + 0.15 * i, at + 0.3 + 0.15 * i, { 'text-anchor': 'middle', 'font-size': 18, fill: GREY });
            o.parts.push({ x: x - 15, y: base - 21, w: 30, h: 30 });
          });
          return 0.3 + 0.15 * content().length;
        }
        if (kind === 'take') {
          // "11 | 3 | 8": a total with one part inside it; the part comes out and the total shrinks (scene 7)
          const [tot, part, rest] = content().join(' | ').split('|').map(x => sh(x.trim()));
          const pl = block(140);
          const y0 = pl.y + 20, x0 = PX0 + 30;
          const o = newObj('take', pl.g, { x: x0, y: y0, w: 220, h: 100 });
          this.stroke(o.g, rectP(x0, y0, 220, 100), at, at + 0.5, { 'stroke-width': 3 });
          const n1 = this.write(o.g, x0 + 50, y0 + 68, tot ?? '', at + 0.3, at + 0.6, { 'font-size': 40, 'font-weight': 700 });
          const tok = mk('g', {}, o.g) as SVGGElement;
          this.stroke(tok, ellP(x0 + 170, y0 + 50, 22, 22), at + 0.5, at + 0.8, { stroke: RED, 'stroke-width': 2.6 });
          this.write(tok, x0 + 170, y0 + 61, part ?? '', at + 0.6, at + 0.8, { 'text-anchor': 'middle', 'font-size': 28, 'font-weight': 700, fill: RED });
          const m0 = at + 1.0;
          this.DYN.push(t => { const u = eio(pr(t, m0, m0 + 0.8)); tok.setAttribute('transform', `translate(${(u * 104).toFixed(1)} ${(-u * 6).toFixed(1)})`); n1.setAttribute('opacity', String(1 - pr(t, m0 + 0.9, m0 + 1.2))); });
          this.write(o.g, x0 + 254, y0 + 126, '− ' + (part ?? ''), m0 + 0.6, m0 + 1.0, { 'font-size': 26, 'font-weight': 700, fill: RED });
          this.write(o.g, x0 + 50, y0 + 68, rest ?? '', m0 + 1.2, m0 + 1.5, { 'font-size': 40, 'font-weight': 700, fill: BLUE });
          return m0 + 1.5 - at;
        }
        if (kind === 'score') {
          // "✓ Q1 · which value leaves" rows with a check or a cross (scene 7)
          const items = content().map(x => sh(x.trim()));
          const pl = block(60 * items.length - 6);
          const o = newObj('score', pl.g, { x: PX0, y: pl.y, w: PX1 - PX0, h: 60 * items.length - 6 });
          items.forEach((it, i) => {
            const y = pl.y + 54 + 60 * i, aa = at + 0.3 * i, ok = !/^[✗x×]/i.test(it);
            const txt = it.replace(/^[✓✗x×]\s*/i, '');
            this.write(o.g, PX0 + 50, y, txt, aa, aa + 0.6, { 'font-size': 22 });
            if (ok) this.stroke(o.g, checkP(PX0 + 4, y - 10, 1.1), aa + 0.2, aa + 0.5, { stroke: GREEN, 'stroke-width': 4 });
            else this.stroke(o.g, [[PX0 + 6, y - 22], [PX0 + 28, y]], aa + 0.2, aa + 0.5, { stroke: RED, 'stroke-width': 4 });
            o.parts.push({ x: PX0, y: y - 26, w: PX1 - PX0, h: 34 });
          });
          return 0.3 * items.length + 0.4;
        }
        if (kind === 'nest') {
          // boxes inside boxes (scene 6). Labelled items ("box 1") nest towards the bottom right, with a dashed path
          // stepping in; an item "key" puts a key in the last box. role out: unlabelled boxes shrinking to the centre,
          // turning red and dashed (no end).
          const items = content().map(x => sh(x.trim()));
          const prev = a.row ? this.objs.get(a.row) : undefined;
          if (a.role === 'out' && !prev) {
            const pl = block(372);
            const cx = PX0 + 220, cy = pl.y + 210;
            const o = newObj('nest', pl.g, { x: PX0, y: pl.y, w: PX1 - PX0, h: 372 });
            o.nest = { x0: cx, y0: cy, n: items.length, c: [cx, cy] };
            items.forEach((_, i) => {
              const f = 0.72 ** i, w = 380 * f, h = 260 * f;
              this.stroke(o.g, rectP(cx - w / 2, cy - h / 2, w, h), at + 0.3 * i, at + 0.3 + 0.3 * i, { 'stroke-width': 2.6 - 0.2 * i, stroke: i > 3 ? RED : INK, 'stroke-dasharray': i > 4 ? '3 5' : 'none' });
              o.parts.push({ x: cx - w / 2, y: cy - h / 2, w, h });
            });
            return 0.3 * items.length + 0.3;
          }
          const REL: [number, number, number, number][] = [[20, 0, 400, 300], [70, 39, 300, 222], [118, 85, 204, 150], [162, 117, 116, 86]];
          const PATH: Pt[] = [[8, -16], [60, 30], [110, 76], [158, 114]];
          let o: Obj;
          if (prev && prev.nest) o = prev;
          else {
            const pl = block(330);
            o = newObj('nest', pl.g, { x: PX0, y: pl.y + 30, w: 420, h: 300 });
            o.nest = { x0: PX0, y0: pl.y + 16, n: 0 };
          }
          const N = o.nest!;
          let t = at, k = 0;
          for (const it of items) {
            if (it.toLowerCase() === 'key') {
              const KC = '#c98a00', kx = N.x0 + 202, ky = N.y0 + 160, kg = mk('g', {}, o.g) as SVGGElement;
              this.stroke(kg, ellP(kx, ky, 10, 10), t, t + 0.3, { stroke: KC, 'stroke-width': 3.4 });
              this.stroke(kg, lineP(kx + 10, ky, kx + 44, ky), t + 0.2, t + 0.4, { stroke: KC, 'stroke-width': 3.4 });
              this.stroke(kg, lineP(kx + 36, ky, kx + 36, ky + 11), t + 0.35, t + 0.45, { stroke: KC, 'stroke-width': 3.4 });
              this.stroke(kg, lineP(kx + 44, ky, kx + 44, ky + 13), t + 0.4, t + 0.5, { stroke: KC, 'stroke-width': 3.4 });
              N.key = { g: kg, x: kx, y: ky, travel: [] };
              const key = N.key;
              this.DYN.push(tt => {
                let dx = 0, dy = 0, px = 0, py = 0;
                for (const st of key.travel) { const u = eio(pr(tt, st.a, st.a + 0.5)); if (tt >= st.a) { dx = px + (st.dx - px) * u; dy = py + (st.dy - py) * u - 14 * Math.sin(Math.PI * u); } px = st.dx; py = st.dy; }
                kg.setAttribute('transform', `translate(${dx.toFixed(1)} ${dy.toFixed(1)})`);
              });
              o.parts.push({ x: kx - 12, y: ky - 12, w: 58, h: 26 });
              t += 0.6; continue;
            }
            const i = N.n++;
            const [rx, ry, w, h] = REL[Math.min(i, 3)];
            if (i > 0) { const [p0, p1] = [PATH[i - 1], PATH[i]]; this.stroke(o.g, [[N.x0 + p0[0], N.y0 + p0[1]], [N.x0 + p1[0], N.y0 + p1[1]]], t - 0.2, t + 0.1, { stroke: BLUE, 'stroke-width': 2.4, 'stroke-dasharray': '4 6' }); }
            this.stroke(o.g, rectP(N.x0 + rx, N.y0 + ry, w, h), t, t + 0.6, { 'stroke-width': 2.8 - i * 0.2 });
            if (it) this.write(o.g, N.x0 + rx + 8, N.y0 + ry + 22, it, t + 0.3, t + 0.6, { 'font-size': 15, fill: GREY });
            o.parts.push({ x: N.x0 + rx, y: N.y0 + ry, w, h });
            t += k++ % 2 ? 1.3 : 1.6;
          }
          return t - at;
        }
        if (kind === 'story') {
          // "story | code | tag | role": a plain step, the code it becomes under it, its name on the right (scene 6).
          // A later row (row: <first>) goes under the last one.
          const [st, code, tag, rl] = content().join(' | ').split('|').map(x => sh(x.trim()));
          const prev = a.row ? this.objs.get(a.row) : undefined;
          let o: Obj, y: number;
          if (prev && prev.story) { o = prev; y = prev.story.y + 114 * prev.story.n; ctx.place(0, at, { y: y + 90 }); }
          else {
            const pl = block(76);
            y = pl.y + 46;
            o = newObj('story', pl.g, { x: PX0, y: y - 30, w: PX1 - PX0, h: 86 });
            o.story = { y, n: 0 };
          }
          o.story!.n++;
          const col = roleC(rl || a.role);
          this.write(o.g, PX0, y, st ?? '', at, at + 0.6, { 'font-size': 22 });
          this.stroke(o.g, quadP(PX0 + 4, y + 10, PX0 + 4, y + 34, PX0 + 18, y + 34), at + 0.5, at + 0.7, { stroke: GREY, 'stroke-width': 2 });
          this.write(o.g, PX0 + 24, y + 42, code ?? '', at + 0.7, at + 1.5, { 'font-size': 23, 'font-weight': 700, fill: BLUE });
          if (tag) this.write(o.g, PX1 - 18, y, tag, at + 1.3, at + 1.7, { 'text-anchor': 'end', 'font-size': 18, 'font-weight': 700, fill: col });
          o.parts.push({ x: PX0 - 10, y: y - 30, w: 448, h: 86 });
          o.box.h = y + 56 - o.box.y;
          return 1.7;
        }
        if (kind === 'pairs') {
          // "key | value | detail" rows (scene 5). Plain: big bold rows, a value with a detail is still waiting (orange).
          // With a role: compact rows, grey key, the value in the role's colour ("owner  not said").
          const rowsP = content().map(x => x.split('|').map(t => sh(t.trim())));
          const compact = !!a.role;
          const step = compact ? 46 : 80, H = compact ? step * rowsP.length - 6 : 225;
          const pl = block(H);
          const o = newObj('pairs', pl.g, { x: PX0, y: pl.y, w: PX1 - PX0, h: H });
          o.vEnd = [];
          rowsP.forEach(([k, v, det], i) => {
            const y = pl.y + (compact ? 44 : 54) + step * i, aa = at + 1.4 * i;
            const vx = compact ? PX0 + 100 : PX0 + 190, vc = compact ? roleC(a.role) : det ? ORANGE : BLUE;
            this.write(o.g, PX0, y, k ?? '', aa, aa + 0.5, compact ? { 'font-size': 22, fill: GREY } : { 'font-size': 28, 'font-weight': 700 });
            o.partTexts.push(this.write(o.g, vx, y, v ?? '', aa + 0.4, aa + 0.9, { 'font-size': compact ? 24 : 28, 'font-weight': 700, fill: vc }));
            const vw = this.measure(v ?? '', compact ? 24 : 28, 700);
            o.parts.push({ x: vx, y: y - 26, w: vw, h: 34 }); o.vEnd!.push(vx + vw);
            if (det && !compact) {
              const band = mk('path', { fill: '#ffd8bf', opacity: 0 }, o.g);
              o.g.insertBefore(band, o.g.firstChild);
              const ba = aa + 0.9, seed = this.seedN++;
              this.DYN.push(t => { const k2 = eio(pr(t, ba, ba + 0.4)), hr = rng(seed + Math.floor(t * 7) % 3); band.setAttribute('d', k2 ? `M${vx - 4} ${y + 19 + hr() * 2}L${vx - 4 + 180 * k2} ${y + 18 + hr() * 2}L${vx - 2 + 180 * k2} ${y + 43 + hr() * 2}L${vx - 6} ${y + 44}Z` : ''); band.setAttribute('opacity', String(k2)); });
              this.write(o.g, vx + 2, y + 38, det, ba, ba + 0.5, { 'font-size': 20, fill: ORANGE });
            }
          });
          return 1.4 * (rowsP.length - 1) + 1.0;
        }
        if (kind === 'moment') {
          // a moment on a short timeline: "14:06 | Leo | proposed | invitations + / export together" (scene 5).
          // A later moment (row: <first>) goes beside it, and a thin hook joins them. role note: dashed grey; good: blue, tag green.
          const [tm, who, tag, body] = content().join(' | ').split('|').map(x => sh(x.trim()));
          const lines = (body ?? '').split('/').map(x => x.trim()).filter(Boolean);
          const prev = a.row ? this.objs.get(a.row) : undefined;
          const col = a.role === 'note' || !a.role ? GREY : roleC(a.role);
          let o: Obj, i: number, ty: number;
          if (prev && prev.mom) { o = prev; i = prev.mom.n++; ty = prev.mom.y; }
          else {
            const pl = block(250);
            o = newObj('moment', pl.g, { x: PX0, y: pl.y, w: PX1 - PX0, h: 250 });
            ty = pl.y + 54; o.mom = { n: 1, y: ty, boxes: [] }; i = 0;
            this.stroke(o.g, lineP(PX0 + 20, ty, PX1 - 28, ty - 2), at, at + 0.6, { 'stroke-width': 2.4 });
          }
          const bx = i ? PX0 + 230 : PX0, bw = i ? 204 : 196, by = ty + 30, cx = bx + (i ? 100 : 90);
          this.stroke(o.g, lineP(cx, ty - 10, cx, ty + 10), at + 0.3, at + 0.4, { 'stroke-width': 3 });
          this.write(o.g, cx, ty - 18, tm ?? '', at + 0.3, at + 0.6, { 'text-anchor': 'middle', 'font-size': 18, fill: GREY });
          if (i) { const pb = o.mom!.boxes[i - 1]; this.stroke(o.g, quadP(pb.x + pb.w + 4, by + 56, pb.x + pb.w + 18, by + 26, bx, by + 56), at + 0.4, at + 0.6, { stroke: GREY, 'stroke-width': 2 }); }
          this.stroke(o.g, rectP(bx, by, bw, 150), at + 0.4, at + 0.9, a.role === 'good' ? { stroke: BLUE, 'stroke-width': 3 } : { stroke: col, 'stroke-width': 2, 'stroke-dasharray': '6 6' });
          this.write(o.g, bx + 14, by + 34, who ?? '', at + 0.6, at + 0.9, { 'font-size': 22, 'font-weight': 700 });
          if (tag) this.write(o.g, bx + 14 + this.measure(who ?? '', 22, 700) + 30, by + 34, tag, at + 0.8, at + 1.1, a.role === 'good' ? { 'font-size': 17, 'font-weight': 700, fill: GREEN } : { 'font-size': 17, fill: GREY });
          lines.forEach((ln, k) => this.write(o.g, bx + 14, by + 78 + 30 * k, ln, at + 1.0 + 0.5 * k, at + 1.5 + 0.5 * k, { 'font-size': 20 }));
          o.mom!.boxes.push({ x: bx, y: by, w: bw, h: 150 });
          o.parts.push({ x: bx, y: by, w: bw, h: 150 });
          return 1.0 + 0.5 * lines.length;
        }
        if (kind === 'link') {
          // "Export | QA sign-off": a thing tied to what it waits on (scene 5)
          const [k, v] = content().join(' | ').split('|').map(x => sh(x.trim()));
          const col = a.role ? roleC(a.role) : ORANGE;
          const pl = block(88);
          const y = pl.y + 62;
          const o = newObj('link', pl.g, { x: PX0 + 10, y: y - 34, w: 0, h: 40 });
          this.write(o.g, PX0 + 10, y, k ?? '', at, at + 0.4, { 'font-size': 26, 'font-weight': 700 });
          const x1 = PX0 + 10 + this.measure(k ?? '', 26, 700) + 26, w = this.measure(v ?? '', 22, 700) + 32;
          this.stroke(o.g, lineP(x1, y - 8, x1 + 34, y - 8), at + 0.3, at + 0.4, { stroke: col, 'stroke-width': 2.4 });
          this.stroke(o.g, rectP(x1 + 38, y - 34, w, 40), at + 0.3, at + 0.7, { stroke: col, 'stroke-width': 2.6 });
          this.write(o.g, x1 + 54, y - 6, v ?? '', at + 0.5, at + 1.0, { 'font-size': 22, 'font-weight': 700, fill: col });
          o.box.w = x1 + 38 + w - PX0 - 10;
          return 1.0;
        }
        if (kind === 'speech') {
          // a message ready to send, in a speech box with a tail (scene 5)
          const lines = this.wrap(content().map(sh).join(' '), 19, 400, 330);
          const h = 30 + lines.length * 34 + 10;
          const pl = block(h + 22);
          const y = pl.y + 6, x1 = PX1 - 28;
          const o = newObj('speech', pl.g, { x: PX0, y, w: x1 - PX0, h });
          this.stroke(o.g, [[PX0, y], [x1, y - 2], [x1 + 2, y + h - 4], [PX0 + 50, y + h - 2], [PX0 + 28, y + h + 18], [PX0 + 32, y + h - 1], [PX0, y + h - 2], [PX0, y]], at, at + 0.8, { 'stroke-width': 2.2 });
          lines.forEach((ln, k) => o.texts.push(this.write(o.g, PX0 + 18, y + 36 + 34 * k, ln, at + 0.5 + 0.7 * k, at + 1.5 + 0.7 * k, { 'font-size': 19 })));
          return 1.5 + 0.7 * (lines.length - 1);
        }
        if (kind === 'button') {
          // a link back to the source (scene 4: "▶  rewatch 18:42")
          const s2 = content().map(sh).join(' ');
          const pl = block(66);
          const y = pl.y + 20, w = this.measure(s2, 23, 700) + 50;
          const o = newObj('button', pl.g, { x: PX0 - 4, y, w, h: 46 });
          this.stroke(o.g, rectP(PX0 - 4, y, w, 46), at, at + 0.5, { stroke: BLUE, 'stroke-width': 2.6 });
          o.texts.push(this.write(o.g, PX0 + 16, y + 32, s2, at + 0.2, at + 0.9, { 'font-size': 23, 'font-weight': 700, fill: BLUE }));
          const band = mk('rect', { x: PX0 + 4, y: y + 8, height: 30, width: 0, fill: '#c9d3ff', style: 'mix-blend-mode:multiply' }, o.g);
          o.g.insertBefore(band, o.g.firstChild);
          this.DYN.push(t => band.setAttribute('width', String((w - 14) * eio(pr(t, at + 0.6, at + 1.1)))));
          return 1.1;
        }
        if (kind === 'tally') {
          // "prints | 4 | = 4 times": a stroke per count; with role, the last stroke and the result take its colour
          const [lab2, cnt, res] = content().join(' | ').split('|').map(x => sh(x.trim()));
          const k = Math.max(1, Math.min(20, Number(cnt) || 1));
          const color = a.role ? roleC(a.role) : INK;
          const pl = block(102);
          const y = pl.y + 60;
          const o = newObj('tally', pl.g, { x: PX0, y: y - 30, w: 0, h: 40 });
          o.texts.push(this.write(o.g, PX0, y - 2, lab2 ?? '', at, at + 0.4, { 'font-size': 22, fill: GREY }));
          const x0 = PX0 + this.measure(lab2 ?? '', 22) + 22;
          for (let i = 0; i < k; i++) {
            this.stroke(o.g, lineP(x0 + i * 16, y - 24, x0 - 4 + i * 16, y + 6), at + 0.3 + i * 0.15, at + 0.45 + i * 0.15, { stroke: i === k - 1 && a.role ? color : INK, 'stroke-width': 3 });
            o.parts.push({ x: x0 - 6 + i * 16, y: y - 26, w: 12, h: 34 });
          }
          const rx = x0 + (k - 1) * 16 + 28;
          if (res) o.texts.push(this.write(o.g, rx, y, res, at + 0.3 + k * 0.15 + 0.3, at + 0.3 + k * 0.15 + 0.8, { 'font-size': 28, 'font-weight': 700, fill: color }));
          o.box.w = rx + this.measure(res ?? '', 28, 700) - PX0;
          return 0.3 + k * 0.15 + 0.8;
        }
        if (kind === 'walk') {
          const src = a.row ? this.objs.get(a.row) : undefined;
          const items = src ? src.partTexts.map(e => e.textContent ?? '') : [];
          if (!items.length) return skip(`walk: row ${a.row} not drawn`);
          const fr = [...this.objs.values()].find(f => f.frameOf === a.row);
          const k = fr ? fr.range![1] - fr.range![0] + 1 : 3;
          const labels = content().map(sh), n = items.length;
          const steps = Math.min(labels.length, n - k + 1);
          const P = Math.min(36, (PX1 - PX0 - 150) / n), W = P - 4, X = PX0 + 12;
          const pl = block(steps * 54 + 2);
          const y0 = pl.y + 12;
          const o = newObj('walk', pl.g, { x: X, y: y0, w: n * P, h: steps * 54 });
          for (let r = 0; r < steps; r++) {
            const aa = at + r * 0.72, y = y0 + r * 54;
            items.forEach((v, i) => {
              const inW = i >= r && i <= r + k - 1;
              this.stroke(o.g, rectP(X + i * P, y, W, 32), aa + i * 0.02, aa + 0.25 + i * 0.02, { 'stroke-width': 1.6, opacity: inW ? 1 : 0.35, R: 1 });
              this.write(o.g, X + i * P + W / 2, y + 23, v, aa + 0.1, aa + 0.35, { 'text-anchor': 'middle', 'font-size': 17, 'font-weight': 700, opacity: inW ? 1 : 0.35, fill: r > 0 && i === r - 1 ? RED : r > 0 && i === r + k - 1 ? ORANGE : INK });
            });
            this.stroke(o.g, rectP(X + r * P - 5, y - 5, (k - 1) * P + W + 10, 42), aa + 0.3, aa + 0.6, { stroke: BLUE, 'stroke-width': 3, R: 1.1 });
            const lx = X + n * P + 24;
            o.partTexts.push(this.write(o.g, lx, y + 24, labels[r], aa + 0.45, aa + 0.7, { 'font-size': 21 }));
            o.parts.push({ x: lx, y, w: this.measure(labels[r], 21), h: 32 });
          }
          return steps * 0.72 + 0.4;
        }
        if (kind === 'sum') {
          const line = content().map(sh).join(' ');
          const toks = line.split(/\s+/).filter(Boolean);
          const eq = toks.indexOf('=');
          const label = eq > 0 && eq < toks.length - 1 && (toks.slice(eq + 1).includes('=') || !/\d/.test(toks.slice(0, eq).join(''))) ? toks.slice(0, eq + 1).join(' ') : '';
          const rest = label ? toks.slice(eq + 1) : toks;
          const prev = this.lastSum && this.lastSum.page === ctx.page() ? this.lastSum : null;
          let shift = 0;
          if (prev) { const k = rest.findIndex(x => /\d/.test(x) && prev.sum!.cols.has(x)); if (k >= 0) shift = prev.sum!.cols.get(rest[k])! - k; }
          const base = PX0 + 106;
          const pl = prev ? { x: PX0, y: prev.sum!.y + 72 - 60, g: this.pages[ctx.page()].g } : block(72);
          if (prev) ctx.place(0, at, { y: prev.sum!.y + 72 + 26 });
          const y = pl.y + 60;
          const o = newObj('sum', pl.g, { x: PX0, y: y - 34, w: 0, h: 44 });
          o.sum = { base, y, cols: new Map() };
          let d = 0;
          if (label) { o.texts.push(this.write(o.g, PX0, y, label, at, at + 0.3, { 'font-size': 30, fill: GREY })); d = 0.3; }
          const resAt = rest.lastIndexOf('=');
          rest.forEach((tk, i) => {
            const col = i + shift, x = base + 34 * col;
            if (resAt >= 0 && i > resAt) return;
            const isNum = /\d/.test(tk);
            if (i === resAt) { // "=  9" as one piece, in blue
              const s2 = '=  ' + rest.slice(resAt + 1).join(' ');
              o.texts.push(this.write(o.g, x, y, s2, at + d + 0.9, at + d + 1.3, { 'font-size': 32, 'font-weight': 700, fill: BLUE }));
              return;
            }
            const fresh = prev && isNum && !prev.sum!.cols.has(tk);
            const opFresh = prev && !isNum && i + 1 < rest.length && /\d/.test(rest[i + 1]) && !prev.sum!.cols.has(rest[i + 1]) && i + 1 !== resAt;
            const fill = fresh || opFresh ? ORANGE : INK;
            const el = this.write(o.g, x, y, tk, at + d, at + d + 0.15, { 'font-size': 32, 'font-weight': isNum ? 700 : 400, fill });
            d += 0.12;
            if (isNum) { o.sum!.cols.set(tk, col); const tw = this.measure(tk, 32, 700); o.parts.push({ x: x - 2, y: y - 26, w: tw + 4, h: 32 }); o.partTexts.push(el); }
            else o.texts.push(el);
          });
          o.box.w = base + 34 * (rest.length + shift) - PX0;
          this.lastSum = o;
          return d + 1.3;
        }
        if (kind === 'bars') {
          // a bar per item, "label | units | caption"; the longest is the costly one (red), the rest blue (scene 2)
          const rowsB = content().map(x => x.split('|').map(t => sh(t.trim())));
          const maxU = Math.max(...rowsB.map(r => Number(r[1]) || 0));
          const under = [...this.objs.values()].pop();
          if (under && under.kind === 'heading' && under.page === ctx.page()) ctx.pull(10);
          const pl = block(rowsB.length * 38 + 10);
          const o = newObj('bars', pl.g, { x: PX0, y: pl.y, w: PX1 - PX0, h: rowsB.length * 38 });
          let y = pl.y + 28, d = 0;
          rowsB.forEach(([lab2, u, cap]) => {
            const units = Number(u) || 1, big = units === maxU && rowsB.length > 1, color = big ? RED : BLUE;
            const w = Math.min(units * 22, 262), capped = units * 22 > 262;
            this.write(o.g, PX0 + 12, y, lab2, at + d, at + d + 0.4, { 'font-size': 20, fill: GREY });
            this.stroke(o.g, rectP(1260, y - 18, w, 24), at + d + 0.3, at + d + 0.55 + w / 900, { stroke: color, 'stroke-width': 2.4, R: 1 });
            const hb = mk('rect', { x: 1262, y: y - 15, height: 18, width: 0, fill: big ? '#f6c2bb' : '#c9d3ff', style: 'mix-blend-mode:multiply' }, o.g);
            o.g.insertBefore(hb, o.g.firstChild);
            const ha = at + d + 0.5;
            this.DYN.push(t => hb.setAttribute('width', String(Math.max(0, (w - 4) * eio(pr(t, ha, ha + 0.2 + w / 900))))));
            o.parts.push({ x: 1260, y: y - 18, w, h: 24 });
            if (capped) {
              this.stroke(o.g, lineP(1528, y - 8, 1548, y - 8), at + d + 0.9, at + d + 1.0, { stroke: RED, 'stroke-width': 3, 'stroke-dasharray': '2 6' });
              if (cap) { y += 34; this.write(o.g, 1330, y, cap, at + d + 1.0, at + d + 1.5, { 'font-size': 19, fill: color }); }
            } else if (cap) this.write(o.g, 1260 + w + 10, y, cap, at + d + 0.6, at + d + 1.0, { 'font-size': 20, fill: color });
            y += 38; d += 1.1;
          });
          o.box.h = y - 38 - pl.y + 10;
          ctx.place(0, at, { y: y - 24 });
          return d;
        }
        if (kind === 'rule') {
          if ([...this.objs.values()].filter(x => x.page === ctx.page()).pop()?.kind === 'said') ctx.pull(12);
          const pl = block(16);
          const o = newObj('rule', pl.g, { x: pl.x, y: pl.y + 8, w: PX1 - pl.x, h: 2 });
          this.stroke(o.g, lineP(pl.x - 8, pl.y + 8, PX1, pl.y + 7), at, at + 0.4, { stroke: GREY, 'stroke-width': 2, 'stroke-dasharray': '7 6', R: 0.8 });
          return 0.4;
        }
        // text-based objects
        const spec: Record<string, { size: number; weight: number; fill: string; lh: number }> = {
          label: { size: 23, weight: 400, fill: INK, lh: 32 },
          equation: { size: 44, weight: 700, fill: INK, lh: 62 },
          heading: { size: 22, weight: 700, fill: INK, lh: 50 },
          lead: { size: 19, weight: 700, fill: INK, lh: 30 },
          code: { size: 23, weight: 700, fill: BLUE, lh: 36 },
          list: { size: 22, weight: 400, fill: INK, lh: 34 },
          steps: { size: 22, weight: 400, fill: INK, lh: 34 },
          quote: { size: 22, weight: 400, fill: INK, lh: 34 },
          node: { size: 22, weight: 700, fill: INK, lh: 32 },
          card: { size: 23, weight: 700, fill: INK, lh: 36 },
        };
        let S = spec[kind] ?? spec.label;
        if (kind === 'label' && a.role === 'good' && [...this.objs.values()].filter(x => x.page === ctx.page()).pop()?.kind === 'said') S = { size: 21, weight: 700, fill: INK, lh: 32 };
        if (kind === 'label' && a.role === 'note') S = [...this.objs.values()].filter(x => x.page === ctx.page()).pop()?.kind === 'recap' ? { size: 16, weight: 400, fill: GREY, lh: 26 } : (() => { const pv = [...this.objs.values()].filter(x => x.page === ctx.page()).pop(); return pv?.kind === 'heading' && pv.texts[0]?.getAttribute('fill') === GREEN && !/^\s*=/.test(pv.texts[0]?.textContent ?? ''); })() ? { size: 17, weight: 400, fill: GREY, lh: 26 } : { size: 20, weight: 400, fill: GREY, lh: 30 };
        if (kind === 'heading' && a.role === 'focus') S = { size: 26, weight: 700, fill: BLUE, lh: 40 };
        // a sum put to the learner ("11 − 3 + 6 = ?") is smaller and blue (scene 7)
        if (kind === 'equation' && /\?\s*$/.test(content().join(' '))) S = { size: 34, weight: 700, fill: BLUE, lh: 50 };
        if (kind === 'code' && inCard) S = { size: 26, weight: 700, fill: BLUE, lh: 38 };
        const listing = kind === 'code' && Array.isArray(a.content) && a.content.length > 1;
        if (listing) S = { size: 23, weight: 400, fill: INK, lh: 32 };
        if (kind === 'heading' && a.role && a.role !== 'focus') S = a.role === 'out' ? { size: 26, weight: 700, fill: INK, lh: 46 } : a.role === 'good' && !/^\s*=/.test(content().join(' ')) ? { size: 24, weight: 700, fill: INK, lh: 40 } : { size: 30, weight: 700, fill: INK, lh: 50 };
        if (kind === 'heading' && !a.role && /=\s*\d+\s*$/.test(content().join(' '))) S = { size: 28, weight: 700, fill: INK, lh: 46 };
        if (kind === 'code' && a.label && !inCard) {
          const pl = block(54);
          const base = pl.y + 38;
          const o = newObj('code', pl.g, { x: PX0, y: pl.y, w: 0, h: 54 });
          o.texts.push(this.write(o.g, PX0, base - 2, sh(a.label), at, at + 0.4, { 'font-size': 22, fill: GREY }));
          const cx0 = PX0 + this.measure(sh(a.label), 22) + 28, s2 = content().map(sh).join(' ');
          o.texts.push(this.write(o.g, cx0, base, s2, at + 0.3, at + 1.0, { 'font-size': 36, 'font-weight': 700, fill: a.role ? roleC(a.role) : INK }));
          o.line = { x: cx0, base, size: 36, weight: 700, s: s2 };
          o.box = { x: cx0, y: base - 30, w: this.measure(s2, 36, 700), h: 38 };
          return 1.0;
        }
        const keyVal = kind === 'list' && content().every(x => /^[^:]{1,14}:\s/.test(x));
        if (keyVal) S = { size: 24, weight: 400, fill: INK, lh: 38 };
        const fill = a.role ? roleC(a.role, S.fill) : S.fill;
        let lines = content().map(sh);
        if (kind === 'list' && !keyVal) lines = lines.map(s => '• ' + s);
        if (kind === 'steps') lines = lines.map((s, i) => `${i + 1}. ` + s);
        if (kind === 'quote' && lines.length) lines[lines.length - 1] = `“${lines[lines.length - 1].replace(/^["“]|["”]$/g, '')}”`;

        if (kind === 'node') {
          const s = lines.join(' ');
          const tw = Math.min(this.measure(s, S.size, S.weight), 300);
          const w = tw + 28, h = 46;
          const last = ctx.getLastNode();
          let pl: { x: number; y: number; g: SVGGElement };
          if (a.right_of && resolve(a.right_of)) { const r = resolve(a.right_of)!; pl = { x: r.box.x + r.box.w + 46, y: r.box.y, g: r.o.g.parentNode as SVGGElement }; }
          else if (!a.below && !inCard && last && last.page === ctx.page() && last.box.x + last.box.w + 46 + w <= PX1) pl = { x: last.box.x + last.box.w + 46, y: last.box.y, g: last.g.parentNode as SVGGElement };
          else pl = block(h + 6, PX0 + 6);
          const o = newObj('node', pl.g, { x: pl.x, y: pl.y + 3, w, h });
          o.stroke = this.stroke(o.g, rectP(pl.x, pl.y + 3, w, h), at, at + 0.4, { 'stroke-width': 2.2 });
          o.texts.push(this.write(o.g, pl.x + w / 2, pl.y + 3 + h * 0.68, s, at + 0.15, at + 0.5, { 'text-anchor': 'middle', 'font-size': S.size, 'font-weight': S.weight, fill }));
          ctx.setLastNode(o);
          return 0.5;
        }
        if (kind === 'card') {
          const atTop = ctx.atTop();
          const pl = block(0);
          const x = inCard ? inCard.box.x + 16 : PX0 - 4, w = inCard ? inCard.box.w - 32 : PX1 - 4 - x;
          const top = pl.y + (atTop ? 16 : 10);
          const o = newObj('card', pl.g, { x, y: top, w, h: 20 });
          o.parentCard = inCard;
          let cy = top + 36;
          let d = 0.6;
          lines.forEach((s, i) => {
            for (const ln of this.wrap(s, i ? 22 : S.size, i ? 400 : S.weight, w - 40)) {
              const dd = cl(ln.length * 0.024, 0.3, 0.9);
              o.texts.push(this.write(o.g, x + 20, cy, ln, at + d, at + d + dd, { 'font-size': i ? 22 : S.size, 'font-weight': i ? 400 : S.weight, fill: i ? GREY : fill }));
              d += dd; cy += i ? 32 : 36;
            }
          });
          o.cursorY = cy - 26;
          o.box.h = cy - top - 12;
          const box = o.box;
          o.stroke = this.stroke(o.g, () => rectP(box.x, box.y, box.w, box.h), at, at + 0.6, { stroke: BEIGE, 'stroke-width': 2.6 });
          if (inCard) grow(o);
          // the page flow continues below the card's final height
          this.cardFlow.push({ card: o, page: ctx.page() });
          ctx.place(0, at, { hold: true });
          return d;
        }
        // label / equation / code / list / steps / quote
        const right = a.right_of ? resolve(a.right_of) : null;
        let x0 = right ? right.box.x + right.box.w + (right.o.kind === 'row' ? 32 : 18) : undefined;
        const tray = kind === 'list' && !right && !a.below && !inCard && this.tray && this.tray.page === ctx.page() ? this.tray : null;
        if (tray) {
          this.tray = null;
          this.stroke(this.pages[ctx.page()].g, [[tray.x + 50, tray.y - 4], [tray.x + 48, tray.y + 116]], at - 0.1, at + 0.1, { stroke: BEIGE, 'stroke-width': 2 });
          x0 = tray.x + 70;
        }
        const KEYC: Record<string, string> = { out: RED, in: ORANGE, wrong: RED, good: GREEN };
        if (right && x0! + this.measure(lines.join(' '), S.size, S.weight) > PX1) { // no room beside it: tuck it inside the right end
          x0 = Math.max(right.box.x + 20, right.box.x + right.box.w - 16 - this.measure(lines.join(' '), S.size, S.weight));
        }
        const maxW = (inCard ? inCard.box.x + inCard.box.w - 20 : PX1) - (x0 ?? (inCard ? inCard.box.x + 20 : PX0));
        const wrapped: { s: string; size: number; weight: number; fill: string }[] = [];
        lines.forEach((s, i) => {
          const isMeta = kind === 'quote' && i < lines.length - 1;
          const size = isMeta ? 18 : S.size, weight = isMeta ? 700 : S.weight;
          const key = keyVal ? (s.match(/^([^:]+):/)?.[1] ?? '').trim().toLowerCase() : '';
          for (const ln of this.wrap(s, size, weight, maxW)) wrapped.push({ s: ln, size, weight, fill: isMeta ? GREY : KEYC[key] ?? fill });
        });
        const prevObj = [...this.objs.values()].filter(x => x.page === ctx.page()).pop();
        const headGap = kind === 'heading' && !ctx.atTop() ? (a.role === 'focus' && prevObj?.kind === 'hits' ? 44 : a.role === 'focus' ? (prevObj && this.cardFlow.some(cf => cf.page === ctx.page() && prevObj.box.y >= cf.card.box.y && prevObj.box.y <= cf.card.box.y + cf.card.box.h) ? 18 : 34) : prevObj && TEXT_KINDS.has(prevObj.kind) && ctx.segFirst && a.role !== 'out' ? (a.role === 'good' && !/^\s*=/.test(content().join(' ')) ? 14 : 34) : prevObj?.kind === 'rule' ? -8 : 0) : 0;
        // a new spoken line that opens with a coloured label after other words leaves a gap (scene 5)
        const labGap = kind === 'label' && a.role === 'focus' && !right && !inCard && !ctx.atTop() && prevObj ? ((ctx.segFirst && ((TEXT_KINDS.has(prevObj.kind) && prevObj.kind !== 'heading') || prevObj.kind === 'pairs')) ? 36 : (prevObj.kind === 'sum' || (prevObj.kind === 'row' && [...this.objs.values()].some(q => q.kind === 'question' && q.page === ctx.page()))) ? 70 : 0) : 0;
        const asideGap = kind === 'label' && a.role === 'note' && prevObj?.kind === 'recap' ? 48 : kind === 'label' && prevObj?.kind === 'said' ? 20 : 0;
        const extra = kind === 'equation' ? 14 : kind === 'heading' ? headGap - 10 : labGap + asideGap;
        if (right && right.o.kind === 'row' && kind === 'label') wrapped.forEach(l => { l.size = 21; l.weight = 700; });
        if (right && right.part !== undefined && right.o.kind !== 'row' && kind === 'label') wrapped.forEach(l => { l.size = 20; l.weight = 700; });
        if (right && right.o.kind === 'heading' && kind === 'label') wrapped.forEach(l => { l.size = 19; });
        const h = wrapped.reduce((acc, l) => acc + (l.size < 20 ? 28 : S.lh), 0) + extra;
        const pl = right ? { x: x0!, y: right.box.y + Math.max(0, (right.box.h - h) / 2), g: right.o.g.parentNode as SVGGElement }
          : tray ? { x: x0!, y: tray.y, g: this.pages[ctx.page()].g } : block(h);
        if (listing) pl.x += 16;
        if (headGap) pl.y += headGap;
        if (labGap) pl.y += labGap;
        if (asideGap) pl.y += asideGap;
        if (tray) ctx.place(0, at, { y: tray.y + Math.max(h, 116) });
        const o = newObj(kind, pl.g, { x: pl.x, y: pl.y, w: 0, h });
        let y = pl.y, d = 0;
        for (const l of wrapped) {
          const lh = l.size < 20 ? 28 : S.lh;
          const dd = cl(l.s.length * 0.024, 0.3, 0.9);
          o.texts.push(this.write(o.g, pl.x, y + lh * 0.7, l.s, at + d, at + d + dd, { 'font-size': l.size, 'font-weight': l.weight, fill: l.fill }));
          o.box.w = Math.max(o.box.w, this.measure(l.s, l.size, l.weight));
          if (!o.tb) o.tb = { x: pl.x, y: y + lh * 0.7 - 0.82 * l.size, w: 0, h: 1.05 * l.size };
          o.tb.w = o.box.w; o.tb.h = y + lh * 0.7 + 0.23 * l.size - o.tb.y;
          y += lh; d += dd;
        }
        if (wrapped.length === 1) o.line = { x: pl.x, base: pl.y + (wrapped[0].size < 20 ? 28 : S.lh) * 0.7, size: wrapped[0].size, weight: wrapped[0].weight, s: wrapped[0].s };
        if (listing) { // each line of code is a part
          let yy = pl.y;
          wrapped.forEach(l => { const base = yy + S.lh * 0.7; o.parts.push({ x: pl.x - 6, y: base - 21, w: this.measure(l.s, l.size, l.weight) + 12, h: 30 }); yy += S.lh; });
          o.partTexts = o.texts.slice(); o.texts = [];
        }
        if (kind === 'list' || kind === 'steps') { // list items are addressable parts
          let yy = pl.y;
          wrapped.forEach(l => { o.parts.push({ x: pl.x, y: yy + 4, w: this.measure(l.s, l.size, l.weight), h: S.lh - 6 }); yy += S.lh; });
          o.partTexts = o.texts.slice(); o.texts = [];
        }
        return d;
      }
      case 'fill': {
        const o = this.objs.get(a.object!);
        if (!o?.columns) return skip('requires a columns object');
        if (o.page !== ctx.page()) return skip('columns are on another page');
        const { heights, filled, baseline, unit, liftEnds } = o.columns;
        const level = a.level!;
        if (!validColumnFill(a.range, level, heights.length) || level > Math.max(...heights)) return skip('column fill range or level is out of bounds');
        const [first, last] = a.range;
        const start = Math.max(at, ...liftEnds.slice(first, last + 1));
        const surface = baseline - level * unit;
        const waterColor = '#2377bb';
        this.stroke(o.g, lineP(o.box.x + first * unit, surface, o.box.x + (last + 1) * unit, surface), start, start + 0.38,
          { stroke: waterColor, 'stroke-width': 2, 'stroke-dasharray': '5 5', R: 0.6 });
        let end = start + 0.38;
        for (let column = first; column <= last; column++) {
          for (let block = filled[column]; block < level; block++) {
            const top = baseline - (block + 1) * unit + 1.2;
            const bottom = top + unit - 2.4;
            const square = mk('rect', { x: o.box.x + column * unit + 1.2, y: bottom, width: unit - 2.4, height: 0, rx: 2,
              fill: '#81cafa', stroke: waterColor, 'stroke-width': 1.3, opacity: 0, 'data-fill-column': column, 'data-fill-block': block }, o.g);
            const when = start + 0.3 + block * 0.24;
            this.DYN.push(t => {
              const p = eio(pr(t, when, when + 0.34));
              const h = (bottom - top) * p;
              square.setAttribute('y', String(bottom - h));
              square.setAttribute('height', String(h));
              square.setAttribute('opacity', String(p > 0 ? 1 : 0));
            });
            end = Math.max(end, when + 0.34);
          }
          filled[column] = Math.max(filled[column], level);
        }
        this.info.timeline.push({ t: start, what: `fill ${a.object} columns ${first}–${last} to level ${level}` });
        return end - at;
      }
      case 'frame': {
        const row = this.objs.get(a.row!);
        if (!row || !row.parts.length) return skip(`row ${a.row} not on notepad`);
        const earlier = [...this.objs.values()].filter(f => f.frameOf === a.row).length;
        const o: Obj = { id: a.id!, kind: 'frame', page: row.page, g: mk('g', {}, row.g.parentNode as SVGGElement), box: { ...row.box }, parts: [], texts: [], partTexts: [], partStrokes: [], frameOf: a.row, range: clampRange(a.range!, row.parts.length), moves: [], pad: earlier ? [4, 15] : [8, 9] };
        this.objs.set(o.id, o);
        const color = a.role ? roleC(a.role) : BLUE;
        o.stroke = this.stroke(o.g, () => { const b = this.frameBox(o, this.t); return rectP(b.x, b.y, b.w, b.h); }, at, at + 0.6, earlier ? { stroke: color, 'stroke-width': 3, 'stroke-dasharray': '2 9', R: 2 } : { stroke: color, 'stroke-width': 3.6, R: 2 });
        if (a.label === '→') {
          const ax = row.box.x + row.box.w + 14, ay = row.box.y + row.box.h / 2;
          this.stroke(o.g, [[ax, ay], [ax + 46, ay]], at + 0.5, at + 0.8, { stroke: color, 'stroke-width': 3 });
          this.stroke(o.g, [[ax + 36, ay - 10], [ax + 47, ay], [ax + 36, ay + 10]], at + 0.75, at + 0.9, { stroke: color, 'stroke-width': 3 });
        } else if (a.label) this.write(o.g, row.box.x + row.box.w + 18, row.box.y + (earlier ? 48 : 22), a.label, at + 0.3, at + 0.6, { 'font-size': 18, fill: color });
        if (earlier) return 0.6;
        const st = o.stroke;
        this.DYN.push(t => { // the outline thickens while it moves
          const mv = o.moves!.find(m => t >= m.a && t < m.a + 1.2);
          if (mv || t < at + 2) st.el.setAttribute('stroke-width', String((o.moves!.length ? 4.5 : 3.6) + (mv ? Math.sin(pr(t, mv.a, mv.a + 1.2) * Math.PI) * 1.5 : 0)));
        });
        return 0.6;
      }
      case 'move': {
        const o = this.objs.get(a.id!);
        if (!o || !o.frameOf) return skip(`${a.id} is not an outline`);
        const n = this.objs.get(o.frameOf)!.parts.length;
        const from = this.rangeAt(o, at), to = clampRange(a.range!, n);
        o.moves!.push({ a: at, from, to });
        // dashed ghost where the outline was
        const gb = this.boxFor(o, from);
        if (!this.objs.get(o.frameOf)!.first) return 1.2;
        const ghost = mk('path', { fill: 'none', stroke: BLUE, 'stroke-width': 2.6, 'stroke-dasharray': '6 9', 'stroke-linecap': 'round', opacity: 0 }, o.g);
        const seed = this.seedN++;
        this.DYN.push(t => { ghost.setAttribute('d', sketch(rectP(gb.x, gb.y, gb.w, gb.h), seed, { R: 1.2, passes: 1 })); ghost.setAttribute('opacity', String(0.45 * pr(t, at + 1.1, at + 1.6))); });
        return 1.2;
      }
      case 'highlight':
      case 'circle': case 'cross': case 'check': case 'underline': case 'box': case 'strike': case 'brace': {
        let r = resolve(a.object);
        if (!r) return skip(`unknown ${a.object}`);
        if (a.range && r.o.parts.length && r.part === undefined) { // a run of cells
          const [i0, i1] = clampRange(a.range, r.o.parts.length), A = r.o.parts[i0], B = r.o.parts[i1];
          r = { o: r.o, box: { x: A.x, y: A.y, w: B.x + B.w - A.x, h: Math.max(A.h, B.y + B.h - A.y) } };
        }
        const role = a.op === 'highlight' ? (a.role ?? 'focus') : a.op === 'cross' ? 'wrong' : a.op === 'check' ? 'good' : a.op === 'strike' ? 'out' : a.role;
        const b = r.o.frameOf && r.part === undefined ? this.frameBox(r.o, at) : r.part === undefined && r.o.tb && (a.op === 'box' || a.op === 'check' || a.op === 'underline') ? r.o.tb : r.box;
        const par = r.o.g;
        const texts = textsOf(r);
        const cx = b.x + b.w / 2, cy = b.y + b.h / 2;
        let op = a.op === 'highlight' ? ({ in: 'band', out: 'slash', wrong: 'cross', good: 'check', note: 'underline', focus: r.o.frameOf ? 'pulse' : r.part !== undefined ? 'circle' : 'box' } as Record<string, string>)[role!] : a.op;
        if (a.op === 'highlight' && a.range && r.o.kind === 'row') op = 'band';
        if (((a.op === 'highlight' && op !== 'band') || ((a.op === 'underline' || a.op === 'circle') && r.part !== undefined && (role === 'in' || role === 'out'))) && role && role !== 'focus' && role !== 'note') texts.forEach(e => this.color(e, at + 0.15, role === 'in' ? '#b84a00' : role === 'good' ? GREEN : RED));
        if (r.o.kind === 'stairs' && r.part !== undefined) {
          const S = r.o.st!, i = r.part, C = (S.x0[i] + S.x1[i]) / 2, y = S.y[i];
          const last = S.hops.length ? S.hops[S.hops.length - 1].to : 0;
          if (i !== last) S.hops.push({ a: Math.max(S.show, at - 0.5), to: i });
          if (op === 'cross') { this.stroke(par, lineP(S.x1[i] + 2, y - 30, S.x1[i] + 2, y + 4), at, at + 0.2, { stroke: RED, 'stroke-width': 5 }); return 0.3; }
          if (op === 'circle') { this.stroke(par, ellP(C, y - 14, 26, 20), at, at + 0.5, { stroke: roleC(role ?? 'out'), 'stroke-width': 2.4, 'stroke-dasharray': '3 6' }); return 0.5; }
        }
        if (op === 'box' && r.o.kind === 'said') {
          const b2 = r.o.box;
          this.stroke(par, rectP(b2.x, b2.y, b2.w, b2.h), at, at + 0.5, { stroke: roleC(role), 'stroke-width': 3 });
          return 0.5;
        }
        if ((op === 'check' || op === 'cross') && r.o.kind === 'question') {
          const base = r.o.line!.base, x = PX1 - 78;
          if (op === 'check') this.stroke(par, checkP(x, base - 10, 1.1), at, at + 0.3, { stroke: GREEN, 'stroke-width': 4 });
          else { this.stroke(par, [[x + 1, base - 26], [x + 23, base - 4]], at, at + 0.15, { stroke: RED, 'stroke-width': 4 }); this.stroke(par, [[x + 23, base - 26], [x + 1, base - 4]], at + 0.15, at + 0.3, { stroke: RED, 'stroke-width': 4 }); }
          return 0.35;
        }
        if (op === 'box' && r.o.kind === 'story' && r.part !== undefined) {
          const b2 = r.o.parts[r.part];
          this.stroke(par, rectP(b2.x, b2.y, b2.w, b2.h), at, at + 0.5, { stroke: roleC(role), 'stroke-width': 2.6 });
          return 0.5;
        }
        if (op === 'circle' && r.o.kind === 'nest' && r.part !== undefined && r.o.nest?.key && r.part === r.o.parts.length - 1) {
          const K = r.o.nest.key;
          this.stroke(par, ellP(K.x + 20, K.y + 2, 40, 26), at, at + 0.5, { stroke: roleC(role), 'stroke-width': 2.8 });
          return 0.5;
        }
        if (op === 'check' && r.o.kind === 'pairs' && r.part !== undefined) {
          const xe = r.o.vEnd![r.part], cy2 = r.box.y + r.box.h / 2;
          this.stroke(par, checkP(xe + 26, cy2 - 4, 1.1), at, at + 0.3, { stroke: GREEN, 'stroke-width': 4 });
          return 0.35;
        }
        if (op === 'check' && r.o.kind === 'speech') {
          const yb = r.o.box.y + r.o.box.h + 52;
          this.stroke(par, checkP(PX0 + 10, yb - 12, 0.9), at, at + 0.3, { stroke: GREEN, 'stroke-width': 4 });
          if (a.label) this.write(par, PX0 + 50, yb, a.label, at + 0.1, at + 0.9, { 'font-size': 21, 'font-weight': 700, fill: GREEN });
          ctx.place(0, at, { y: yb + 14 });
          return 0.9;
        }
        if (r.o.kind === 'hits' && r.part !== undefined && op === 'strike') {
          const y = r.o.hits!.y[r.part], xe = r.o.hits!.quoteEnd[r.part];
          this.stroke(par, lineP(PX0 + 88, y - 8, xe + 28, y - 10), at, at + 0.3, { stroke: GREY, 'stroke-width': 2 });
          if (a.label) { this.write(par, xe + 50, y + 4, a.label, at + 0.2, at + 0.6, { 'font-size': 17, fill: GREY }); return 0.6; }
          return 0.3;
        }
        if (r.o.kind === 'numberline' && r.part !== undefined && (op === 'check' || op === 'cross')) {
          const x = r.o.nl!.xs[r.part], y = r.o.nl!.y;
          const col = op === 'cross' ? RED : role === 'in' || a.role === 'in' ? ORANGE : BLUE;
          if (op === 'check') this.stroke(par, checkP(x - 12, y - 34, 0.8), at, at + 0.3, { stroke: col, 'stroke-width': 3.4 });
          else {
            this.stroke(par, lineP(x - 11, y - 39, x + 11, y - 17), at, at + 0.2, { stroke: RED, 'stroke-width': 3.5 });
          }
          if (a.label) this.write(par, x, y - 52, a.label, at + 0.2, at + 0.5, { 'text-anchor': 'middle', 'font-size': 19, fill: col, 'font-weight': col === BLUE ? 400 : 700 });
          return 0.5;
        }
        switch (op) {
          case 'band': {
            if (r.part !== undefined && role === 'in' && r.o.kind === 'row') { // "in!" tag above the cell, as in scene 1
              const tag = txt(par, cx, b.y - 20, 'in!', { 'text-anchor': 'middle', 'font-family': 'Kalam', 'font-weight': 700, 'font-size': 26, fill: ORANGE, opacity: 0 });
              this.DYN.push(t => { tag.setAttribute('opacity', String(pr(t, at + 0.2, at + 0.45))); tag.setAttribute('transform', `translate(0 ${(1 - eo(pr(t, at + 0.2, at + 0.6))) * 10})`); });
            }
            const band = mk('path', { fill: ({ in: HL, good: '#b9e3c6', out: '#f6c2bb', wrong: '#f6c2bb' } as Record<string, string>)[role!] ?? '#c9d3ff', opacity: 0, style: 'mix-blend-mode:multiply' }, par);
            par.insertBefore(band, par.firstChild);
            const hx = b.x + 4, w = b.w - 8, seed = this.seedN++;
            const bo = role === 'in' ? 0.8 : 1;
            this.DYN.push(t => { const k = eio(pr(t, at, at + 0.4)), hr = rng(seed + Math.floor(t * 7) % 3); band.setAttribute('d', k ? `M${hx} ${b.y + 6 + hr() * 3}L${hx + w * k} ${b.y + 4 + hr() * 3}L${hx + w * k + 2} ${b.y + b.h - 5 + hr() * 3}L${hx - 2} ${b.y + b.h - 3 + hr() * 3}Z` : ''); band.setAttribute('opacity', String(bo * k)); });
            return 0.45;
          }
          case 'slash': {
            if (r.part !== undefined && r.o.partStrokes[r.part]) this.fade(r.o.partStrokes[r.part].el, at, 0.4, 0.5);
            const movedOff = r.part !== undefined && [...this.objs.values()].some(f => f.frameOf === r.o.id && f.moves!.some(m => Math.abs(m.a - at) < 1.6 && m.from[0] <= r.part! && m.to[0] > r.part!));
            if (movedOff) { this.fade(r.o.partTexts[r.part!], at, 0.4, 0.6); return 0.45; }
            const sl = this.stroke(par, lineP(cx - 14, cy + 7, cx + 14, cy - 9), at + 0.1, at + 0.35, { stroke: RED, 'stroke-width': 3 });
            if (r.part !== undefined) this.lastOut = { o: r.o, part: r.part, slash: sl, at };
            return 0.45;
          }
          case 'pulse': {
            const st = r.o.stroke!;
            this.DYN.push(t => { const k = pr(t, at, at + 0.8); if (k > 0 && k < 1) st.el.setAttribute('stroke-width', String(3.6 + Math.sin(k * Math.PI) * 2.5)); });
            return 0.6;
          }
          case 'cross':
            this.stroke(par, lineP(b.x - 6, b.y + 3, b.x + b.w + 6, b.y + b.h - 2), at, at + 0.2, { stroke: RED, 'stroke-width': 4 });
            this.stroke(par, lineP(b.x + b.w + 6, b.y + 3, b.x - 6, b.y + b.h - 2), at + 0.2, at + 0.4, { stroke: RED, 'stroke-width': 4 });
            return 0.45;
          case 'check': {
            const kx = Math.min(b.x + b.w + 26, PX1 - 30);
            const big = b.h > 50;
            this.stroke(par, checkP(kx, cy + 2, big ? 1.2 : 1), at, at + 0.3, { stroke: GREEN, 'stroke-width': big ? 4 : 3.5 });
            if (a.label) { this.write(par, kx + 38, cy + 8, a.label, at + 0.1, at + 0.5, { 'font-size': 22, 'font-weight': 700, fill: GREEN }); return 0.5; }
            return 0.35;
          }
          case 'circle':
            if (r.sub) { // words inside a line: a snug ring, its word after the line
              this.stroke(par, ellP(cx + 4, cy - 1, b.w / 2 + 8, b.h / 2 + 5), at, at + 0.5, { stroke: roleC(role), 'stroke-width': 3, R: 2 });
              if (a.label && r.o.answered) { this.write(par, b.x - 32, r.o.line!.base + 40, a.label, at + 0.4, at + 0.9, { 'font-size': 18, 'font-weight': 700, fill: roleC(role) }); ctx.place(0, at, { y: r.o.line!.base + 40 + 6 }); return 0.9; }
              if (a.label) { this.write(par, r.o.box.x + r.o.box.w + 27, r.o.line!.base - 2, a.label, at + 0.4, at + 0.9, { 'font-size': 22, 'font-weight': 700, fill: roleC(role) }); return 0.9; }
              return 0.5;
            }
            this.stroke(par, ellP(cx, cy, b.w / 2 + 12, b.h / 2 + 10), at, at + 0.5, { stroke: roleC(role), 'stroke-width': 3, R: 2 });
            if (a.label) { this.write(par, Math.max(PX0 + 40, cx - 44), b.y + b.h + 30, a.label, at + 0.4, at + 0.8, { 'text-anchor': 'middle', 'font-size': 19, 'font-weight': 700, fill: roleC(role) }); return 0.8; }
            return 0.5;
          case 'underline':
            this.stroke(par, underP(b.x - 2, b.x + b.w + 4, b.y + b.h + 4), at, at + 0.35, { stroke: roleC(role), 'stroke-width': 2.6 });
            return 0.4;
          case 'box': {
            let bb = b;
            if (r.o.kind === 'sum') { // a box on a sum reaches down over the sums lined up under it
              const below = [...this.objs.values()].filter(x => x.kind === 'sum' && x.page === r.o.page && x.sum!.y > r.o.sum!.y);
              const yMax = Math.max(b.y + b.h, ...below.map(x => x.sum!.y + 6));
              bb = { ...b, h: yMax - b.y };
            }
            if (r.o.kind === 'card') { const cb = r.o.box; this.stroke(r.o.g.parentNode as SVGGElement, () => rectP(cb.x - 6, cb.y - 6, cb.w + 12, cb.h + 12), at, at + 0.6, { stroke: roleC(role), 'stroke-width': 4, R: 1.8 }); return 0.6; }
            this.stroke(par, rectP(bb.x - 10, bb.y - 8, bb.w + 20, bb.h + 16), at, at + 0.5, { stroke: roleC(role), 'stroke-width': 3, R: 1.8 });
            if (a.label) { this.write(par, bb.x - 4, bb.y + bb.h + 32, a.label, at + 0.4, at + 0.9, { 'font-size': 19, 'font-weight': 700, fill: roleC(role) }); ctx.place(0, at, { y: bb.y + bb.h + 85 }); return 0.9; }
            return 0.5;
          }
          case 'strike':
            this.stroke(par, lineP(b.x - 4, cy + 2, b.x + b.w + 4, cy - 2), at, at + 0.3, { stroke: RED, 'stroke-width': 3 });
            return 0.35;
          case 'brace': {
            const y = b.y + b.h + 16;
            this.stroke(par, braceP(b.x + 2, b.x + b.w - 2, y, 18), at, at + 0.5, { stroke: GREEN, 'stroke-width': 2.8 });
            if (a.label) { this.write(par, cx, y + 50, a.label, at + 0.4, at + 0.8, { 'text-anchor': 'middle', 'font-weight': 700, 'font-size': 22, fill: GREEN }); ctx.place(0, at); }
            return a.label ? 0.8 : 0.5;
          }
        }
        return 0.4;
      }
      case 'ask': {
        const r = resolve(a.object);
        if (!r) return skip(`unknown ${a.object}`);
        const b = r.box;
        const q = this.write(r.o.g, b.x + b.w / 2, b.y - 18, a.text ?? '?', at, at + 0.3, { 'text-anchor': 'middle', 'font-size': 40, 'font-weight': 700, fill: ORANGE });
        this.asks.push({ el: q, a: at });
        return 0.4;
      }
      case 'connect': {
        const f = resolve(a.from), to = resolve(a.to);
        if (!f || !to) return skip(`${a.from} -> ${a.to} not on notepad`);
        if (f.o.kind === 'nest' && f.o.nest?.key && f.part !== undefined) {
          const K = f.o.nest.key, PATH: Pt[] = [[70, 52], [108, 84], [140, 114], [150, 154]], col = a.role ? roleC(a.role) : ORANGE;
          let px = 0, py = 0;
          PATH.forEach(([x1, y1], k) => {
            const t0 = at + 0.8 * k;
            this.stroke(f.o.g, quadP(K.x + 44 + px, K.y + 18 + py, K.x + 44 + (px + x1) / 2 + 14, K.y + 18 + (py + y1) / 2 - 18, K.x + 44 + x1, K.y + 18 + y1), t0, t0 + 0.5, { stroke: col, 'stroke-width': 2.4, 'stroke-dasharray': '6 5' });
            K.travel.push({ a: t0, dx: x1, dy: y1 });
            px = x1; py = y1;
          });
          const end = at + 0.8 * PATH.length;
          if (a.label) this.write(f.o.g, K.x + 194, K.y + 208, a.label, end - 0.4, end, { 'font-size': 22, 'font-weight': 700, fill: col });
          return 0.8 * PATH.length;
        }
        if (f.o === to.o && f.o.kind === 'stairs' && f.part !== undefined && to.part !== undefined) {
          const S = f.o.st!, i = to.part, j = f.part, rx = S.x1[i], y1 = S.y[j] - 52, y0 = S.y[i] - 56, col = a.role ? roleC(a.role) : ORANGE;
          S.hops.push({ a: at, to: i });
          this.stroke(f.o.g, quadP(rx + 34, y1, rx + 44, y0 - 14, rx - 8, y0), at, at + 0.45, { stroke: col, 'stroke-width': 2.4, 'stroke-dasharray': '6 6' });
          const hp = mk('path', { fill: 'none', stroke: col, 'stroke-width': 2.4, 'stroke-linecap': 'round' }, f.o.g), seed = this.seedN++;
          this.DYN.push(t => hp.setAttribute('d', t >= at + 0.4 ? head(rx - 8, y0, Math.PI * 1.03, seed) : ''));
          return 0.5;
        }
        const A = f.box, B = to.box;
        let p0: Pt = [0, 0], p1: Pt = [0, 0], cp: Pt = [0, 0];
        const inside = (P: Box, Q: Box) => P.x >= Q.x - 2 && P.y >= Q.y - 2 && P.x + P.w <= Q.x + Q.w + 2 && P.y + P.h <= Q.y + Q.h + 2;
        if (inside(A, B) || inside(B, A)) { // nested cards: a short hook in the gap at the top right
          const [I, O] = inside(A, B) ? [A, B] : [B, A];
          const pi: Pt = [I.x + I.w - 40, I.y - 3], po: Pt = [O.x + O.w - 40, O.y + 12];
          [p0, p1] = inside(A, B) ? [pi, po] : [po, pi];
          cp = [Math.max(p0[0], p1[0]) + 22, (p0[1] + p1[1]) / 2];
        } else if (B.y >= A.y + A.h - 4) { p0 = [A.x + A.w / 2, A.y + A.h + 6]; p1 = [B.x + B.w / 2, B.y - 8]; cp = [(p0[0] + p1[0]) / 2 + 30, (p0[1] + p1[1]) / 2]; }
        else if (B.y + B.h <= A.y + 4) { p0 = [A.x + A.w / 2, A.y - 6]; p1 = [B.x + B.w / 2, B.y + B.h + 8]; cp = [(p0[0] + p1[0]) / 2 + 30, (p0[1] + p1[1]) / 2]; }
        else if (B.x >= A.x + A.w) { p0 = [A.x + A.w + 6, A.y + A.h / 2]; p1 = [B.x - 8, B.y + B.h / 2]; cp = [(p0[0] + p1[0]) / 2, Math.min(p0[1], p1[1]) - 18]; }
        else { p0 = [A.x - 6, A.y + A.h / 2]; p1 = [B.x + B.w + 8, B.y + B.h / 2]; cp = [(p0[0] + p1[0]) / 2, Math.min(p0[1], p1[1]) - 18]; }
        const pts = quadP(p0[0], p0[1], cp[0], cp[1], p1[0], p1[1]);
        const par = to.o.g.parentNode as SVGGElement;
        const g = mk('g', {}, par);
        this.stroke(g, pts, at, at + 0.5, { stroke: GREY, 'stroke-width': 2.4 });
        const ang = Math.atan2(p1[1] - cp[1], p1[0] - cp[0]);
        const hp = mk('path', { fill: 'none', stroke: GREY, 'stroke-width': 2.4, 'stroke-linecap': 'round' }, g);
        const seed = this.seedN++;
        this.DYN.push(t => hp.setAttribute('d', t >= at + 0.48 ? head(p1[0], p1[1], ang, seed) : ''));
        if (a.label) {
          const lx = (p0[0] + p1[0]) / 2 + 14, ly = (p0[1] + p1[1]) / 2 + (Math.abs(p1[1] - p0[1]) > 20 ? 6 : -12);
          this.write(g, Math.min(lx, PX1 - this.measure(a.label, 19)), ly, a.label, at + 0.45, at + 0.85, { 'font-size': 19, fill: GREY });
        }
        if (a.id) this.objs.set(a.id, { id: a.id, kind: 'arrow', page: ctx.page(), g, box: { x: Math.min(p0[0], p1[0]), y: Math.min(p0[1], p1[1]), w: Math.abs(p1[0] - p0[0]), h: Math.abs(p1[1] - p0[1]) }, parts: [], texts: [], partTexts: [], partStrokes: [] });
        return a.label ? 0.85 : 0.55;
      }
      case 'remove': {
        const r = resolve(a.object);
        if (!r) return skip(`unknown ${a.object}`);
        this.fade(r.o.g, at, 0, 0.4);
        const mine = [...this.objs.values()].filter(x => x.page === r.o.page && x.kind !== 'frame');
        if (r.part === undefined && r.o.page === ctx.page() && mine.every(x => x === r.o || x.box.y < r.o.box.y)) ctx.setFlow(r.o.box.y);
        return 0.4;
      }
      case 'note': {
        const s = a.text ?? (Array.isArray(a.content) ? a.content.join(' ') : String(a.content ?? ''));
        const r = resolve(a.object);
        const fill = roleC(a.role ?? 'note', GREY);
        const tw = this.measure(sh(s), 20);
        if (r && r.o.kind === 'said' && r.part === undefined) {
          const y = r.o.box.y + r.o.box.h + 24;
          this.write(r.o.g, PX0 + 20, y, sh(s), at, at + 0.7, { 'font-size': 16, fill: GREY });
          ctx.place(0, at, { y: y - 4 });
          return 0.7;
        }
        if (r && r.part === undefined && r.o.line && /\?\s*$/.test(r.o.line.s)) {
          const L = r.o.line, ans = sh(s), col = roleC(a.role ?? 'good');
          r.o.answered = true;
          if (a.role === 'out') { // a wrong answer, written off to the side and struck through
            const x = PX0 + 290, w = this.measure(ans, 30, 700);
            this.write(r.o.g, x, L.base, ans, at, at + 0.3, { 'font-size': 30, 'font-weight': 700, fill: col });
            this.stroke(r.o.g, [[x - 4, L.base - 10], [x + w + 4, L.base - 12]], at + 1.2, at + 1.4, { stroke: col, 'stroke-width': 2.6 });
            return 0.4;
          }
          // the right answer takes the place of the "?"
          const qx = L.x + this.measure(L.s.replace(/\?\s*$/, ''), L.size, L.weight) + 12;
          const q = r.o.texts[r.o.texts.length - 1];
          if (q && r.o.texts.length === 1) { const full = L.s.replace(/\?\s*$/, ''); const orig = q.textContent ?? ''; this.DYN.push(t => { q.textContent = t >= at ? full : orig; }); }
          this.write(r.o.g, qx, L.base, ans, at, at + 0.3, { 'font-size': L.size, 'font-weight': 700, fill: col });
          if (r.o.tb) r.o.tb = { ...r.o.tb, w: qx + this.measure(ans, L.size, 700) - r.o.tb.x };
          return 0.35;
        }
        if (r && r.o.kind === 'row' && r.o.quiz && r.part !== undefined) {
          const b2 = r.o.parts[r.part], col = roleC(a.role ?? 'note', GREY), tx = r.o.partTexts[r.part];
          if (tx) this.DYN.push(t => { if (t >= at - 0.2) { tx.setAttribute('fill', col); if (a.role === 'out') tx.setAttribute('opacity', String(1 - 0.6 * pr(t, at - 0.2, at + 0.3))); } });
          this.write(r.o.g, b2.x + b2.w / 2, b2.y + b2.h + 36, sh(s), at, at + 0.4, { 'text-anchor': 'middle', 'font-size': 18, 'font-weight': 700, fill: col });
          ctx.place(0, at, { y: b2.y + b2.h + 50 });
          return 0.4;
        }
        if (r && r.o.kind === 'nest' && r.o.nest?.c && r.part === undefined) {
          const [cx, cy] = r.o.nest.c;
          this.write(r.o.g, cx, cy + 10, sh(s), at, at + 0.4, { 'text-anchor': 'middle', 'font-size': 26, 'font-weight': 700, fill: roleC(a.role ?? 'out') });
          return 0.4;
        }
        // the number that just left drops into a tray, labelled with the note (scene 1, page 1)
        if (!r && a.role === 'out' && this.lastOut && this.lastOut.o.page === ctx.page()) {
          const L = this.lastOut; this.lastOut = null;
          L.slash.a = L.slash.b = 1e9;
          const cell = L.o.parts[L.part], tx = L.o.partTexts[L.part];
          const pl = ctx.place(100, at, { y: L.o.box.y + L.o.box.h + 126 });
          const ty = pl.y, x0 = PX0 + 12, t0 = Math.max(at - 0.1, L.at);
          this.stroke(pl.g, [[x0, ty], [x0 + 8, ty + 50], [x0 + 110, ty + 50], [x0 + 118, ty]], t0 - 0.1, t0 + 0.3, { 'stroke-width': 2.4 });
          const ccx = cell.x + cell.w / 2, cby = cell.y + cell.h;
          this.stroke(pl.g, quadP(ccx - 4, cby + 12, PX0, ty - 54, x0 + 38, ty - 4), t0, t0 + 0.5, { stroke: RED, 'stroke-width': 2.4, 'stroke-dasharray': '1 9', R: 0.8, passes: 1 });
          const tcx = x0 + 59, tby = ty + 40, baseY = Number(tx.getAttribute('y')), fs0 = Number(tx.getAttribute('font-size'));
          this.DYN.push(t => {
            const lv = eio(pr(t, t0, t0 + 0.6));
            tx.setAttribute('transform', lv ? `translate(${lerp(0, tcx - ccx, lv).toFixed(1)} ${lerp(0, tby - baseY, lv).toFixed(1)}) rotate(${(-12 * lv).toFixed(2)} ${ccx} ${cell.y + cell.h * 0.55})` : '');
            tx.setAttribute('font-size', String(fs0 + 12 * lv));
          });
          this.color(tx, t0 + 0.2, '#9a2a20');
          this.stroke(pl.g, lineP(tcx - 19, tby - 4, tcx + 19, tby - 22), t0 + 0.6, t0 + 0.95, { stroke: RED, 'stroke-width': 3, R: 0.8 });
          this.write(pl.g, x0 + 2, ty + 78, s, t0 + 0.5, t0 + 1.0, { 'font-size': 20, fill: GREY });
          this.tray = { page: ctx.page(), x: x0 + 118, y: ty };
          return 1.0;
        }
        if (r && r.o.kind === 'stairs') {
          const S = r.o.st!, g = r.o.g;
          if (r.part !== undefined) {
            const i = r.part, C = (S.x0[i] + S.x1[i]) / 2, last = S.hops.length ? S.hops[S.hops.length - 1].to : 0;
            if (i !== last) S.hops.push({ a: Math.max(S.show, at - 0.5), to: i });
            const strong = a.role === 'in' || a.role === 'out' || a.role === 'wrong';
            this.write(g, C, S.y[i] - (strong ? 36 : 34), s, at, at + 0.35, { 'text-anchor': 'middle', 'font-size': S.N >= 4 && !strong ? 17 : 18, 'font-weight': strong ? 700 : 400, fill: roleC(a.role ?? 'focus') });
            return 0.4;
          }
          const yl = S.y[S.N - 1];
          if (S.N >= 6) this.write(g, PX0 + 10, S.y[S.N - 2] + 6, s, at, at + 0.6, { 'font-size': 18, fill: roleC(a.role ?? 'note', GREY) });
          else { this.write(g, PX0 + 190, yl + 48, s, at, at + 0.6, { 'text-anchor': 'middle', 'font-size': 19, 'font-weight': 700, fill: roleC(a.role ?? 'note', GREY) }); ctx.place(0, at, { y: yl + 48 + 2 }); }
          return 0.6;
        }
        // a cell that steps out: a dotted drop and its note underneath (scene 1, page 2)
        if (r && a.role === 'out' && r.part !== undefined) {
          const c = r.box, ccx = c.x + c.w / 2, yb = c.y + c.h, g = r.o.g.parentNode as SVGGElement;
          this.stroke(g, quadP(ccx, yb + 10, ccx - 10, yb + 40, ccx + 26, yb + 50), at, at + 0.35, { stroke: RED, 'stroke-width': 2.2, 'stroke-dasharray': '1 8' });
          this.write(g, ccx + 34, yb + 58, s, at + 0.2, at + 0.6, { 'font-size': 20, fill: RED });
          ctx.place(0, at, { y: yb + 86 });
          return 0.6;
        }
        // beside an object; "headline, detail" becomes two lines
        const two = sh(s).split(/,\s+/);
        if (r && two.length === 2) {
          const x = this.outerRight(r.o, r.box, at) + 24;
          if (x + Math.max(this.measure(two[0], 22, 700), this.measure(two[1], 21)) <= PX1) {
            const g = r.o.g.parentNode as SVGGElement;
            this.write(g, x, r.box.y + 22, two[0], at, at + 0.4, { 'font-size': 22, 'font-weight': 700, fill });
            this.write(g, x, r.box.y + 50, two[1], at + 0.3, at + 0.6, { 'font-size': 21, fill });
            return 0.6;
          }
        }
        if (r && r.box.x + r.box.w + 18 + tw <= PX1) {
          const g = r.o.g.parentNode as SVGGElement;
          this.write(g, r.box.x + r.box.w + 18, r.box.y + r.box.h / 2 + 7, s, at, at + cl(s.length * 0.024, 0.3, 0.9), { 'font-size': 20, fill });
        } else {
          const lines = this.wrap(sh(s), 20, 400, PX1 - PX0);
          const pl = ctx.place(lines.length * 30, at, { below: r ? r.o.id : undefined });
          let d = 0;
          lines.forEach((ln, i) => { const dd = cl(ln.length * 0.024, 0.3, 0.9); this.write(pl.g, pl.x, pl.y + 22 + i * 30, ln, at + d, at + d + dd, { 'font-size': 20, fill }); d += dd; });
          return d;
        }
        return cl(s.length * 0.024, 0.3, 0.9);
      }
      case 'mark': {
        const tgt = sc.targets[a.target!];
        if (!tgt || ctx.missing.has(a.target!)) return skip(`live target ${a.target} not on screen`);
        const gone = tgt.goneAt !== undefined ? ctx.H + tgt.goneAt : 1e9;
        const ptAt: Pt = a.kind === 'ring' ? [tgt.x + tgt.w - 8, tgt.y + tgt.h + 10] : [tgt.x + tgt.w + 14, tgt.y + tgt.h * 0.8];
        this.ptrs.push({ on: at - 0.1, a: at, b: at + 0.8, at: ptAt, label: a.label ?? tgt.label ?? '', gone, off: 1e9 });
        if (a.kind !== 'point') this.marks.push({ kind: a.kind!, a: at + 0.8, d: 0.7, tgt, el: null as any, seed: 500 + this.marks.length, gone, dim: 1e9 });
        this.info.timeline.push({ t: at, what: `mark ${a.kind} on ${a.target}` });
        return a.kind === 'point' ? 0.8 : 1.5;
      }
    }
    return skip('unknown op');
  }
  private cardFlow: { card: Obj; page: number }[] = [];
  private asks: { el: SVGTextElement; a: number; off?: number }[] = [];
  private lastSum: Obj | null = null;
  private lastOut: { o: Obj; part: number; slash: Stroke; at: number } | null = null;
  private tray: { page: number; x: number; y: number } | null = null;
  // right edge of an object including any outline drawn around it
  private outerRight(o: Obj, b: Box, t: number) {
    let r = b.x + b.w;
    for (const f of this.objs.values()) if (f.frameOf === o.id) { const fb = this.frameBox(f, t); r = Math.max(r, fb.x + fb.w); }
    return r;
  }

  private rangeAt(o: Obj, t: number): [number, number] {
    let r = o.range!;
    for (const m of o.moves!) if (t >= m.a) r = m.to;
    return r;
  }
  private boxFor(o: Obj, r: [number, number]): Box {
    const row = this.objs.get(o.frameOf!)!;
    const a = row.parts[r[0]], b = row.parts[r[1]];
    const [px, py] = o.pad ?? [8, 9];
    return { x: a.x - px, y: a.y - py, w: b.x + b.w - a.x + 2 * px, h: a.h + 2 * py };
  }
  private frameBox(o: Obj, t: number): Box {
    let cur = o.range!;
    for (const m of o.moves!) {
      if (t < m.a) break;
      const k = pr(t, m.a, m.a + 1.2);
      if (k < 1) {
        const A = this.boxFor(o, m.from), B = this.boxFor(o, m.to), e = back(eio(k));
        return { x: lerp(A.x, B.x, e), y: lerp(A.y, B.y, e), w: lerp(A.w, B.w, e), h: lerp(A.h, B.h, e) };
      }
      cur = m.to;
    }
    return this.boxFor(o, cur);
  }

  // ---------- render (port of the reference render())
  render(t: number) {
    this.t = t;
    const $ = this.$;
    setBoil(Math.floor(t * 7) % 3);
    let pen: Pt | null = null;

    // live marks
    for (const A of this.marks) {
      const p = eio(pr(t, A.a, A.a + A.d));
      if (!p) { A.el.setAttribute('d', ''); continue; }
      const b = A.tgt;
      const pts = A.kind === 'ring' ? ellP(b.x + b.w / 2, b.y + b.h / 2, b.w / 2 + 6, b.h / 2 + 10) : A.kind === 'box' ? rectP(b.x - 10, b.y - 4, b.w + 20, b.h + 8) : underP(b.x - 4, b.x + b.w + 6, b.y + b.h + 4);
      A.el.setAttribute('d', sketch(pts, A.seed, { p, R: 2 }));
      let op = 1 - 0.7 * pr(t, A.dim, A.dim + 0.6);
      op *= 1 - pr(t, A.gone, A.gone + 0.4);
      A.el.setAttribute('opacity', String(op));
    }

    // pointer
    let seg: Ptr | null = null;
    for (const s of this.ptrs) if (t >= s.on) seg = s;
    if (seg) {
      const to = seg.at, from: Pt = [1062, 520];
      const k = eio(pr(t, seg.a, seg.b)), qx = (from[0] + to[0]) / 2 + 40, qy = Math.min(from[1], to[1]) - 160;
      const x = (1 - k) ** 2 * from[0] + 2 * (1 - k) * k * qx + k * k * to[0], y = (1 - k) ** 2 * from[1] + 2 * (1 - k) * k * qy + k * k * to[1];
      const off = Math.min(seg.off, seg.gone + 0.6);
      const op = pr(t, seg.on, seg.on + 0.25) * (1 - pr(t, off, off + 0.5));
      $('ptr').setAttribute('opacity', String(op));
      $('ptr').setAttribute('transform', `translate(${x.toFixed(1)} ${(y + (k === 1 ? Math.sin(t * 3) * 2 : 0)).toFixed(1)})`);
      const lost = t >= seg.gone;
      const lab = lost ? 'screen changed' : seg.label;
      const ptx = $('ptrTx') as SVGTextElement;
      if (ptx.textContent !== lab) { ptx.textContent = lab; $('ptrBg').setAttribute('width', String(lab ? ptx.getComputedTextLength() + 28 : 0)); }
      $('ptrBg').setAttribute('fill', lost ? '#5d6470' : '#3a56d4');
      $('ptrLabel').setAttribute('opacity', String(lab ? pr(t, seg.b - 0.2, seg.b + 0.1) : 0));
    } else $('ptr').setAttribute('opacity', '0');

    for (const q of this.asks) q.el.style.display = q.off !== undefined && t >= q.off + 1.4 ? 'none' : '';
    // pages
    let page = 0;
    this.pages.forEach((P, i) => { if (t >= P.a) page = i; });
    this.pages.forEach((P, i) => {
      const inn = i === 0 ? 1 : eo(pr(t, P.a, P.a + TIMING.pageIn)), out = eio(pr(t, P.b, P.b + TIMING.pageOut));
      P.g.setAttribute('opacity', String((i === 0 ? pr(t, P.a, P.a + 0.5) : inn) * (1 - out)));
      P.g.setAttribute('transform', `translate(0 ${((1 - inn) * 26 - out * 40).toFixed(1)}) rotate(${(-out * 4).toFixed(2)} 1320 86)`);
      P.g.style.display = t < P.a - 0.01 || t > P.b + 0.6 ? 'none' : '';
    });
    this.tabs.forEach((tb, i) => { const on = i === page; tb.c.setAttribute('fill', on ? '#ffcf4d' : '#2a2d48'); tb.tx.setAttribute('fill', on ? '#16182b' : '#9ea3c2'); });
    { const src = this.pages[page]?.source ?? this.conv.scenario.source; $('foot').textContent = `p.${page + 1}` + (src ? ` · ${src}` : ''); }

    for (const s of this.SK) {
      const p = eio(pr(t, s.a, s.b));
      const pts = typeof s.pts === 'function' ? s.pts() : s.pts;
      s.el.setAttribute('d', sketch(pts, s.seed, { p, R: s.R, passes: s.passes }));
      if (p > 0 && p < 1) pen = tip(pts, p);
    }
    for (const w of this.WR) { const p = eio(pr(t, w.a, w.b)); const tp = this.reveal(w, p); if (p > 0 && p < 1 && tp) pen = tp; }
    for (const f of this.DYN) f(t);
    this.colorTracks.forEach((tr, el) => { let c = tr.base; for (const [at, col] of tr.ch) if (t >= at) c = col; el.setAttribute('fill', c); });
    this.opTracks.forEach((tr, el) => { let v = tr.base; for (const [at, to, d] of tr.ch) { const k = eio(pr(t, at, at + d)); if (k > 0) v = lerp(v, to, k); } el.setAttribute('opacity', String(v)); });

    if (pen && pen[0] > 1070) { $('pen').setAttribute('opacity', '1'); $('pen').setAttribute('transform', `translate(${pen[0].toFixed(1)} ${pen[1].toFixed(1)})`); } else $('pen').setAttribute('opacity', '0');

    // dock + voice state
    let state = 'listening', speaking = false;
    const vis = this.dock.filter(tu => t >= tu.a);
    this.dock.forEach(tu => { if (t < tu.a) tu.g!.setAttribute('opacity', '0'); });
    vis.forEach((tu, idx) => {
      const k = vis.length - 1 - idx;
      const newest = vis[vis.length - 1];
      const shift = eo(pr(t, newest.a, newest.a + 0.45));
      const slot = k === 0 ? 0 : k - 1 + shift;
      const y = 922 - slot * 70 + (k === 0 ? (1 - shift) * 20 : 0);
      tu.g!.setAttribute('opacity', String((k === 0 ? shift : 1) * (slot > 2.2 ? Math.max(0, 3.2 - slot) : 1) * (k >= 3 ? 1 - shift : 1)));
      tu.g!.setAttribute('transform', `translate(0 ${y.toFixed(1)})`);
      if (tu.who === 'L') {
        const n = Math.round(tu.text!.length * pr(t, tu.a + 0.1, tu.a + TIMING.learnerType + 0.1));
        tu.tx!.textContent = tu.text!.slice(0, n) + (n < tu.text!.length && Math.floor(t * 4) % 2 ? '|' : '');
        const w = Math.min(tu.fullW ?? 400, 1100) + 44;
        tu.bg!.setAttribute('x', String(1546 - w)); tu.bg!.setAttribute('width', String(w)); tu.bg!.setAttribute('y', '-6');
        tu.tx!.setAttribute('x', String(1546 - w + 22)); tu.tx!.setAttribute('y', '25');
        tu.lab!.setAttribute('x', String(1546 - w - 12)); tu.lab!.setAttribute('y', '24');
        if (k === 0 && t < tu.a + 1.6) state = 'listening';
      } else {
        let li = -1;
        tu.lines!.forEach((L, i) => { if (t >= L[0] - 0.2) li = i; });
        if (li !== tu.cur) {
          tu.cur = li; tu.tx!.textContent = ''; tu.sp = [];
          if (li >= 0) tu.lines![li][3].forEach(([w], j) => { const s = mk('tspan', {}, tu.tx!); s.textContent = (j ? ' ' : '') + w; tu.sp!.push(s); });
        }
        tu.tx!.setAttribute('x', '160'); tu.tx!.setAttribute('y', '28'); tu.lab!.setAttribute('x', '160'); tu.lab!.setAttribute('y', '-4');
        let sp = false;
        if (li >= 0) { const L = tu.lines![li]; tu.sp!.forEach((s, j) => s.setAttribute('fill', t >= L[3][j][1] ? '#fbfaf5' : '#5b6084')); sp = t >= L[0] && t < L[1]; }
        if (li < 0) { tu.tx!.textContent = t - tu.a < 1.4 ? 'thinking…' : 'looking at the screen…'; tu.tx!.setAttribute('fill', '#7d83ad'); } else tu.tx!.setAttribute('fill', '#fbfaf5');
        tu.bars!.forEach((b, i) => { const h = sp ? 8 + 22 * Math.abs(Math.sin(t * (7 + i * 1.9) + i)) : 6; b.setAttribute('x', String(66 + i * 9)); b.setAttribute('height', h.toFixed(1)); b.setAttribute('y', (18 - h / 2).toFixed(1)); b.setAttribute('fill', sp ? '#7f97ff' : '#3c4170'); });
        if (k === 0) { if (sp) { speaking = true; state = 'speaking'; } else state = li < 0 ? 'thinking' : t > tu.lines![tu.lines!.length - 1][1] ? 'waiting for you' : 'drawing'; }
      }
    });
    if (seg && t >= seg.gone && t < seg.gone + 3) state = 'speaking · screen changed';
    $('padState').textContent = state;
    this.bars.forEach((b, i) => { const h = speaking ? 6 + 10 * Math.abs(Math.sin(t * (8 + i * 2) + i)) : 6; b.setAttribute('height', h.toFixed(1)); b.setAttribute('y', (58 - h / 2).toFixed(1)); });
  }
}

// ---------- helpers
function clampRange(r: [number, number], n: number): [number, number] {
  const a = Math.max(0, Math.min(n - 1, r[0] | 0)), b = Math.max(a, Math.min(n - 1, r[1] | 0));
  return [a, b];
}
export function wordTimes(say: string, a: number, b: number): [string, number][] {
  const ws = say.split(' '), tot = ws.reduce((s, w) => s + w.length + 2, 0);
  let acc = 0;
  return ws.map(w => { const at = a + ((b - a - 0.3) * acc) / tot; acc += w.length + 2; return [w, at]; });
}
const norm = (s: string) => s.toLowerCase().replace(/[^\p{L}\p{N}]/gu, '');
function findWord(words: [string, number][], on: string): number | null {
  const n = norm(on.split(' ')[0]);
  const hit = words.find(([w]) => norm(w) === n) ?? words.find(([w]) => norm(w).includes(n));
  return hit ? hit[1] : null;
}
export function shortTitle(q: string) {
  const s = q.replace(/\s+/g, ' ').trim();
  const first = s.split(/(?<=[?.!])\s/)[0];
  return first.length <= 34 ? first : first.slice(0, 31).replace(/\s+\S*$/, '') + '…';
}
