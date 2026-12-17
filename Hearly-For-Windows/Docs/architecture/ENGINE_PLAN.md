# Hearly Explanation and Animation Engine: Plan to Understand, Research, Build

Current implementation and verification are tracked in [development status](../DEVELOPMENT_STATUS.md). This document retains its original design and planning context.


Written 2026-12-12. Scope: **only** the engine that turns "explain this" into spoken words plus drawing on screen. Nothing else in Hearly gets built from this plan (root CLAUDE.md: build only what is asked).

---

## 0. The whole thing in one picture

When a user asks Hearly to explain something, seven things happen in order:

```
 1. Gather context      ->  what is on screen, what was said, what the user asked
 2. Find positions      ->  exact pixel boxes of words/lines on the screen   (Track 3)
 3. LLM writes lesson   ->  the spoken words (Track 1) + animation script (Track 4), as one JSON
 4. Check the lesson    ->  a validator rejects anything broken or made up    (Track 4)
 5. Make the voice      ->  TTS turns each sentence into audio, we measure it (Track 2)
 6. Play                ->  the orchestrator starts audio; the animation engine
                            draws whatever the audio clock says is due       (Tracks 5, 6)
 7. User can pause / replay / skip, and everything stays in step             (Track 6)
```

The single most important rule in the whole engine:

> **The audio clock is the boss.** The drawing never runs on its own timer. Every frame, the renderer asks "how many milliseconds of narration have played?" and draws exactly what should be visible at that moment. Pause the audio and the drawing pauses. Seek the audio and the drawing jumps.

The second most important rule:

> **The LLM never invents pixel positions.** It picks *which* thing to point at (by an ID we give it). Our own code knows *where* that thing is.

### Small glossary (read once)

| Word | Plain meaning |
|---|---|
| LLM | The text AI (here: Groq GPT-OSS 120B) that writes the lesson. |
| Vision model | An AI that looks at a screenshot and describes it (here: Gemini Flash). |
| TTS | Text-to-speech. Turns written sentences into a voice audio file (Chatterbox as primary, Kokoro as the fallback, both running on the PC). |
| OCR | Optical character recognition. Reads text off an image and tells you where each word is. |
| UI Automation (UIA) | A Windows feature that lets a program ask other apps "what text/buttons do you have, and where?" without reading pixels. |
| DPI / scaling | Windows "125%" or "150%" display zoom. It makes 1 logical pixel ≠ 1 real pixel, which is the #1 cause of boxes landing in the wrong place. |
| Schema | A strict description of what a JSON file is allowed to contain. |
| Validator | Code that checks a JSON file against the schema and against common sense, and rejects bad ones. |
| Beat / step | One small chunk of the lesson: one or two sentences plus the drawing that goes with them. |
| Timeline | The list of "at time T, do drawing action A" after real audio lengths are known. |
| Orchestrator | The conductor: calls the LLM, TTS, finder and renderer in the right order and keeps them in sync. |
| Overlay | A transparent window on top of everything that we draw on. "Click-through" means mouse clicks pass through it to the app below. |
| Forced alignment | Given an audio file and its exact text, work out when each word was spoken. |

---

## 1. What already exists (reuse, do not rebuild)

| Thing | Where | What it gives us |
|---|---|---|
| Lesson schema v1 | `Hearly-For-Windows/Actual_build/Hearly-Shared/notepad-ui/src/lesson/schema.ts`, `validate.ts`, `fixtures/sliding-window.sketch.json` | A working draft of the lesson JSON: steps with `say` (spoken text), `durationMs`, and actions (`box`, `row`, `window`, `arrow`, `write`, `highlight`, `circle`, `tape`, plus read-mode `code`, `highlight_lines`, `bullets`, `draw_array`, `highlight_range`). Has limits and a Rough.js `seed` per object so replays look identical. **This is the starting point for Track 4.** |
| Engine design | `Hearly_Narrated_Drawing_Implementation_Guide.md` §6, §7, §12 | Already designs: OCR target catalog with IDs, DPI coordinate mapping, closed list of drawing primitives, per-sentence TTS, audio-clock playback loop, deterministic "reducer". **This plan turns that into an order of work.** |
| Clicky-Reference | `Clicky-Reference/src/Clicky/` (`CompanionManager.cs` ~line 388, `Ui/`, `Tts/`, `Capture/`) | How Clicky does pointing: the LLM puts `[POINT:x,y:label]` at the end of its answer and a cursor flies on a curved (bezier) path to that point. Useful for the overlay window and the "fly to a spot" motion. Its weakness: the LLM guesses pixels. We replace that with IDs. |
| ClickyMotion.cs | `Hearly-For-Windows/Actual_build/windows/src/Hearly.App/ClickyMotion.cs` | Only the 7-bar voice waveform animation driven by real audio peaks. Small, but proves "drive visuals from real audio", which is the same idea as Track 6. |
| Recordings | `R:\New Hearly\Hearly-For-Windows\Local\Recordings\explanation_hearly_e.g1.mp4` (+ meeting recordings, `Audio/*.wav` in 4 languages) | Raw material for Track 7 and for TTS tests. |

---

## 2. The seven tracks

Each track has the same four parts: **Learn** (what you must understand), **Research / record** (what to look up or write down), **First experiment** (small, about an evening), **Done when** (how you know the track is finished).

### Track 1. What the LLM needs to write the spoken words

**Learn**
- An LLM only knows what you put in the prompt. It cannot "see" the screen unless we pass it a description and a list of what is there.
- The words must be written **for the ear**: short sentences, no symbols that TTS reads badly ("i++", "→", "e.g."), numbers written the way they should be said.
- Grounding: every claim should come from what is actually on the screen or in the transcript. Anything invented must be labelled as an example.

**The input bundle the LLM gets (draft, refine in the experiment)**
1. The user's question (exact words).
2. Vision summary from Gemini Flash: what app, what is visible, in plain text. Marked as "uncertain description".
3. **Target catalog** from Track 3: a list like `t12: "sliding window" (line 2)`. IDs only, no pixels needed.
4. Recent transcript snippets (if a meeting/video is playing), each with an ID.
5. Current scene: what is already drawn (so it can say "now move the box right" instead of starting over).
6. Rules: language and tone, max sentences per step, max steps, "say I don't know if unsure", spoken-word rules above.
7. The schema of what to return (Track 4).

**Research / record**
- Write 10 real questions you'd ask Hearly, each with a screenshot. These become your test set for every track.
- For each, write by hand what a great 3 to 6 sentence answer sounds like. This is your "gold" answer to compare against.
- Note what info you needed to write it. That list *is* the input bundle.
- Check Groq's limits for GPT-OSS 120B (context size, speed, structured-output support).

**First experiment**
Take 3 of your 10 cases. By hand, write the input bundle as plain text (no OCR yet, type the catalog yourself). Send it to Groq GPT-OSS 120B and ask only for spoken sentences. Read them out loud. Note what was wrong (too long, read symbols, made things up, missed the point).

**Done when** you have a fixed prompt template and an input-bundle format that gives good spoken text on at least 8 of your 10 cases, and you have written down the rules that fixed the bad ones.

---

### Track 2. What goes to TTS and how speech timing lines up with drawing

**Learn**
- Send TTS **one step's `say` text at a time**, not the whole lesson. Each step becomes its own audio clip, and we measure its real length. That real length, not the LLM's guess (`durationMs`), decides timing.
- Two levels of timing precision:
  - **Step level** (easy, reliable): drawing for step 3 starts when step 3's audio starts. Good enough for a first version.
  - **Word level** (harder): "draw the circle exactly when the word *window* is spoken". Needs word timestamps.
- Ways to get word timestamps: (a) the TTS engine reports them itself (Kokoro's pipeline produces per-word start/end times for English; check this for your setup); (b) run a speech-to-text with word times on the generated audio (e.g. faster-whisper with word timestamps) and match words to the script; (c) a forced aligner. Chatterbox does not give timestamps as far as we know, so it would need (b) or (c).
- Anchors: in the animation script, an action can say `"at": "word:window"` or `"at": 0.4` (40% into the step). The orchestrator converts that into milliseconds once audio exists.

**Research / record**
- For Kokoro and Chatterbox on your PC, record: time to first audio, time to produce 1 sentence, voice quality, Hindi/Hinglish support, whether word timestamps are available.
- Measure: if we make audio sentence-by-sentence while playing, does the next clip finish before the current one ends? (If yes, we can start speaking early instead of waiting for the full lesson.)

**First experiment**
Take one 4-step lesson from the existing fixture `sliding-window.sketch.json`. Generate a clip for each `say` with Kokoro. Print each clip's real length next to the fixture's `durationMs`. Then get word timestamps (Kokoro's own, or faster-whisper on the clip) and print a table: word, start ms, end ms.

**Done when** you can turn any lesson JSON into a folder of clips plus a `timing.json` (step start/end, and word start/end where available), and you have measured numbers for Chatterbox (primary) and Kokoro (fallback).

---

### Track 3. Finding the exact screen position of a word or line

**Learn**
- **Three sources of positions, best first:**
  1. **UI Automation (UIA):** ask the app directly. Works great in VS Code, browsers, Word, Notepad. Text ranges can give bounding rectangles per word or line. Exact, but not every app supports it.
  2. **OCR on a screenshot:** Windows has a built-in OCR (`Windows.Media.Ocr`) that returns each word with its box. Works on anything visible (PDFs, videos, images) but can misread.
  3. **Vision model guess:** Gemini can say "roughly top-left". Never use this as the final position. Only as a hint to choose between OCR candidates.
- **Target catalog:** our code turns UIA/OCR results into a list of IDs (`t12`, `t13`…) with text and box. The LLM picks IDs. Our code keeps the boxes.
- **Snapping:** after picking a target, tighten the box to the real text (e.g. merge words on the same line into a phrase box, add a small margin, put the underline just below the bottom edge).
- **DPI and coordinate spaces:** a screenshot pixel, a real screen pixel, and a WPF overlay unit can all be different numbers for the same spot (125% scaling, two monitors, a monitor to the left with negative X). Rule: store everything in **real screen pixels**, convert to overlay units **once**, at drawing time. Guide §6 has the formulas.
- **Staleness:** if the user scrolls or the window moves, old boxes are wrong. Detect it, and either re-find or stop drawing on the live screen.

**Research / record**
- For your 10 test cases, note which apps they are in and whether UIA gives text there (use the free "Accessibility Insights for Windows" tool to look).
- Note your monitors and scaling settings. Test at 100% and 125%/150%.

**First experiment**
Take a screenshot of VS Code with some code. Run Windows OCR on it, print every word with its box. Draw those boxes back on the screenshot image and look at it. Then do the same on the live screen with a plain red rectangle on a transparent overlay. Check it lands exactly on the word at your normal scaling, then at a different scaling.

**Done when** for a given screen you can produce a target catalog, and a red box drawn on the live overlay sits on the right word within ~2 px, on both monitors, at two scaling levels.

---

### Track 4. How the LLM writes the animation script (schema and validation)

**Learn**
- The LLM returns **one JSON lesson** that holds both the spoken words (Track 1) and the drawing actions, per step. Start from the existing `schema.ts`.
- Two kinds of positions in the script:
  - **On the live screen:** actions reference catalog IDs (`"target": "t12"`). Never raw pixels.
  - **On the notepad sketch canvas** (560×600 grid already in schema.ts): the LLM may place things in that small fixed grid, because it is our own canvas. Even here, prefer layout helpers (row, cell index) over free x/y.
- Timing in the script is **relative**: "start of step", "on word X", or "fraction of the step". Never absolute milliseconds (they don't exist until TTS runs).
- Groq supports structured outputs (forcing the model to follow a JSON schema). Use it, but **still run our own validator**, because community reports show it can fail or be ignored on GPT-OSS.
- The validator checks: shape (fields, types, limits), references (every target ID exists, every highlighted thing was drawn earlier), sense (no off-canvas coordinates, no overlapping moves, text not too long). On failure: send the error back once for a retry; if it fails again, fall back to voice-only.

**Changes to make to schema.ts (later, when building)**
- Add a live-screen action family: `underline_target`, `box_target`, `circle_target`, `arrow_between_targets`, `point_at_target` (the Clicky-style fly-to).
- Replace fixed `beat` milliseconds with an anchor: `at: { word?: string, fraction?: number }`.
- Add per-action lifecycle: stays until `clear`, or fades at end of step.

**Research / record**
- For each of your 10 cases, hand-write the ideal lesson JSON. This both tests the schema (if you can't express it, the schema is missing something) and gives the LLM examples.
- List every validation error the LLM produces in Phase 2. That list tells you what to put in the prompt.

**First experiment**
Send Groq the input bundle from Track 1 plus `schema.ts` (as a JSON Schema) and two hand-written example lessons. Ask for a lesson for a new case. Run it through the existing `validate.ts`. Count how often it passes first try over 10 runs.

**Done when** ≥ 9 of 10 test cases produce a lesson that passes validation (with at most one retry), and every failure falls back to voice-only without crashing.

---

### Track 5. The animation engine itself

**Learn**
- **Two surfaces, one engine idea:**
  - **Notepad** (React + Rough.js in WebView2): hand-drawn sketches on our own canvas.
  - **Live overlay** (WPF, transparent, click-through): marks on top of the real app.
  Both follow the same rule: given the timeline and a time `t`, draw exactly the state at `t`.
- **Primitives** (the small set of things it can draw): line, underline, box, circle/ellipse, arrow, highlight band, text label, cursor/pointer, array row, moving window box.
- **How "drawing" looks animated:** a path is revealed from 0% to 100% over its draw time (SVG stroke-dashoffset trick in the notepad; equivalent in WPF). Rough.js gives the hand-drawn wobble; a fixed seed keeps it identical on replay.
- **Easing:** movement uses a smooth curve (slow-fast-slow) instead of constant speed. Guide §12.5 has the formula.
- **State, not events:** keep a list of everything that has been drawn. On seek or replay, rebuild from the list. Never "remember what we did last frame".

**Research / record**
- Look at how Excalidraw and Rough.js draw a "hand-drawn" stroke reveal. Study Clicky-Reference `Ui/` for the overlay window setup (transparent, topmost, click-through).
- For each primitive, write down: inputs, how long it takes to draw by default, how it ends (stays / fades).

**First experiment**
With **no LLM and no TTS**: load `sliding-window.sketch.json` in the notepad and drive it with a fake clock slider (0 to end). Drag the slider back and forth: the drawing must always match the slider exactly. Then on the overlay, draw one Rough-style underline under a fixed screen point over 600 ms.

**Done when** every primitive in your list can be drawn on its surface, animated in, held, and cleared, and dragging the clock backwards/forwards always shows the correct picture.

---

### Track 6. The orchestrator (the conductor)

**Learn**
- The orchestrator owns the order of work and the master clock. Pipeline:
  ```
  question -> context (vision + catalog) -> LLM lesson -> validate (retry once)
           -> TTS per step (+ word times) -> build timeline -> play
  ```
- **Timeline build:** for each step, its start = sum of previous clip lengths (+ a small pause). For each action, start = step start + anchor (word time or fraction × clip length). Clamp draw durations so they finish inside their step.
- **Playback loop:** every frame, read audio position → ask the engine to draw state at that time. Handle play, pause, seek, replay, stop, and "user asked a new question" (cancel everything cleanly).
- **Streaming (later):** start speaking step 1 while TTS is still making step 2. Only once the simple version works.
- **Failure plan:** if the finder can't find a target → skip that mark, keep talking. If TTS fails → show captions with a timer. If LLM fails validation twice → voice-only answer. If the screen changed (scroll) → clear live marks.
- **Logging:** every run writes one folder: input bundle, raw LLM reply, validated lesson, clip lengths, timeline, errors. This is how you debug and how you compare against HeyClicky.
- Where it lives: the WPF app (C#) is the natural home since it owns the overlay and the audio; the notepad receives the timeline and the clock.

**Research / record**
- Measure the time of each stage on your 10 cases. Write down where the seconds go.
- Decide (and write down) the target: "time from question to first spoken word" (e.g. under 3 s).

**First experiment**
A plain script, no UI: take a saved lesson JSON + its clips from Track 2, build the timeline, then "play" it by printing `t=1200ms draw underline t12` lines in real time while the audio plays. Pause and resume it from the keyboard.

**Done when** one end-to-end run (screenshot → spoken explanation with marks drawn in sync on screen) works, pause/seek/replay stay in sync, every failure case above has been forced once and handled, and each run leaves a log folder.

---

### Track 7. Recording and studying how HeyClicky behaves

**Learn**
We can't see their code. We can only watch behaviour and copy *what it feels like*, not how they built it. (Guide §12 says the same.)

**What to capture**
- Screen recording at 60 fps with system audio (OBS), plus a visible on-screen clock or frame counter. You already have `explanation_hearly_e.g1.mp4`; record ~10 more covering: code, a web page, a PDF, a diagram/image, a video frame, two monitors, 125% scaling, scrolling while it explains, interrupting it with a new question.
- Use the **same 10 questions as your test set** so you can compare side by side later.

**What to note for each recording (one row per clip in a spreadsheet)**
| Column | What to write |
|---|---|
| Question / app | What was asked, where |
| Time to first word | From releasing the hotkey to first sound |
| Time to first mark | From hotkey to first drawing |
| Mark types used | underline, box, circle, arrow, pointer, highlight, text… |
| Accuracy | Did the mark land exactly on the right word? off by how much? |
| Sync | Does a mark appear exactly on the spoken word, at sentence start, or loosely? |
| Draw style | Hand-drawn or clean? How long does one stroke take to draw (count frames)? Easing? |
| Life of a mark | Stays, fades, gets erased? When? |
| Cursor motion | Does a pointer fly there? path shape, speed |
| Speech | Length, sentence style, pauses |
| On scroll / interrupt | What happens? |
| Failures | Wrong target, gave up, no mark |

Step through key moments frame by frame (VLC or ffmpeg can export frames) to measure stroke times and sync offsets.

**Done when** you have ~10 annotated recordings and a one-page "what HeyClicky does" summary with numbers (typical latency, mark types, sync precision, stroke times) that sets the target for Hearly.

---

## 3. Your drawings: what to sketch

Plan: you draw the look; code animates it. Draw each item on paper or a tablet. For each, also sketch 3 frames: **start, middle, end** of its animation, and write rough timing ("~400 ms, starts slow"). Use your Track 7 notes to match the feel.

**On the live screen (overlay)**
1. Underline under a word (straight, slightly wavy, double).
2. Box / rounded box around a word or a line.
3. Circle / loose oval around a word.
4. Highlighter band (marker swipe behind text, semi-transparent).
5. Arrow from one thing to another (straight and curved) and how the arrowhead appears.
6. Bracket / brace grouping several lines (`{` on the side).
7. Strike-through / cross-out ("this is wrong").
8. Tick and cross marks.
9. Number badges ①②③ for "first look here, then here".
10. Pointer / cursor that flies to a spot (shape, trail, how it lands).
11. Small handwritten label next to a mark ("this is the loop").
12. Spotlight: dim everything except one area.
13. How a mark disappears (fade, erase wipe, shrink).

**On the notepad (sketch canvas)**
14. Array row of cells with values, and the index numbers under it.
15. Moving window box sliding across cells.
16. Pointer arrows above cells (i, j, left/right).
17. Simple tree / linked-list nodes and connecting lines.
18. Taped-in code snippet ("tape" action already exists).
19. Handwriting style for labels and numbers (pick or design the font).
20. Colour set: already `ink`, `answer`, `out`, `in`, `note` in schema.ts. Decide the actual colours for light and dark backgrounds.

Start with **1, 2, 3, 5, 10, 13**: they cover almost all first lessons.

---

## 4. Phases (in order)

Each phase only starts when the previous one's "done" is met. Recordings (Track 7) can run alongside any phase.

### Phase 0. Watch and collect (1 to 3 days) ← start here
- Write your 10 test questions and take their screenshots (Track 1 research).
- Record HeyClicky on the same 10 questions and fill the spreadsheet (Track 7).
- Sketch drawings 1, 2, 3, 5, 10, 13 (Section 3).
- **Done when:** a `research/` folder holds 10 cases (question + screenshot), 10 annotated recordings, a one-page HeyClicky summary, and 6 sketches with timing notes.
- No code in this phase. That is the point: you'll know exactly what you're building before building it.

### Phase 1. Each piece alone (1 to 2 weeks)
Do the five "first experiments" independently, using hand-made inputs so nothing depends on anything else:
- Track 3: OCR boxes + red box on live overlay at two scalings.
- Track 2: lesson → clips + timing.json.
- Track 5: fixture played with a fake clock slider; one animated underline on the overlay.
- Track 1 + 4: Groq writes a lesson from a hand-typed bundle; run validate.ts.
- **Done when** all five experiments meet their own "done" lines.

### Phase 2. Wire them together, simplest path (1 to 2 weeks)
- Track 6 experiment, then a real end-to-end on **one** case (VS Code, one underline + one box, step-level sync, Chatterbox with Kokoro fallback).
- **Done when** you press the hotkey, Hearly speaks a correct 3-step explanation, and marks appear on the right words at the right sentence.

### Phase 3. Make it good (ongoing)
- Word-level sync; more primitives (your sketches 4 to 13); notepad sketches for lessons that need diagrams; UIA before OCR; scroll/move detection; streaming TTS for faster first word; pause/seek/replay polish.
- Run all 10 test cases after each change and compare against the HeyClicky spreadsheet.

### Phase 4. Harden
- Multi-monitor, mixed DPI, Hindi/Hinglish voices, error paths, latency targets met, logging cleaned up.

---

## 5. Decisions to make along the way (write the answer here when decided)

| Decision | When | Decided |
|---|---|---|
| TTS for v1 | End of Phase 1 (Track 2 numbers) | Chatterbox primary, Kokoro fallback (decided 2026-12-16) |
| Step-level only, or word-level sync in v1 | End of Phase 1 | |
| UIA first or OCR only in v1 | End of Phase 1 (Track 3 notes) | |
| Live overlay marks, frozen screenshot card, or both in v1 | After Phase 0 recordings | |
| Target "question to first word" time | After Phase 0 | |

---

## 6. Rules to keep this focused

- Only work on these seven tracks. If something else comes up (settings screen, login, other features), write it in a "later" list and move on.
- Every experiment uses the same 10 test cases.
- No LLM-invented pixels, ever. IDs in, our code resolves.
- Audio clock is master. No `setTimeout`/timer-driven drawing.
- Every run writes a log folder.
