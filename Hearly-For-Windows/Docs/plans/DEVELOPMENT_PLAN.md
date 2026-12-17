# Hearly v1.0 Development Ownership and Handoffs

Current implementation and verification are tracked in [development status](../DEVELOPMENT_STATUS.md). This document retains its original design and planning context.


Updated 2026-12-09. This plan allocates implementation work for the locked MVP in HEARLY_CONTEXT.md and Hearly v1 Architecture.md. It does not change the selected models or product scope, except the recorded 2026-12-11 STT stack change (on-device Whisper replaces Groq Whisper Turbo).

**Detailed MVP build plan (2026-12-11):** see [MVP_BUILD_PLAN.md](MVP_BUILD_PLAN.md) for the four tracks (capture and memory, explanation, animation engine, UI/UX), shared contracts, milestones M1 to M4 and the week-by-week order.

## Ownership

| Area | Primary implementer | Files / boundary |
| --- | --- | --- |
| Desktop host, tray, session state, global hotkey and microphone | Codex | windows/src/Hearly.App, Hearly.Companion, Hearly.Hotkey, Hearly.Audio |
| Speaking-app auto-detection, process loopback, Silero VAD, on-device Whisper STT and timestamps | Codex | windows/src/Hearly.Listen; STT-specific adapter |
| WGC change-only capture, 5-min RAM ring, key frames, Windows OCR, local SQLite/full-text storage (DPAPI), retention, E5 and retrieval | Codex | windows/src/Hearly.Capture, Hearly.Memory |
| Native live annotation overlay and WebView2 host | Codex | windows/src/Hearly.Overlay |
| Gemini vision and GPT-OSS teaching API adapters | Claude Code | windows/src/Hearly.Api vision/reasoning code |
| Lesson generation, prompts, evidence checks and validated JSON | Claude Code | windows/src/Hearly.Lesson, prompts/ |
| Animated notepad, reusable visual components and playback UI | Claude Code | notepad/ |
| Chatterbox (primary) / Kokoro (fallback) local TTS and benchmarks | Claude Code | windows/src/Hearly.Voice, voice/ if a Python service is needed |
| Shared contract, solution references, host bridge, end-to-end sync, privacy, packaging and final integration | Codex | contracts/, windows/Hearly.sln, integration tests; review changes with Claude Code |

One owner edits each shared project file, contract and solution reference at a time. Codex is responsible for integrating Claude Code's independently tested components. The founder owns product decisions. Neither tool changes locked models or requirements without a documented reason.

## First two parallel work lanes

### Codex — Windows foundation

1. Rename the starter window to Hearly and verify launch.
2. Add native tray/session state and the push-to-talk shortcut as small separately tested tasks.
3. Prototype Windows process loopback and verify selected-source capture, volume/mute behavior and exclusion.
4. Integrate Silero and on-device Whisper (whisper.cpp / Whisper.net); verify timestamped transcripts.
5. Prototype window capture, keyframes, OCR, then local embeddings and retrieval.

First checkpoint: a working branded WPF window, followed by the session and hotkey foundation. Do not begin the entire pipeline in one change.

### Claude Code — visual lesson prototype

1. Read the two authoritative architecture/context files and this plan.
2. Start a standalone React + Vite + TypeScript project under notepad/ only.
3. Use a local fixture based on the illustrative lesson JSON in the architecture. Render a short array/sliding-window lesson with SVG, Rough.js and Motion. Include step navigation, pause/replay behavior as appropriate for the prototype, and a visible narration-text placeholder. No real audio, cloud API, native overlay or host integration yet.
4. Verify the local build and demonstrate that new fixture data changes the render without hard-coded lesson text. Reject unsupported actions gracefully.
5. Report file changes, commands, verification results and contract questions. Wait for the next task before integrating real providers.

First checkpoint: independently runnable notepad prototype with a mock lesson. Subsequent tasks will implement the shared lesson contract, Gemini/GPT-OSS adapters, visual components and Chatterbox (primary) / Kokoro (fallback) tests in small increments.

## Integration sequence

1. Codex establishes versioned shared message and lesson schemas from the agreed architecture, with Claude Code reviewing the data needed by the renderer and voice service.
2. Connect current-screen evidence to Gemini, then GPT-OSS, and validate returned lesson JSON.
3. Connect the validated lesson to the WebView2 notepad and native annotation overlay.
4. Connect generated narration to playback-driven actions and validate stop, pause and stale-target handling.
5. Integrate historical audio/screen retrieval and verify complete meeting and coding demos.

Use fixtures and recorded test data before connecting live capture or external providers. Measure English/Hinglish quality, exact code, retrieval, latency and ordinary laptop CPU/RAM performance. Keep API keys out of Git and use only configured, consented test data.

## Git coordination

- Baseline local commit: f75a9c0 (Initialize Hearly Windows WPF foundation). Remote push is not yet completed.
- When working sequentially, both tools may use the same checkout with a clean or understood status. For simultaneous work, use separate feature branches and worktrees so neither tool modifies the other's files.
- Suggested branches: feature/windows-foundation and feature/visual-notepad.
- Before a task, read git status and the latest accepted changes. Work only in assigned files; do not overwrite or reset another tool's changes.
- Each handoff contains the task, changed files, commit or diff, commands, actual test results, limitations and next integration dependency.
- Use focused commits and review integration changes before merging. Do not force-push or publish without the founder's direction.

## Current state

.NET 10 SDK and Git installed. Repository initialized, origin configured, WPF solution and app created, build passed with zero errors and zero warnings, first window launched visibly. Initial local commit completed. No core AI or teaching features implemented yet. Existing PDF is an older architecture snapshot and remains untracked.

Windows shell implementation: renamed starter window, added a borderless top-center primary-display panel, taskbar suppression, explicit app lifetime, tray icon/menu and hide/quit controls. Build verified with zero warnings/errors; process launch verified. Visual and interactive tray checks are outstanding because the taskbar-hidden panel is not targetable by the current desktop inspector.

Session lifecycle implementation: added Hearly.Companion (Idle, Active, Paused) and a console test project. Start, Pause, Resume and Stop are available in both panel and tray. UI explicitly states capture is not connected; hiding the panel preserves session state and Quit stops the session. Eleven automated lifecycle checks passed and WPF build passed with zero warnings/errors. Interactive panel/tray verification remains pending. Next: global push-to-talk hotkey.

Hotkey implementation: added Hearly.Hotkey using Windows RegisterHotKey for Alt+X (no repeat) and a 25 ms release check of the two chord keys only while held. Added press/release state, WPF status feedback and cleanup. Registration conflict is reported in the panel. Ten state checks and two native registration/re-registration checks passed; WPF build passed with zero warnings/errors. Physical hold/release across applications remains to be verified on the user desktop. No microphone capture yet. Next: local microphone recording for a question.

Compact dock and microphone: implemented branded always-on-top tab, hover expand/leave collapse, Alt+X listening state, local Windows wave input (16 kHz mono PCM in RAM, 60-second maximum), release/quit cleanup and immediate discard until STT integration. Added retry for occupied shortcut. Seven audio-buffer and eleven session checks passed; ten shortcut state checks passed. Native registration checks are blocked by the older running Alt+X test instance. Build passed with zero warnings/errors. User-device microphone and hover behavior need interactive verification. No cloud upload or background audio capture.

Right-side dock refinement: compact 48 x 64 DIP branded badge anchored at the primary work area's middle-right edge; hover opens the panel to the left without moving the badge. Preserved Alt+X recording and truthful status indicators. Build succeeded with zero warnings/errors. Interactive verification pending; older running test instances must quit to free Alt+X.

Slim dock refinement: reduced the visible badge to 24 x 52 DIP with a mint h glyph and small status dot. Preserved the right anchor, panel width, leftward hover expansion, and Alt+X.

Process loopback prototype: added Hearly.Listen and a standalone native test harness; selected process-tree WASAPI capture, capped 60-second probe, transient PCM callbacks and cancellation. Nine checks passed, including synthetic tone capture (130977 frames, peak 1048, zero reported gaps), unrelated process exclusion (peak 1), and active cancellation. Build passed with zero warnings/errors. No desktop-session integration or cloud upload yet. Next verify real sources, mute/zero-volume and headphones, then attach the selected-source capture lifecycle and 16 kHz mono conversion. See docs/process-loopback-prototype.md.

Visual design: identity, logo, dock, notepad (glass reading mode and sketchbook teaching mode), overlay, tray and motion approved by the founder on 2026-12-09. Spec, preview and logo files are in `docs/design/`. No app code was changed for this; the dock's fixed-size host window is an open implementation item for the shell owner.

Desktop audio integration: wired selected application process identity to Start/Pause/Resume/Stop and tray controls, with bounded transient packet handling and no raw-audio persistence. Applied approved docs/design/HEARLY_DESIGN_SPEC.md dock tokens, Signal H mark, real capture amber indicator, fixed host, listening pill and amplitude meter, flat tray states. 18 native capture checks and 11 WPF offscreen checks passed; build zero errors/warnings. Visual on-device testing, full spring animation, volume/headphones, and 16 kHz mono/Silero remain pending.

Question interaction update (2026-12-10): founder confirmed reuse-first development. Tap Alt+X opens a focused typed question; hold for 200 ms starts local voice capture; release stops. Before opening Hearly, capture the current foreground HWND/process/title/time in RAM, excluding Hearly itself. The question path is independent of the optional background session's selected source. Missing context is reported honestly. Typed submission and voice capture have no live AI/STT or screenshot upload yet. The app shows explicit status, not fabricated answers. The implementation adapts the original Clicky on-demand interaction pattern while retaining our Windows hotkey/capture and original UI; no upstream code copied in this change. Review compatible MIT Windows-port utilities before implementing each subsequent module; keep required notices for any copied code. References: https://github.com/farzaa/clicky and https://github.com/emreyilmaz46/clicky_windows and https://github.com/mesomya/clicky-windows. Full Git clone blocked by network; public docs/source inspection only. Build passed (0 errors/warnings); 16 WPF app checks, 7 audio buffer checks and 11 session lifecycle checks passed. Physical tap/hold, focus, external window detection and actual microphone tests remain pending; older Hearly instance remains running and may own the shortcut.

2026-12-10: See APP_FOUNDATION_CONTRACT.md for the approved three-mode Alt+X interaction and shared shell/notepad contract. This supersedes earlier gesture descriptions.

2026-12-10 foundation verification: extracted the local demo lifecycle, preserved the previous demo reply on cancellation, prevented stale context reuse for unavailable external windows, refined meter motion and collapse timer cleanup. Build passed (0 warnings/errors); 61 automated checks passed across hotkey, WPF app, audio and session tests. Runtime duplicate launch exited 0 while first instance remained responsive. Desktop visual inspection and physical shortcut/microphone testing remain pending; no AI or background capture changes.

2026-12-10: Owner explicitly requested reuse-first app foundation. See CLICKY_REUSE_AUDIT.md for source choices, reuse targets, migration gate and provenance. Do not independently rebuild upstream-equivalent settings/tray/animation components without inspecting the complete source.

2026-12-10: Both Clicky reference repos available locally. Ported settings persistence, second-launch activation, delayed show-panel behavior and integrated local preferences. 35 app checks passed and build clean; interactive test requires old instance closed. See CLICKY_REUSE_AUDIT.md.

2026-12-10 audio-first direction: see AUDIO_FIRST_MVP_EXECUTION_PLAN.md for the current proposed three-track execution plan. Screenshot capture, OCR, vision and real-screen pointing are deferred until audio-to-visual teaching is accepted. Older implementation sequencing remains historical.

Founder update: sequential engineering (one component understood, built and tested together with Codex/Claude) replaces parallel engineering lanes. Only LLM intelligence/teaching explanation research may run separately. See AUDIO_FIRST_MVP_EXECUTION_PLAN.md.

Sequential foundation re-check: old process no longer present; all 20 hotkey checks including native registration/release passed. Interactive launch attempted; desktop inspector did not expose a targetable window, visual confirmation still pending.

Founder confirmed the latest Hearly floating badge is visible on the real desktop. Startup visibility milestone accepted; hover/click expansion, collapse and real input verification are next.

2026-12-11 founder decisions (docs only, no code changed): MVP features, zero-setup auto-capture, local-only storage and retention, OCR as a local index, and on-device Whisper replacing Groq Whisper Turbo. See HEARLY_CONTEXT.md and Hearly v1 Architecture.md. Screenshot capture is back in MVP scope.
