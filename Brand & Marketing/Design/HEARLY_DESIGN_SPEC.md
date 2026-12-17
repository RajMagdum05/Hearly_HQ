# Hearly visual identity and motion spec

Status: **Final v1, approved by the owner 2026-12-09.** Decisions are listed in §11. Build from this document; change it here first if the design changes.

Files in `docs/design/`:
- `HEARLY_DESIGN_SPEC.md`: this spec.
- `motion-preview.html`: open in Edge. A working mock of the dock, glass notepad, sketchbook, overlay marks, logo and tray, using the same spring values as this spec.
- `logo/hearly-app-icon.svg` (dimensional app icon), `logo/hearly-mark-light.svg` (flat mark, light ink for dark taskbars), `logo/hearly-mark-dark.svg` (flat mark, dark ink for light taskbars).

---

## Current placement override (approved 2026-12-10)

The founder chose a top-center floating capsule. This supersedes right-edge placement, vertical badge dimensions, fixed host and leftward expansion references below. Keep the Signal H and graphite/lime/amber identity. The compact capsule is 168 × 34 DIP; its 356 DIP-wide panel opens downward with an 8 DIP gap. Center within the primary work area with an 8 DIP top inset. Size the transparent host to visible content. Keep existing keyboard, capture, tray and motion preferences.

## 1. The idea

Hearly used to be "the thing that listens to meetings". It now **listens, watches, and teaches back**. The identity has to say three things at once:

1. **Quiet and trustworthy.** It sits on top of your work all day and records a window. It must feel calm, never flashy, and always honest about when it is capturing.
2. **Alive when you call it.** The moment you hold the hotkey it should feel like something wakes up and pays attention.
3. **A teacher, not a chatbot.** Answers arrive as a lesson: a notepad that draws, a voice, marks on your real screen.

Design principle in one line: **graphite at rest, light when it listens, ink when it teaches.**

Apple-style here means: one material, one accent, generous radius, physical (spring) motion, no gradients-for-the-sake-of-it, no glow except as a state signal. It does not mean copying Apple's Dynamic Island or macOS chrome; Hearly's right-edge dock stays an original shape and behaviour.

---

## 2. Logo

### What the old logo gets right
- The two tall bars with a shorter centre bar already read as an **H**. That accidental monogram is a real asset; most waveform logos are generic, this one has a letter in it.
- Lime on near-black is ownable on Windows. Almost nothing in the Windows tray or Start menu is lime.

### What holds it back now
- It says "audio only". Hearly now sees screens and teaches.
- 11 bars with heavy glow: it turns to mush at tray sizes (16 to 24 px) and the glow reads "gaming RGB", not premium.
- Neon lime at full saturation everywhere is loud for something that sits on screen all day.

**Decided 2026-12-09: A, Signal H, made premium.** (B and C are kept below for the record.)

**A. Signal H (chosen).** 5 bars. The two tall inner bars and the short centre bar form the H; the outer bars give it the waveform silhouette. The centre bar is the "voice": it pulses when Hearly listens and **stretches sideways into an underline when Hearly teaches** (the same underline the overlay draws on your screen).

**B. Wave-bar H (not chosen).** Two uprights with a hand-drawn wave crossbar. Blurs below 24 px.

**C. Lens (not chosen).** Ring with bars inside. Loses the H.

### Two tiers (how Apple does it)
| Tier | Where | Look |
|---|---|---|
| **App icon (dimensional)** | Start menu, installer, Store, website, notepad header at ≥ 48 px | Graphite tile with depth, lit bars, inner lime glow, light rim |
| **Flat mark** | Tray, dock, ≤ 32 px anywhere, favicon | Bars only, one colour, no tile effects |

### Construction (24 × 24 unit grid)
- **Tile:** radius 5.4 units (≈ 22.5%; superellipse n≈5 if your vector tool supports it). Fill: vertical gradient `#262C2A` → `#0B0E0D`.
- **Inner glow:** radial gradient centred at 50% / 62%, radius 50%, `#C5F04A` at 22% → 0%. Inside the tile only, never outside.
- **Rim light:** 0.4-unit stroke inset 0.2, vertical gradient white 22% (top) → 4% (35%) → 8% (bottom).
- **Bars** (centre x positions −8, −4, 0, 4, 8; fully rounded caps):

| Bar | Width | Height | Fill |
|---|---|---|---|
| Outer (×2) | 2.4 | 4.2 | Olive gradient `#7E9C2E` → `#55701A` (solid, not transparent) |
| Tall (×2) | 2.6 | 12.6 | Lime gradient `#E6FF86` → `#C5F04A` (50%) → `#9FCC2B` |
| Centre | 2.4 | 5.2 | Same lime gradient |

- **Specular cap** on the three lime bars: a pill 44% of bar width, 22% of bar height (max 2 units), 0.45 units below the bar top, white 55%.
- **Contact shadow:** each bar duplicated 0.45 units lower in black 38%, under the bar.
- **Icon drop shadow** (marketing/installer only): 0 18 30 black 55% at 220 px.
- **Flat mark:** same bar geometry, one colour (lime, `#F2F4F1` on dark taskbar, `#161917` on light), outer bars 45% opacity (60% below 20 px).
- **Wordmark lockup:** icon + "Hearly" in Segoe UI Variable Display Semibold, tracking −2%, cap height ≈ 0.55 × icon height, gap 0.27 × icon height.
- Clear space: one tall-bar width around the tile.
- Never: glow outside the tile, outlines on bars, rotating, lime bars directly on white (use the tile or the dark flat mark).

### Required asset set
| Asset | Sizes | Notes |
|---|---|---|
| App icon `.ico` | 16, 20, 24, 32, 40, 48, 64, 256 | Hand-hint 16/20/24 (snap bars to whole pixels) |
| Tray icon set | 16, 20, 24, 32 (100–200% DPI) | Separate states, see §8. Light and dark taskbar variants |
| MSIX / Store tiles | 44, 71, 150, 310 (+ scale variants) | Tile on graphite, not transparent |
| Wordmark | SVG | "Hearly" in Segoe UI Variable Display Semibold, tracking −1%, mark to the left at cap-height × 1.35 |

---

## 3. Colour

Dark-first. The dock is always dark (like hardware), the notepad follows the Windows theme.

### Core tokens
| Token | Dark | Light (notepad only) | Use |
|---|---|---|---|
| `bg.base` | `#0B0D0C` | `#F6F6F3` | Deepest ground |
| `surface.dock` | `#141716` @ 94% | n/a | Right-edge dock |
| `surface.raised` | `#1C201F` | `#FFFFFF` | Cards inside panel/notepad |
| `surface.hover` | `#242927` | `#EFEFEA` | Hover rows/buttons |
| `line.hairline` | `rgba(255,255,255,.08)` | `rgba(0,0,0,.08)` | Dividers, 1 px |
| `line.highlight` | `rgba(255,255,255,.10)` | n/a | Top inner edge of dock (the "glass lip") |
| `text.primary` | `#F2F4F1` | `#161917` | |
| `text.secondary` | `#A6ADA8` | `#5B625D` | |
| `text.tertiary` | `#6E756F` | `#8C928D` | Hints, timestamps |
| `accent` (Hearly Lime) | `#C5F04A` | `#5E7A0A` (olive, for contrast on white) | Listening, active, primary button |
| `accent.soft` | `rgba(197,240,74,.14)` | `rgba(94,122,10,.12)` | Accent backgrounds |
| `accent.onAccent` | `#10140A` | `#FFFFFF` | Text on lime |
| `capture` (privacy amber) | `#FFB23E` | `#B26A00` | **Only** for "session is recording" |
| `danger` | `#FF6A5C` | `#C9372C` | Errors, hotkey unavailable |

Rules
- Lime is a **state colour**, not decoration. At rest the dock shows lime only in the 6 px logo bars. Lime fills appear when Hearly is listening, speaking or highlighting.
- Amber is reserved for capture. Users must learn "amber dot = Hearly is recording a window" and never see amber for anything else. (This mirrors the OS mic/camera indicator convention, in a colour nothing else on the screen uses.)
- Glow (`0 0 12px accent @ 35%`) is allowed only while listening.
- Contrast: lime on raised graphite ≈ 12:1, text.secondary on raised = 7.1:1. Do not put lime text on white.

### Overlay ink (marks drawn on the user's real screen)
The overlay sits on unknown content, so marks use a **halo**: lime stroke 3 px, with a 5 px `#0B0D0C` @ 55% stroke underneath. Readable on white docs, dark IDEs and video.

**Decided:** refined lime `#C5F04A`, no glow at rest.

---

## 4. Type

All system fonts on Windows 11, so zero install cost and native rendering.

| Role | Font | Size / line | Weight |
|---|---|---|---|
| Dock label | Segoe UI Variable Text | 13 / 16 | Semibold 600 |
| Dock status | Segoe UI Variable Text | 12 / 16 | Regular |
| Panel headings | Segoe UI Variable Display | 15 / 20 | Semibold |
| Notepad lesson title | Segoe UI Variable Display | 22 / 28 | Semibold, tracking −0.5% |
| Notepad body | Segoe UI Variable Text | 15 / 23 | Regular |
| Notepad caption / source refs | Segoe UI Variable Small | 12 / 16 | Regular, `text.tertiary` |
| Code | Cascadia Code (bundle the OFL font in the notepad) | 13 / 20 | Regular, ligatures off |
| Diagram labels (Rough.js) | Segoe UI Variable Text | 13 | Medium 500 |

- WPF: `FontFamily="Segoe UI Variable Text, Segoe UI"`. Variable optical sizes need the family name per role (Display/Text/Small).
- CSS in WebView2: `font-family: "Segoe UI Variable Text", "Segoe UI", system-ui, sans-serif;`.
- Do not use a handwriting font for labels. The hand-drawn feel comes from Rough.js strokes; text stays crisp. That contrast is what reads premium.
- Numbers in timestamps: `font-variant-numeric: tabular-nums`.

---

## 5. Shape, depth and materials

### Radius scale
4 (chips) · 8 (buttons, inputs) · 12 (cards) · 15 (dock badge = full pill at 30 px wide) · 18 (dock expanded) · 24 (listening pill) · 8 (notepad window, DWM default on Win11).

### Spacing
4-pt grid: 4, 8, 12, 16, 20, 24, 32.

### Elevation
| Level | Use | Shadow |
|---|---|---|
| e1 | cards inside surfaces | none, hairline only |
| e2 | dock | `0 8 24 rgba(0,0,0,.35)` + `0 1 2 rgba(0,0,0,.4)` |
| e3 | notepad | DWM native window shadow |

### Materials (the Windows equivalent of Apple's vibrancy)
Constraint found in the code: the dock window uses `AllowsTransparency="True"` (layered window). Windows' real Mica/Acrylic backdrops do **not** apply to layered windows, and WebView2 also does not render inside them. So:

| Surface | Material | How |
|---|---|---|
| **Dock (panel)** | **Smoked glass, self-drawn.** `surface.dock` @ 94%, 1 px `line.highlight` on the top inner edge, 1 px `rgba(0,0,0,.6)` outer stroke, e2 shadow. No blur. | Plain WPF brushes. Reliable, any shape, cheap. |
| **Notepad** | **Real Acrylic glass** (`DWMSBT_TRANSIENTWINDOW`) with Hearly tint, rim and live specular on top; Mica Alt as fallback | Normal (non-layered) WPF window. Full recipe in §6.2. |
| **Overlay** | None. Ink only. | Transparent layered, click-through window (as planned). |
| Settings / onboarding (later) | Mica | Same as notepad. |

Why not fake real blur on the dock: the only route is the undocumented `SetWindowCompositionAttribute` accent API, which is flaky across builds and forces square corners. Not worth it; a dense smoked surface looks better over busy screens anyway.

**Decided:** smoked glass as above.

---

## 6. Surfaces and states

### 6.1 The dock (right-edge panel)

Per the current context doc and `MainWindow.xaml`: the panel is a small Hearly tab at the vertical middle of the right screen edge. Hover expands it to the left while the badge stays anchored; holding Alt+X expands it and shows listening. The spec keeps that behaviour and makes it physical. All sizes grow **leftwards**; the right edge never moves.

| State | Size (DIP, w × h) | Content |
|---|---|---|
| Hidden | n/a | Tray only |
| **Rest** | 30 × 58, radius 15 (full pill) | Flat mark (16 px) above a status dot |
| **Rest + capturing** | 30 × 74 | Mark · amber dot · a fainter amber dot (reads as "recording") |
| **Expanded** (hover) | 356 × content (~250), radius 18 | Header "Hearly · Ready" (or amber dot + `12:04`), Session card, Ask card, settings link |
| **Listening** (hotkey held) | 250 × 48, radius 24 | Live mic meter (7 bars) + "Listening…" |
| **Thinking** | 176 × 40, radius 20 | Mark with quiet outer bars + shimmering "Thinking" |
| **Teaching** | 30 × 74, radius 15 | Back to a badge: mark whose underline animates with the voice + lime dot. The notepad carries the lesson, so the dock gets out of its way |
| **Error** | 270 × 40 | Danger dot + one-line reason, shake once |

- Position: right edge of the work area, 4 DIP inset (as in code), vertically centred. The expanded and listening shapes centre on the badge's vertical midpoint.
- The notepad opens to the **left of the dock** with a 16 DIP gap, vertically centred on it, clamped to the work area.
- Transform origin for pops and scales is the right-centre point, so the dock feels attached to the edge.

**Window structure (implementation note for the shell):** keep the host window a fixed size (e.g. 380 × 420 DIP) anchored to the right edge, transparent, and animate an inner `Border` (the dock) instead of resizing the window. Fully transparent pixels of a layered window are click-through, so the unused area does not block clicks. Resizing a layered window every frame causes jank and the jump when `PlaceAtRight()` re-anchors it.

### 6.2 Notepad (glass)
Researched against Apple Liquid Glass (macOS 26), Apple Notes, Raycast, Arc, Craft and Windows 11 materials. What Hearly takes from each:

| Reference | Why it feels premium | Hearly takes |
|---|---|---|
| Apple Liquid Glass | Glass is a layer above content; rim catches light that moves; capsule controls morph | Glass for chrome and player only; text sits on a denser tint so it stays readable |
| Apple Notes / Freeform | Type and spacing do the work, almost no chrome | 24 px title, 15/24 body, one column, no boxes around prose |
| Raycast | Native blur, < 50 ms to show, quiet hairlines | Show the window instantly, stream the lesson in |
| Arc (Little Arc) | Floating window that feels summoned, playful springs | Springs open from the dock |
| Craft | Document-grade code blocks and cards | One inset "well" for code and diagrams (glass-in-glass) |
| Windows Acrylic / Mica | Native, fast, theme-aware | **Acrylic** for real see-through blur; Mica is opaque, so it is not glass |

**Material recipe**
1. **Backdrop:** system Acrylic, `DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE (38), DWMSBT_TRANSIENTWINDOW (3))`. Window is non-layered, `WindowChrome` with `CaptionHeight=0`, `GlassFrameThickness=-1`, WPF `Background=Transparent`, WebView2 `DefaultBackgroundColor=Transparent`. Corners: DWM round (8 px; Windows fixes this radius when the backdrop is on). Prototype this first: confirm WebView2 composes over the backdrop on Win11 22H2+; if not, fall back to Mica Alt.
2. **Tint (drawn in CSS on top of the blur):** dark `linear-gradient(180deg, rgba(24,27,26,.58), rgba(16,18,18,.66))`; light `rgba(252,252,250,.62)` → `rgba(244,245,242,.72)`.
3. **Rim:** `inset 0 1px 0 rgba(255,255,255,.16)` (light: `.9`) + `inset 0 0 0 1px rgba(255,255,255,.05)` (light: `rgba(0,0,0,.06)`).
4. **Live specular:** a 1 px border-only radial highlight (260 px, white 55% → 0) that follows the pointer while it is over the notepad. Off under reduced motion and when the window is inactive.
5. **Grain:** fractal noise at 3.5% opacity, so large tinted areas never band.
6. **Wells (code, diagrams):** `rgba(0,0,0,.26)` dark / `rgba(20,24,22,.06)` light, radius 10, hairline inset.

**Layout (560 × 680 DIP default, min 420 × 520)**
- Top row (20 px side padding): 18 px icon · "Lesson · step 2 of 3" · control capsule (copy, pin, close) with 32 px round buttons.
- Title: 24/29 Display Semibold, balance-wrapped. Source chip under it: app colour square · "From VS Code · sliding_window.py · just now".
- Body: scrolls between header and dock with 14 px soft fade masks at top and bottom edges.
- **Karaoke reading:** the current beat's words go from `text.secondary` to `text.primary` as they are spoken (word timings from the TTS clip); past beats drop to 50% opacity; future beats are hidden until their audio starts.
- Code well: filename + line range caption, lines highlighted with a lime-soft band that wipes in.
- **Dock** (floats 12 px from edges, glass-on-glass capsules):
  - Player: lime play/pause (36 px), previous/next step, **waveform scrubber** (bars coloured lime up to the playhead), `0:15 / 0:38` tabular, speed `1×`.
  - Follow-up input: "Ask a follow-up…", mic button (hold to talk).
- Light theme swaps lime for olive `#5E7A0A` on accents for contrast.

**Interaction**
- Space = play/pause, ← → = step, Esc = close, Ctrl+C on selection copies, pin keeps it above other windows.
- Drag anywhere on the header to move; position is remembered per monitor.

### 6.2b Teaching mode: the sketchbook
For code, maths and "how does this work" answers, the notepad body becomes a sheet of paper and Hearly draws by hand in sync with its voice. Reading mode (glass, §6.2) stays for summaries and text answers. The lesson JSON picks the mode per lesson.

This is the same kind of hand-drawn teaching as HeyClicky's notepad (the owner's reference), done in Hearly's own paper, ink, type and colours, as the architecture doc requires ("match the functional teaching interaction … rather than reproducing its proprietary interface").

**Paper**
| | Day paper | Night paper |
|---|---|---|
| Ground | `#FBFAF6` | `#151918` |
| Dot grid (not squares) | 1 px dots, 18 px pitch, `rgba(30,34,32,.13)` | `rgba(255,255,255,.09)` |
| Ink | `#23272A` | `#E9ECE8` |
| Window / "the answer" | olive `#4F7A10` | lime `#C5F04A` |
| Highlighter (Hearly's signature) | lime `rgba(197,240,74,.55)` | lime `rgba(197,240,74,.26)` |
| Leaving / minus | coral `#E5534B` | `#FF7A6E` |
| Entering / plus | blue `#2F6FEB` | `#77AEFF` |
| Notes, sources | `#6B716D` | `#9AA29C` |
Paper follows the Windows theme by default; the user can pin either.

**Strokes:** Rough.js, `roughness 1.2`, `bowing 1`, two passes (second pass 70% width), stroke 1.6 for grid boxes, 2.2 for arrows, 3 for the window, 2.6 for circles. Seeds are fixed per object ID so a replay draws the same lines.

**Handwriting:** Kalam (Google Fonts, OFL, bundle it). Title 34 Bold, equations 24, digits in boxes 20, labels 18–20, source notes 13. Code stays monospace-ish handwriting at 17 only inside the taped snippet; long code goes in the reading-mode well.

**Hearly touches (what makes it ours)**
1. **Lime highlighter** swipes behind the key word or code fragment (16 px wide, rounded, drawn left to right in 420–700 ms, `ease.out`).
2. **Pen dot:** a 9 px lime dot with dark halo rides the tip of whatever is being drawn. It is the same dot as the on-screen pointer, so screen and paper feel like one pen.
3. **Taped evidence:** the real code line or screenshot crop from the capture, taped onto the paper, with a source line ("from VS Code · line 5 · 10:42"). Teaching is tied to what Hearly actually saw or heard.
4. **Circle the answer:** the result gets a hand-drawn circle in the window colour and a one-word label ("best", "O(n)").
5. **Caption line** above the player shows the sentence being spoken, with the small Hearly mark.

**Animation**
- Boxes: 260 ms each, staggered 60–90 ms left to right; digits write in 120 ms after their box.
- Text writes on with a left-to-right reveal at ≈ 55 ms per character (clip width), never faster than 120 ms total.
- Arrows: shaft then head in one stroke, 380–420 ms, `ease.inOut`; their label writes immediately after.
- Window rectangles: 420–520 ms, starting from the top-left corner (where the pen dot is).
- Every drawing action is a beat in the lesson JSON with a start time on the narration clip; drawing never runs ahead of the voice by more than 150 ms.
- Replay redraws from the same seeds; scrubbing jumps to the end state of the chosen beat (no re-animation of earlier beats).
- Reduced motion: each beat's drawings appear whole with a 120 ms fade.

**Layout:** paper is inset 12 px inside the glass frame, radius 6. Drawing coordinates use a fixed 560 × 600 canvas scaled to fit (`xMidYMin meet`), so the model places things on a stable grid. Content that does not fit scrolls the paper down like turning a page.

**Lesson JSON hooks (for the Hearly.Lesson team):** `mode: "sketch" | "read"`, and sketch actions `box`, `row`, `window`, `arrow{from,to,color:"out"|"in"|"ink"}`, `write{text,size,color}`, `highlight{target}`, `circle{target,label}`, `tape{sourceRef}`, each with `id`, `beat`, `seed`.

### 6.3 Overlay
- Marks: underline, box, circle, arrow, pointer. Lime with halo (§3).
- A small floating "Clear marks" chip appears at the bottom-right of the marked region while marks are visible (the only interactive part; overlay is otherwise click-through).

---

## 7. Motion

### 7.1 Tokens
Springs (mass 1). Same numbers in WPF and React.

| Token | stiffness | damping | ζ (damping ratio) | ~settle | Use |
|---|---|---|---|---|---|
| `spring.snappy` | 520 | 38 | 0.83 | 0.36 s | Press feedback, collapse, pointer arrival |
| `spring.smooth` | 300 | 30 | 0.87 | 0.46 s | Dock morphs, expand |
| `spring.gentle` | 170 | 26 | 1.00 | 0.55 s | Notepad content, large moves |
| `spring.bouncy` | 400 | 22 | 0.55 | 0.6 s | Only the hotkey "wake" pop (one per press) |

Curves (for opacity and things that must not overshoot):
| Token | cubic-bezier | WPF KeySpline | Duration |
|---|---|---|---|
| `ease.out` | 0.22, 1, 0.36, 1 | `0.22,1 0.36,1` | 180–240 ms |
| `ease.in` (exits) | 0.4, 0, 1, 1 | `0.4,0 1,1` | 100–160 ms |
| `ease.inOut` (strokes) | 0.65, 0, 0.35, 1 | `0.65,0 0.35,1` | per beat |

Rules
- Animate only position, scale, opacity, and the dock's own width/height/radius. Never animate the host window size.
- **Exits are faster than entrances** (roughly 60%).
- Content fades follow the shape: shape starts at t=0, content in at +60 ms; on the way out content leaves first (100 ms), shape follows.
- Interruptible: every spring retargets from its current value and velocity. Never queue animations.
- **Reduced motion**: when Windows "Animation effects" is off (`SystemParameters.ClientAreaAnimation == false`, and `prefers-reduced-motion` in WebView2), replace springs with 120 ms `ease.out` opacity crossfades, no scale, no shake. Overlay strokes appear whole and fade in over 120 ms.

### 7.2 Dock choreography
| Transition | Shape | Content | Notes |
|---|---|---|---|
| **Show** (launch / tray "Show") | from 30 × 30 circle 14 DIP off the right edge, scale .92, opacity 0 → rest badge; `spring.smooth` | mark fades in at +80 ms, 200 ms `ease.out` | Feels like it slides in from the edge |
| **Hide** (Esc / tray "Hide") | to 30 × 30, 10 DIP towards the edge, scale .96, opacity 0; 160 ms `ease.in` | content out first, 80 ms | |
| **Expand** (hover, after 120 ms dwell to avoid accidental opens) | width/height/radius → expanded; `spring.smooth` | children fade + rise 6 px, 200 ms `ease.out`, stagger 30 ms, start +60 ms | |
| **Collapse** (pointer leaves, 300 ms delay as today) | → rest; `spring.snappy` | content out 100 ms `ease.in` first | |
| **Hotkey down → Listening** | pop: scale 1 → 1.04 → 1 (`spring.bouncy`), shape → listening (`spring.smooth`) | glow on (120 ms), mark bars become live meter | Starts within 1 frame of key-down. Optional earcon: soft 40 ms tick at −24 LUFS |
| **Mic level** | each bar height = level per band; attack 40 ms, release 160 ms (one-pole smoothing) | | 7 bars, min height 4 px so it never looks dead |
| **Release → Thinking** | bars collapse to 3 dots (`spring.snappy`), shape → thinking (`spring.smooth`) | shimmer: 1.2 s loop, linear, a 40% wide highlight sweeping the label | Glow off |
| **Thinking → Teaching** | shape → teaching badge (`spring.smooth`) | mark's underline animates with the narration | Notepad opens to the left at the same moment (§7.3) |
| **Cancel** (Esc while held, or empty audio) | bars drop to min (150 ms), → rest (`spring.snappy`) | | |
| **Error / hotkey unavailable** | horizontal shake ±4 px, 3 cycles, 320 ms, then hold error state 3 s | danger dot | No shake under reduced motion |
| **Capture started** | rest → rest+capturing (`spring.smooth`) | amber dot scales in from 0 (`spring.snappy`) and pulses **once** (ring 1 → 2.2×, 600 ms) | Never pulses continuously |

### 7.3 Notepad
The notepad is a real window (needed for the Acrylic backdrop + WebView2), so the window frame uses the DWM's native open/close animation, and **all premium motion lives in the React content**.

| Transition | Spec |
|---|---|
| **Open** | Window: show with content opacity 0 (glass visible immediately, DWM's native fade). React: card content rises 12 px → 0, scale .98 → 1, opacity 0 → 1, `spring.gentle`. Title first, then source chip +40 ms, then first lesson beat +120 ms. |
| **Lesson beat** | Each beat's display block enters with opacity + rise 8 px, `ease.out` 220 ms, aligned to the start of its audio clip (measured playback time, not wall clock). |
| **Diagram strokes** | Rough.js paths reveal via `stroke-dashoffset` from length → 0, duration = beat-defined, default 500 ms, `ease.inOut`. Labels fade in when their stroke reaches 70%. |
| **Code highlight** | Highlight band (accent.soft) wipes left → right, 280 ms `ease.out`; previous highlight fades to 0 in 160 ms. |
| **Step change** (◀ ▶) | outgoing content x 0 → −16 px, opacity → 0 (140 ms `ease.in`); incoming x 16 → 0 (`spring.smooth`). |
| **Close** | React content fades 120 ms `ease.in`, then window hides (native). |
| **Progress bar** | Width follows audio position, linear, no spring. |

### 7.4 Overlay marks
| Mark | Draw | Hold | Out |
|---|---|---|---|
| Underline | left → right, 380 ms `ease.inOut` | until beat ends + 1.5 s | opacity → 0, 400 ms `ease.in` |
| Box | path traced clockwise from top-left, 600 ms | same | same |
| Circle | slightly overshooting hand-drawn ellipse (start/end overlap 8°), 650 ms | same | same |
| Arrow | shaft 320 ms `ease.inOut`, then head pops scale .6 → 1 (`spring.snappy`) | same | same |
| Pointer | 10 px lime dot + halo, travels with `spring.smooth`; on arrival a ring pulses once (1 → 2.2×, 600 ms, opacity .5 → 0) | while referenced | 200 ms fade |
| **Stale target** (scroll, move, window change) | | | immediate 120 ms fade, no exit animation |
| **Clear all** | | | 200 ms fade, all at once |

Drawing in WPF: `Path` with `StrokeDashArray = {L/T, L/T}` and animate `StrokeDashOffset` from `L/T` to 0, where L is the geometry length (`PathGeometry.GetFlattenedPathGeometry()` + sum of segment lengths) and T is `StrokeThickness` (WPF dash units are multiples of thickness). Draw the halo path with the same animation.

### 7.5 Implementation notes

**React (notepad):** Motion for React, already in the stack.
```ts
export const springs = {
  snappy: { type: "spring", stiffness: 520, damping: 38, mass: 1 },
  smooth: { type: "spring", stiffness: 300, damping: 30, mass: 1 },
  gentle: { type: "spring", stiffness: 170, damping: 26, mass: 1 },
  bouncy: { type: "spring", stiffness: 400, damping: 22, mass: 1 },
} as const;
export const ease = {
  out: [0.22, 1, 0.36, 1], in: [0.4, 0, 1, 1], inOut: [0.65, 0, 0.35, 1],
} as const;
// Respect reduced motion: wrap the app in <MotionConfig reducedMotion="user">
```

**WPF (dock, overlay):** WPF has no spring easing. Two tools:

1. `SpringEase` for Storyboards (fixed-duration, analytic). Set the animation `Duration` to the token's settle time.
```csharp
public sealed class SpringEase : EasingFunctionBase
{
    public double Stiffness { get; set; } = 300;
    public double Damping { get; set; } = 30;
    public double Mass { get; set; } = 1;
    public double DurationSeconds { get; set; } = 0.46;

    protected override double EaseInCore(double t)
    {
        double w0 = Math.Sqrt(Stiffness / Mass);
        double zeta = Damping / (2 * Math.Sqrt(Stiffness * Mass));
        double tau = t * DurationSeconds;
        if (t >= 1) return 1;
        if (zeta < 1)
        {
            double wd = w0 * Math.Sqrt(1 - zeta * zeta);
            return 1 - Math.Exp(-zeta * w0 * tau) *
                   (Math.Cos(wd * tau) + zeta * w0 / wd * Math.Sin(wd * tau));
        }
        return 1 - Math.Exp(-w0 * tau) * (1 + w0 * tau); // critically damped
    }
    protected override Freezable CreateInstanceCore() => new SpringEase();
}
// Use with EasingMode="EaseIn" (EaseInCore is used as-is).
```

2. `Spring` driver for interruptible morphs (dock size, pointer). Step it on `CompositionTarget.Rendering`; retarget by changing `Target` and keep `Velocity`.
```csharp
public sealed class Spring
{
    public double Stiffness = 300, Damping = 30, Mass = 1;
    public double Value, Velocity, Target;
    public bool Step(double dt) // seconds; returns true when settled
    {
        const double h = 1.0 / 240;            // fixed sub-step for stability
        dt = Math.Min(dt, 0.064);              // clamp after stalls
        while (dt > 0)
        {
            double s = Math.Min(h, dt);
            double f = -Stiffness * (Value - Target) - Damping * Velocity;
            Velocity += f / Mass * s; Value += Velocity * s; dt -= s;
        }
        return Math.Abs(Value - Target) < 0.1 && Math.Abs(Velocity) < 0.1; // px
    }
}
```

Performance on the layered dock: keep the host window small (≤ 480 × 420), use `RenderOptions.BitmapScalingMode="HighQuality"` only on the mark, avoid `DropShadowEffect` per element (draw the shadow once on the dock border, or use a pre-blurred 9-slice image). Unhook `CompositionTarget.Rendering` when all springs are settled so idle CPU is zero.

---

## 8. Tray icon states
16/20/24/32 px, with light-taskbar and dark-taskbar variants (watch `HKCU\...\Themes\Personalize\SystemUsesLightTheme`).

| State | Icon | Tooltip |
|---|---|---|
| Idle | Mark, monochrome (white on dark taskbar, near-black on light) | "Hearly — ready (Alt+X to ask)" |
| Capturing | Mark monochrome + 5 px **amber** dot bottom-right | "Hearly — recording Zoom (12 min)" |
| Listening | Mark in **lime** | "Hearly — listening" |
| Thinking | Mark monochrome, outer bars at 30% | "Hearly — thinking" |
| Teaching | Mark in lime, centre bar replaced by underline | "Hearly — explaining" |
| Error | Mark monochrome + **danger** dot | "Hearly — microphone unavailable" |
| Paused / offline | Mark at 50% opacity | "Hearly — paused" |

No animated tray icons (they draw the eye all day). State changes swap the icon once.

Tray menu order: Show/Hide Hearly · Start session… / Stop session · Ask (Alt+X) · Settings · Quit.

---

## 9. Hotkey interaction states
**Hold Alt+X to talk** (as in the code and the context/architecture docs).

| Phase | Trigger | Dock | Sound (optional) |
|---|---|---|---|
| Armed | key down | wake pop + Listening within 16 ms | soft tick up |
| Listening | held | live meter | |
| Too short | released < 250 ms with no speech | cancel animation, hint "Hold to talk, or type" for 2 s | |
| Submitted | released with speech | → Thinking | soft tick down |
| Cancelled | Esc while held | cancel animation | none |
| Unavailable | registration failed | Error state with reason, once at startup | none |
| Busy | key down while teaching | interrupts: notepad audio ducks 200 ms, current beat pauses, → Listening | |

---

## 10. Voice and copy tone (micro-copy)
Short, calm, present tense. "Listening…", "Thinking", "Explaining", "Recording Zoom · 12:04", "Hold Alt+X to ask". No exclamation marks, no "Oops".

---

## 11. Decisions (final, 2026-12-09)
1. Logo: **A, Signal H**, premium two-tier version (§2).
2. Accent: **refined lime `#C5F04A`** as a state colour; amber only for recording.
3. Dock material: **smoked glass**, self-drawn (no real blur on the layered dock).
4. Notepad: **glass reading mode** (§6.2) + **sketchbook teaching mode** (§6.2b), real Acrylic backdrop.
5. Hotkey: **hold Alt+X**, as in the code and the context/architecture docs.
6. Panel placement: **right-edge dock**, as in the current context doc and code.

Implementation follow-ups (not decisions):
- Dock host window: fixed-size window with an inner animated border (§6.1). App code was not changed by this spec.
- Prototype the notepad's Acrylic backdrop with WebView2 on day 1 of notepad work; Mica Alt is the fallback.
- Hand-hint the 16/20/24 px icons in a vector tool before shipping.
