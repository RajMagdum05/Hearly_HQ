# Hearly — Two-lane execution plan

Current implementation and verification are tracked in [development status](../DEVELOPMENT_STATUS.md). This document retains its original design and planning context.


The detailed Hearly-Build-Guide.md and existing architecture remain the engineering reference. The live tracker is [Hearly HQ](https://app.notion.com/p/43121ced606a81408dcdc37ddd09daf9). This document changes execution order. No existing technical selection or completion status is assumed.

## Lane 1 — complete one capability at a time

| Group | Scope | Exit test |
|---|---|---|
| A0 Foundation + initial Windows app | G1 and G13 | Launch app, verify tray/capsule, session controls, question input, shared lifecycle and mocks |
| A1 Screenshots + OCR | G4 and G5; reuse A0 and minimal image storage from G6 | Capture a two-minute session, keep meaningful frames, OCR and store text/boxes, read back the exact screenshot; verify pause and stop |
| A2 Computer audio + transcripts | G2 and G3 | Capture selected playback, VAD, compare chunk lengths, STT, timestamp and read back two minutes of text |
| A3 Shared memory + retrieval | G6 and G7; reuse A0 clock/session | Join frame and audio times, enforce memory and expiry, retrieve correct historical evidence and vision observations |
| A4 Real-time voice + integration | G10 except G10.4, G11 | Connect retrieved evidence to validated lesson, voice, interruptions, latency, CPU/privacy checks |

### A0 - first work session

Existing WPF/.NET 10 modules already include App, Companion, Hotkey, Audio and Listen. DEVELOPMENT_PLAN.md reports earlier builds and automated checks, but physical hotkey, microphone, tray/dock interactions and other checks remain outstanding. Inspect and verify before changes.

1. G1.1: inventory existing modules, build/test and inspect known gaps.
2. G13.1: verify branded single-instance app startup, tray hide/show and Quit cleanup.
3. G13.2: check approved slim middle-right capsule, leftward hover expansion, states, keyboard and scaling.
4. G13.3: verify Alt+X tap-to-type and hold-to-speak, automatic foreground context without manual app selection, conflict, Escape and cleanup.
5. G13.4: intentionally test local microphone format, silence, duration cap, no persistence/transmission and cancellation.
6. G1.2-G1.5 and G13.5: session lifecycle, source identity, permission/consent, explicit indicators, timestamps, bounded queues and cancellation.
7. G13.6: minimal settings, privacy/clear data controls, configuration validation and safe logging.
8. G13.7: version shared engine interfaces, IDs and event contracts; use fake services and reject stale events.
9. G13.8: launch actual app, select synthetic source, Start/Pause/Resume/Stop, ask via hotkey or typed input, receive mock result and cancel. Verify no unintended capture or cloud call, correct states/timestamps and release of resources on quit.

Exit: verified shell and session/question lifecycle, mock engine connections, documented tests and known limitations. Real OCR, audio processing and LLM functionality follow later. A1 reuses this host. Full packaging remains A4.

### A1 - after foundation

1. Reuse A0 session IDs, timestamps and cancellation; inspect existing capture source and prepare selected-window fixture.
2. Capture one screenshot, check pixels, source and size.
3. Sample at agreed interval. Compare meaningful changes, cursor, caret, webcam, scroll and code operator change.
4. Store retained frames with IDs and timestamps. Read back and verify expiry and no duplicates.
5. OCR fixed images. Inspect words, code operators, coordinates and language. Test themes, font sizes, blank images.
6. Map boxes back to original pixels. Draw debug rectangles; test DPI and scaling.
7. Save OCR linked to frames, query exact text, reopen original image. Retry, cancel and expire.
8. Integrate retained frame to OCR queue and run a two-minute fixture. Record metrics and limitations. Meeting detection is a later experiment.

### A2 - after screenshots

1. Verify process-loopback baseline and capture limits.
2. Convert PCM continuously to 16 kHz mono. Check sample counts and clipping.
3. Run Silero VAD and speech buffering; compare speech, silence, music and noise.
4. Transcribe the same speech using fixed three-second batches, pause batches, and early flush. Measure freshness, quality and request count.
5. Store timestamped final/pending segments. Read back, test duplicate retries, cancellation and timeout.
6. Play a two-minute tutorial and retrieve the last minute of text with exact times.

## Lane 2 — founder, LLM and visual experience

| Group | Scope | Output |
|---|---|---|
| B1 Main LLM | G0 + G8 | Ideal explanations, evidence/lesson contracts, prompt benchmarking and held-out tests |
| B2 Explanation, animation and UI | G9 + G10.4 | Original visual player, synchronized actions, replay and creative UI refinements |
| B3 HeyClicky research and differentiation | G12.1–G12.5 | Observed behavior, side-by-side tests, Adopt / Improve / Test further / Skip decisions, original prototype |

B1 starts today using handcrafted evidence. Write the ideal answer first, then test prompts. B2 uses validated sample beats before real capture is connected. B3 evaluates actual observable behavior, not assumptions about private implementation. Document comparison scenarios and timing/accuracy. Adopt useful functionality using original design and implementation, test against the same evidence, then promote to real work.

## Work-session sequence

| Session | Lane 1 focus | Lane 2 focus |
|---|---|---|
| First / 1 | A0 foundation + initial app | B1 one ideal lesson and follow-up |
| Next / 2 | A1 screenshots + OCR | B1 prompt comparison using same example |
| 3 | A2 audio + transcripts | B2 animate the example |
| 4 | A3 memory + retrieval | B3 observe and discuss competitor |
| 5 onward | A4 voice, interruption and full tests | Iterate B1/B2; prototype one chosen improvement |

These are focus targets, not guaranteed one-day delivery. Continue a group next session if its exit test is incomplete. Keep one active task in each lane. The Notion tracker holds all 77 tasks (64 original, 5 research tasks and 8 initial app tasks), their detailed criteria, and live results.


