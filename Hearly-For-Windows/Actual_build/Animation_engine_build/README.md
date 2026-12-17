# Hearly animation engine (Stage 1)

The model output (GPT‑6 Sol lesson JSON) goes in, and the notepad, live marks, pointer and caption dock are drawn on screen, in the same style as the 8 reference scenes.

## Run it

```
npm install
npm run build                      # src/*.ts -> harness/engine.js
node tools/build-runs.mjs          # lessons + fixtures -> harness/runs.js
```
Then open `harness/index.html` in a browser. Use the arrows to switch runs, scrub the timeline, and check validity, skipped actions and the timeline at the bottom.

## Folders

- `src/sketch.ts` is the hand-drawn stroke engine, ported line for line from the reference scenes.
- `src/engine.ts` turns a lesson into timed drawing items and renders them. `render(t)` is a pure function of time.
- `src/validate.ts` checks a lesson before it plays, using the Playback-Benchmark checks plus the added ops.
- `src/shell.ts` holds the shared frame: the app window, the notepad and the dock.
- `prompts/planner.md` is the Sol planner prompt plus the added ops, the `title` field and `on` word timing.
- `lessons/` holds the GPT‑6 Sol outputs, two turns per case. They come from `tools/generate.mjs codex [nRandom]`.
- `scenarios/` has the 8 reference screens with their live-target boxes, plus a pool of new scenarios that runs are picked from at random.
- `fixtures/scene-1.json` is scene 1's own lines in the lesson format, used for scoring against the reference.
- `tools/run-all.mjs` plays every run and reports validity, skipped actions, layout overlaps, frame cost and screenshots. Results go to `out/`.
- `tools/score.mjs scene-1` gives the SSIM of the notepad area against the reference, every 0.25 s.

## Op set

Sol's 7 ops: show, frame, move, highlight, connect, remove, mark.

Added ops: circle, box, underline, cross, strike, check, brace, note, page.

Added show kinds: code, list, steps, card (with `in` for nesting), quote and rule.

Optional fields:
- `title` on the lesson
- `on` (a word of the line) on any action
- `label` on mark

Machine notes: C: is full on this PC, so the browser keeps its temp files in `.tmp/`. The Chromium build used is the one already installed with Playwright (build 1255).

## Workspace dependencies

The reference scenes and benchmark fixtures are in the sibling workspace folder
[Hearly-Animation-Engine](../../Local/Hearly-Animation-Engine/Hearly-Scenes/index.html).
Run the npm commands from this animation build folder.

The existing local Python voice environments and downloaded models are under
`R:\New Hearly\Hearly-For-Windows\Local\animation-artifacts\voice`. The voice builder can also use
a local `voice/` folder with models, or a directory specified by
`HEARLY_ANIMATION_VOICE_DIR`.
