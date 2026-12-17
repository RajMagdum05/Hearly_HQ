# Hearly — Full Project Context

Current implementation and verification are tracked in [development status](../DEVELOPMENT_STATUS.md). This document retains its original design and planning context.


Owner: Raj, founder. Updated 2026-12-11. Status: FINAL LOCKED MVP BASELINE v1.0 with one recorded stack change (2026-12-11: on-device Whisper replaces Groq Whisper Turbo); implementation and benchmarks pending. Use this context together with Hearly v1 Architecture.md for technical specifics.

For implementation ownership, parallel task boundaries and handoff rules, read DEVELOPMENT_PLAN.md in this directory.

## Product and purpose

Hearly is a Windows tray assistant that remembers selected laptop audio and screen history during an enabled session. Ask about what you missed or what is currently on screen. Hearly retrieves source evidence and teaches in a floating notepad, with synced voice, diagrams, code highlighting and animated examples.

Example: leave a Google Meet for ten minutes, return and ask what happened. Hearly retrieves relevant transcripts and presentation screenshots. Or ask it to explain the code an instructor showed three minutes ago, line by line. Never rewind to understand.

Potential initial audiences: developers learning through coding tutorials, technical onboarding and lectures. Meetings are also a core demo. One unified capture pipeline serves all these scenarios. There are no separate meeting and learning capture modes. Current-screen questions trigger an immediate capture. The previous voice-isolation project is parked.

Hearly starts as a tray-resident desktop companion. Its primary UI is a compact, original Hearly-branded tab at the vertical midpoint of the right edge of the screen, without a normal taskbar or Alt+Tab entry. Hover expands the panel to the left while keeping the badge anchored; moving away collapses it. Tap Alt+X to open the typed-question composer; hold Alt+X to expand and record a question locally, release to stop, and keep listening visible throughout. Question requests automatically identify the foreground application before Hearly takes focus; no manual source selection or active background session is needed to ask. Background memory is automatic after one-time consent (see Zero-setup capture below); there is no manual session start or app picker. Tray controls and Escape collapse the panel; Quit exits explicitly. The floating teaching notepad and live annotation overlay remain separate presentation surfaces that appear only when needed. Initially position the shell on the primary work area; validate multi-monitor placement later.

## MVP features (decided 2026-12-11)

- **I zoned out:** a 3-line catch-up of the last 2 minutes.
- **What happened N min ago:** recap of a specific earlier moment.
- **Explain this:** explain the thing or code on screen.
- **Pause-and-quiz:** a short quiz at the end of a section.
- **Post-meeting recap:** a one-page visual recap.

Core value: animated, easy explanations in the sketchbook notepad. All features share one engine: capture, then lesson JSON, then animation.

## Zero-setup capture (decided 2026-12-11)

Hearly auto-starts with Windows after one-time consent. There is no manual session start or app picking. Hearly watches the Windows audio sessions, uses VAD to detect speech in an app, and auto-captures that app's audio (process loopback) and window (WGC). It sleeps when nothing is speaking. Alt+X works at any time. Safety nets: an amber tray indicator while capturing, a default plus user blocklist, and one-click pause. The microphone is an optional second input for meetings.

## Repository locations

- Local: R:\New Hearly\Hearly-For-Windows
- GitHub: https://github.com/RajMagdum05/Hearly-for-Windows
- Build from scratch and preserve the existing architecture documents. Verify remote connectivity and history before linking or pushing.

## Locked MVP selections

| Component | Decision |
| --- | --- |
| Windows platform | C# .NET 10 LTS + WPF, fresh Hearly project; Clicky as technical reference |
| Background audio | Windows Process Loopback of the auto-detected speaking app (VAD over Windows audio sessions), exclude Hearly playback; optional mic as second input for meetings |
| Speech detection | Silero VAD + ONNX Runtime, local CPU, 16 kHz mono |
| Laptop audio and push-to-talk STT | **STACK CHANGE 2026-12-11:** on-device Whisper via whisper.cpp / Whisper.net; large-v3-turbo quantized on GPU, small on CPU; OCR and window-title prompt hint. Replaces Groq Whisper Turbo. Cloud STT only as a later opt-in (Hinglish, weak laptops) |
| STT buffering | Roughly 15–20 seconds for background, prioritize user questions |
| Screen capture | Windows Graphics Capture of the speaking app's window, change-only, about 1/s |
| Keyframes | Local tile hashing and pixel comparison. All changed frames go to a 5-min RAM ring only (never on disk); key frames (unique, steady frames after a big change) saved to disk for 48 h |
| OCR | Windows.Media.Ocr, local search index only; PaddleOCR Mobile fallback. Every question still sends the matched real screenshots to vision, code or not |
| Embeddings | Multilingual E5 Small, ONNX Runtime local CPU |
| Moment finder | Timestamp, keyword and semantic retrieval |
| Vision | Gemini 3.8 Flash (gemini-3.8-flash), only on Alt+X, 1–3 matched screenshots per question |
| Main reasoning LLM | Groq GPT-OSS 120B (openai/gpt-oss-120b), strict lesson JSON |
| TTS | Chatterbox Multilingual local; Kokoro 82M fallback |
| Notepad | WPF + WebView2 hosting React + Vite + TypeScript |
| Live screen annotations | Separate native transparent click-through WPF overlay, with underlines, boxes, circles, arrows and pointers |
| Teaching visuals | SVG, Rough.js, Motion for React, KaTeX, Shiki; Mermaid deferred unless needed |
| Memory | Local only, %LocalAppData%\Hearly: SQLite with full-text search plus frames/, DPAPI-encrypted. RAM ring 5 min; key frames 48 h; transcript/OCR 7 days default; frames saved in notes kept until deleted; Delete all |
| Hotkey | Tap Alt+X to type; hold Alt+X to speak and release to finish; automatically identify foreground question context |
| Notes | Markdown saved explicitly to Documents/Hearly/Notes |
| Languages | English and Hinglish, quality subject to tests |
| Keys | Developer/BYOK credentials with DPAPI in prototype; secure production backend |

The technologies and features above are the agreed locked MVP baseline v1.0. Benchmarks and implementation checks remain pending. Revisit a locked choice only when evidence or an explicit product decision warrants it. Qwen3-ASR is a future local STT candidate. No fine-tuning initially. These two Markdown files are authoritative; the existing architecture PDF is an older snapshot.

## How it works

1. After one-time consent Hearly runs from Windows startup. VAD over the Windows audio sessions detects speech in an app and auto-captures it; it sleeps when nothing speaks. The amber tray indicator, blocklist and one-click pause are visible.
2. Windows process loopback sends digital audio to Silero. Speech chunks go to on-device Whisper. Keep timestamped text, discard raw audio after processing.
3. WGC captures the speaking app's window change-only, about once a second. Changed frames live in a 5-min RAM ring only; key frames (unique, steady after a big change) are written to disk for 48 h. Avoid duplicate cursor/face movement where feasible.
4. Run Windows OCR on retained frames as a local search index. E5 embeds OCR and transcript snippets. OCR and transcript rows link to frames by frame ID and timestamp in local SQLite with full-text search.
5. User asks a question via Alt+X or typing. On-device Whisper transcribes spoken questions.
6. Hybrid retrieval combines explicit time hints, keywords and semantic similarity. A text search finds the frame ID, which fetches the screenshot. Return relevant timestamps, original frames, OCR and transcript. Show the selected moment so the user can correct it.
7. Every question sends the question, the relevant transcript and 1–3 matched real screenshots to Gemini, code or not. Return structured visual evidence, exact observed code when legible, coordinates/relationships, and uncertain details.
8. GPT-OSS receives the structured evidence and text, with user question, teaching examples, preferences and bounded conversation history. It produces a lesson script with narration, display content, visual instructions and source references. GPT-OSS does not accept raw screenshots.
9. Validate the JSON schema and action/source references, verify source accuracy where possible. Use the original screenshot if extraction is uncertain. Mark unclear sections and separate source code from generated examples.
10. Chatterbox generates narration in short clips. The React/SVG/Motion player triggers visual actions with the matching playback segment, prefetches the next clip and supports replay, pause and follow-up.

## Teaching engine

The core product experience is a personalised visual explanation. The LLM controls the content and sequence; the renderer owns style, animation, timing and visual safety.

Supported capabilities planned: code highlights, arrays, graphs, tables, equations, shapes, arrows, flow diagrams, screenshot annotations, progressive text, and movement. Start with meeting summary, code walkthrough and array/window templates using reusable primitives. Expand in stages. The MVP also includes annotations directly over the current application window plus a separate floating visual notepad. Gemini identifies visual regions; GPT-OSS references region IDs; the native overlay maps coordinates to the current monitor and DPI and draws synchronized marks. Validate live positions before drawing, clear stale marks and use the notepad for historical image annotations. Rough.js provides hand-drawn styling for notepad diagrams. Keep the overlay click-through, non-activating and visually distinct from commercial products. Animate the strokes as they are drawn during the relevant narration beat, then fade or clear completed marks. Progressively draw independent diagrams in the notepad when helpful, with a clear control for live annotations.

Use a constrained, versioned JSON lesson schema, stable visual object IDs, source references and separate spoken/display text. Validate targets, values, ranges, coordinates and action types. Do not execute arbitrary model-generated code. Use a safe text fallback if required. Align visuals to measured audio playback and use shorter beats for detailed timing. Provide pause, replay, step navigation, copy, save and follow-up.

Teaching instructions: answer first, connect concepts, use a calm natural tone, use small steps and concrete examples, adapt to user understanding, preserve original source evidence and clearly identify illustrative examples. Do not claim unsupported facts. English and Hinglish pronunciation need actual listening tests.

## Visual identity and motion

The approved design is in `docs/design/HEARLY_DESIGN_SPEC.md` (final v1, 2026-12-09), with a working preview in `docs/design/motion-preview.html` and logo files in `docs/design/logo/`. Summary: graphite surfaces with Hearly Lime (#C5F04A) used only as a state colour; amber reserved for "recording"; Signal H logo (five bars forming an H) as a dimensional app icon plus a flat tray mark; Segoe UI Variable and Cascadia Code; spring-based motion with shared values for WPF and React. The right-edge dock is self-drawn smoked glass. The notepad uses a real Acrylic glass backdrop with two modes: a glass reading mode for summaries and a hand-drawn sketchbook teaching mode (dotted paper, Kalam handwriting, Rough.js strokes, lime highlighter, pen dot matching the on-screen pointer, taped source evidence). Follow the spec for colours, sizes, timings and states; update the spec first if the design changes.

## Privacy and business model

- Decided 2026-12-11: all captured data is stored only on the user's laptop; there is no Hearly server storage. Capture is automatic after one-time consent, with the amber tray indicator, blocklist, one-click pause and Delete all. The microphone is used for questions and, optionally, as a second meeting input.
- Raw audio is temporary and transcribed on-device. Only on Alt+X are the question, the relevant transcript and 1–3 screenshots sent to the AI provider, using zero-retention settings. Continuous audio and the frame buffer are never sent. Retention: RAM ring 5 min, key frames 48 h, transcript/OCR 7 days default. Disclose uploads and provider terms, particularly free-tier data use, and obtain applicable meeting consent.
- Use personal API keys during development or BYOK testing; do not expose a shared company key in a shipped app. All keys in a Groq organisation share limits. Personal ChatGPT Plus and Claude Pro are useful for manual reference outputs, not customer API access.
- Free-tier development is the initial goal. Production requires a secure backend, authenticated usage tracking, cost/rate limits and paid provider budgets as usage scales. Local TTS avoids recurring narration API charges.
- Save Markdown notes only on explicit user action. Clear temporary history on request, sleep/quit; mark expired screenshot evidence as unavailable.

## Competitor reference

Original Clicky uses on-demand screenshots, AssemblyAI streaming transcription, Claude and ElevenLabs. Its MIT implementation is a possible plumbing reference. Commercial HeyClicky has documented conversation/profile memory and on-demand screen capture; the complete current model routing is private. Hearly's differentiation is continuous timestamped audiovisual history plus visual teaching tied to source evidence. Use original design and retain third-party license notices.

## Build and validation

Three-week demo target, around 4+ hours per day, subject to integration complexity. Work one step at a time. Explain commands and purpose clearly, preserve existing files, and verify outcomes before progressing.

- Phase 0: verify the fresh WPF foundation, API availability and license terms; compare Gemini vision and GPT-OSS explanations on actual screenshots/transcripts with manual ChatGPT/Claude references. Test technical Hinglish STT and Chatterbox vs Kokoro voice and runtime.
- Phase 1: current-screen question loop, provider adapters and secure local settings.
- Phase 2: loopback/STT, WGC/keyframes/OCR, bounded memory and session controls.
- Phase 3: local E5, hybrid retrieval and moment selection.
- Phase 4: validated teaching JSON, WebView2 player, three initial visual templates, and native live annotations with position and click-through tests.
- Phase 5: narration/animation sync, follow-ups, notes, privacy, real test sessions and demos.

Measure source recovery, historical relevance, explanation correctness and clarity, actual voice quality, latency, CPU/RAM, API usage, and behavior with regular laptops without dedicated NVIDIA GPUs. Benchmark zero-volume loopback, one-symbol code changes, visual retention and Hinglish. Revisit a selected model only when evidence indicates a material problem. No claim of production quality until verified.

See the architecture document for detailed component design, example lesson schema, proposed evaluation targets and sources.


2026-12-10: The approved interaction foundation is documented in APP_FOUNDATION_CONTRACT.md (single tap text, hold voice, double tap hands-free, cancel, demo lifecycle and follow-up). Implementation uses existing native components; no real AI calls yet.

2026-12-10 product sequencing update: founder directed an audio-first MVP (question + machine audio transcripts -> evidence retrieval -> LLM -> visuals and narration). Screenshot/OCR/vision/real-screen annotations are deferred; existing model choices require benchmarking, not silent replacement. See AUDIO_FIRST_MVP_EXECUTION_PLAN.md for the proposed three-track plan.

Founder workflow: no parallel development tracks. Understand, reuse, build and test one engineering component at a time with either collaborator; separate research only for LLM intelligence and explanation quality.

2026-12-11 decisions: MVP features, zero-setup capture, local-only storage and retention, OCR as local index, and the STT stack change are recorded above and in Hearly v1 Architecture.md. Screenshots are part of the MVP again; this supersedes the screenshot/OCR/vision deferral in AUDIO_FIRST_MVP_EXECUTION_PLAN.md.
