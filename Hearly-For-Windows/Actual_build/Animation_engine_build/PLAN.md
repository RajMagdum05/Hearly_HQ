# Hearly animation engine: tools check and build plan (v2)

Written 2026-12-16. This is the original staged implementation plan. Renderer, validation, preview harness, and overlay implementation now exist. See [current status](../../Docs/DEVELOPMENT_STATUS.md) and the [module map](../MODULE_MAP.md) for present integration status.

Goal you set: the engine takes the model's answer (what to teach, what to draw, where) and draws it on the notepad and the real screen, as good, as similar and as fast as the 8 reference scenes in `Local/Hearly-Animation-Engine/Hearly-Scenes/`. Target: 95% or higher visual match.

## 1. What is already on your PC (checked today)

| Tool | Version found | Used for |
| --- | --- | --- |
| Node.js / npm | 24.18 / 11.14 | Building and testing the notepad engine |
| .NET SDK | 10.0.102 | The screen overlay and the Hearly app (already .NET 10 WPF) |
| Playwright | 1.66 | Screenshot comparison against the references |
| WebView2 runtime | 160.0 | Showing the notepad inside the Hearly app |
| Python | 3.14 | Only if we run the voice model as a small local service |

Nothing extra to install for stages 1 to 3, apart from npm packages and one NuGet package.

## 2. Libraries and repos checked, and what I picked

| Need | Options checked | Pick | Why |
| --- | --- | --- | --- |
| Hand-drawn lines and boxes | [Rough.js](https://github.com/rough-stuff/rough) (MIT, small, last npm release 2023), [perfect-freehand](https://github.com/steveruizok/perfect-freehand) (MIT, pressure strokes), the references' own `sketch()` code | **The references' own code, ported to TypeScript** | It is the code that drew the 8 scenes, so the lines wobble, boil and reveal exactly the same way. Rough.js draws a different style (looser, hatch fills) and perfect-freehand makes pen-pressure strokes; both would lower the match. They stay as backups only. |
| Handwriting font | Kalam, Caveat (both embedded in the scenes) | **Kalam + Caveat** | Same fonts as the references. Free under the SIL Open Font License. |
| Notepad drawing surface | SVG, Canvas, WPF | **SVG in a web page** | The references are SVG, so same output. SVG with a few hundred paths runs at 60 frames a second easily. |
| Notepad inside the app | WebView2, CefSharp, native WPF | **WebView2** (Microsoft, free, already installed) | Built into Windows, light, and shows the exact same page we test in the browser. Known issue: a short white flash on open, fixed by setting the background colour before first paint. |
| Live marks on the real screen | WebView2 full-screen transparent page, native WPF | **Native WPF window, built from Clicky's overlay (MIT)** | WebView2 can only be fully transparent or fully solid and is awkward with click-through and multi-monitor scaling. Clicky's window already does click-through, never steals focus, covers each monitor in real pixels. I port the ~80 lines of `sketch()` to C# so marks look the same as the notepad. |
| Voice with word timings | [kokoro-onnx](https://github.com/thewh1teagle/kokoro-onnx) (MIT code, Apache model; `create_timed()` gives word times since 0.6.0), [Kokoros](https://github.com/cybernagle/Kokoros) Rust CLI (`--timestamps`), kokoro-js in the browser (no word times), Windows built-in voice (System.Speech, gives word events, already used in the Sol playback test) | **Kokoro (local, word times) as main, Windows voice as instant fallback** | Word times let a box move exactly on "moved one place right". Kokoro is the voice the earlier plans named. I'll measure its speed on your CPU in Stage 2 before locking it. |
| Accuracy check | Playwright + [ssim.js](https://github.com/obartra/ssim) (MIT), pixelmatch | **Playwright + ssim.js** | Grabs frames from our engine and the reference at the same moments and scores them 0 to 1. |
| Unit tests | Vitest (JS), xUnit (C#) | **Vitest + the app's existing test setup** | Already used in `notepad-ui`. |

Not used: tldraw / Excalidraw (big editors, not animation players; tldraw's licence needs a paid key for production), GSAP / anime.js (they run their own timers; our drawing must follow the voice clock exactly).

## 3. How it works

1. **Model answer in.** Today's GPT-6 Sol format: beats, each with spoken segments and actions (`show`, `frame`, `move`, `highlight`, `connect`, `remove`, `mark`, plus a backup version if the screen target disappears). A translator turns these into engine moves. New moves the references need (ring, cross, tick, arrow, brace, staircase walk, option cards, side notes, speech box, stamp) are added to the model's list a few at a time.
2. **Check.** Every action must point at a real object; bad ones are dropped, and the spoken line still plays.
3. **Layout.** The model never gives coordinates. Code places rows, labels, equations, cards and diagrams on the page with the same spacing the references use (measured from their code: line height, cell size, margins).
4. **Timing.** Each line is spoken; word times say exactly when each move starts. The audio position is the only clock, so pause, replay, previous and next always show the right drawing.
5. **Drawing.** For every frame, the picture is a pure function of the clock: same time gives the same picture. Strokes wobble with the same seeds as the references, the pen tip rides each stroke, handwriting reveals left to right.
6. **Real screen.** Hearly's OCR gives the exact box of the target text. The blue arrow flies there on a curve with its label, and the ring or underline draws itself around the text. If the window or slide changes, the marks fade, "slide changed" shows, and the notepad finishes the line.

## 4. How we prove "same and as fast"

- **Look:** for each scene, the engine plays a script with the same content as the reference. Playwright grabs both every 0.25 s; SSIM score must average 95% or more on the notepad area, per scene.
- **Timing:** every move starts within 0.1 s of the reference.
- **Speed:** steady 60 frames a second with under 4 ms of drawing work per frame, measured in Chrome and inside WebView2. Time from the model's first line arriving to the first stroke appearing: under 0.3 s.
- **Model answers:** for real Sol output (content differs from the scripts), I check style rules instead of pixels: right fonts, colours, stroke look, layout spacing, no overlaps.

I'll report the real number for each scene, including any that fall short.

## 5. Build stages (all inside `Animation_engine_build/`)

| Stage | Builds | You check |
| --- | --- | --- |
| 1. Notepad look | Port of the sketch code and fonts, notepad shell (paper, header, ribbon, page dots, footer, caption bar), layout, moves for scenes 1 and 2, harness with play / scrub / prev / next, Playwright + SSIM scoring | Scenes 1 and 2 side by side with the references, with their scores |
| 2. All 8 scenes + voice | Remaining moves (cards, staircase walk, speech box, evidence box, quiz), Kokoro voice with word times, Windows voice fallback, pause / replay / prev / next | All 8 scored. Hear each move land on its word. |
| 3. Real screen | WPF overlay from Clicky: pointer flight with label, ring / box / underline from OCR boxes, multi-monitor and scaling, slide-changed handling. Optional: pointer traces the ring itself. | Point at real text in a live window, move it, change the slide mid-sentence, clicks still pass through. |
| 4. Real model | Translator for Sol's output, new moves added to the prompt, playback starts while the answer is still streaming | Ask real questions and watch notepad + screen together. |
| 5. Into Hearly | Notepad in WebView2 inside the app, overlay and voice wired to Alt+X | Full flow from the hotkey. |

I stop after each stage for your check.

## 6. Sources checked

[Rough.js](https://github.com/rough-stuff/rough) · [perfect-freehand](https://github.com/steveruizok/perfect-freehand) · [kokoro-onnx releases](https://github.com/thewh1teagle/kokoro-onnx/releases) · [Kokoros](https://github.com/cybernagle/Kokoros) · [kokoro-js](https://npmjs.com/package/kokoro-js) · [WebView2 DefaultBackgroundColor](https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2controller.defaultbackgroundcolor) · [WebView2 white flash issue](https://github.com/MicrosoftEdge/WebViewFeedback/issues/196) · [ssim.js](https://github.com/obartra/ssim)
