# Hearly v1 Architecture

Current implementation and verification are tracked in [development status](../DEVELOPMENT_STATUS.md). This document retains its original design and planning context.


Updated 2026-12-11 | Owner: Raj | Status: FINAL LOCKED MVP BASELINE v1.0, one stack change recorded 2026-12-11 (on-device Whisper replaces Groq Whisper Turbo); implementation and benchmarks pending.

## 1. Product

Hearly is a Windows desktop assistant that remembers selected laptop audio and screen history during an enabled session. A user can ask about a current screen or a past moment, and Hearly provides a grounded answer in a floating notepad with synced voice, code and animated visuals.

Initial demos: Google Meet catch-up after ten minutes away, followed by a line-by-line coding tutorial walkthrough. The same capture pipeline supports meetings, lectures, technical walkthroughs and software guidance without separate meeting and learning modes. The earlier voice-isolation product is parked.

Hearly starts as a tray-resident desktop companion. Its primary UI is a compact, original Hearly-branded tab at the vertical midpoint of the right edge of the screen, without a normal taskbar or Alt+Tab entry. Hover expands the panel to the left while keeping the badge anchored; moving away collapses it. Tap Alt+X to open a focused typed question; hold Alt+X to record locally and release to finish, showing the listening state. At question activation, snapshot the foreground window identity before the panel takes focus, without requiring a manually chosen application. Later, use the question intent and that context to choose current-screen evidence, historical evidence from opted-in sessions, or a general explanation; do not assume the foreground app is necessarily the subject. Background capture is automatic after one-time consent; see section 4. Tray controls and Escape collapse the panel; Quit exits explicitly. The floating teaching notepad and live annotation overlay remain separate presentation surfaces that appear only when needed. Initially position the shell on the primary work area; validate multi-monitor placement later.

MVP features (decided 2026-12-11): "I zoned out" (3-line catch-up of the last 2 min), "what happened N min ago", explain this thing or code on screen, pause-and-quiz at the end of a section, and a post-meeting one-page visual recap. Core value is animated, easy explanations in the sketchbook notepad. All share one engine: capture, then lesson JSON, then animation.

## 2. Locked MVP stack

| Responsibility | Decision |
| --- | --- |
| Platform and starting point | Windows, C# .NET 10 LTS + WPF, fresh Hearly project; Clicky is a technical reference |
| System audio | Windows process loopback of the auto-detected speaking app (VAD over Windows audio sessions), Hearly's own playback excluded; optional mic as second meeting input |
| User question | Tap Alt+X to type; hold to speak; automatic foreground context; no session required |
| VAD | Silero VAD, ONNX Runtime, local CPU, 16 kHz mono |
| Background STT | **Stack change 2026-12-11:** on-device Whisper via whisper.cpp / Whisper.net; large-v3-turbo quantized on GPU, small on CPU; OCR and window-title prompt hint. Replaces Groq Whisper Turbo; cloud STT only as a later opt-in (Hinglish, weak laptops) |
| User question STT | Same on-device Whisper, priority over background chunks |
| Screen capture | Windows Graphics Capture (WGC) of the speaking app's window, change-only, about 1/s |
| Keyframes | Tile hashing and pixel comparison against retained frame, initially 64 x 64 tiles |
| OCR | Windows.Media.Ocr, local search index only; PaddleOCR Mobile fallback if needed |
| Embeddings | intfloat/multilingual-e5-small, ONNX Runtime, local CPU, 384 dimensions |
| Historical search | Timestamp + SQLite full-text search + semantic search; text hit gives frame ID, which fetches the screenshot |
| Vision | Gemini 3.8 Flash (gemini-3.8-flash), only on Alt+X; 1–3 matched screenshots for every question, code or not |
| Main explanation LLM | GPT-OSS 120B via Groq (openai/gpt-oss-120b), structured JSON |
| TTS | Chatterbox Multilingual locally; Kokoro 82M lightweight fallback |
| Floating notepad | React + Vite + TypeScript, hosted in WebView2 within WPF |
| Live screen annotations | Separate transparent, non-activating WPF overlay; underlines, rectangles, circles, arrows and pointer marks |
| Visual teaching engine | Reusable SVG components, Rough.js, Motion for React, KaTeX, Shiki; Mermaid deferred unless needed |
| Validation | JSON Schema plus application-level source, reference and action validation |
| Synchronisation | Per-step narration clips, playback-driven visual actions, prefetch next clip |
| Memory | Local only, %LocalAppData%\Hearly (SQLite + full-text search, frames/), DPAPI-encrypted; RAM ring 5 min, key frames 48 h, transcript/OCR 7 days default, note frames until deleted |
| Notes | Explicit save as Markdown in Documents/Hearly/Notes |
| Credentials | Developer/BYOK keys protected by DPAPI for prototype; production shared credentials on backend |
| Languages | English and Hinglish, subject to measured STT and TTS quality |

These technology choices and MVP features are locked as the agreed v1.0 baseline. Implementation details and measured quality remain subject to testing. Revisit a locked choice only when a documented benchmark, compatibility issue, provider availability, or explicit product decision warrants a change. Qwen3-ASR is reserved for future local transcription experiments. No model training is required for the first build. This Markdown and HEARLY_CONTEXT.md are the authoritative current plan; the existing PDF is an older snapshot.

## 3. End-to-end architecture

```mermaid
flowchart TD
    A[Selected laptop audio] --> B[Process loopback]
    B --> C[Silero VAD]
    C --> D[On-device Whisper]
    E[Speaking app window] --> F[WGC change-only ~1/s]
    F --> G[Tile change detection]
    G --> H[Keyframe and local OCR]
    D --> I[Timestamped memory]
    H --> I
    H --> J[E5 embeddings]
    D --> J
    J --> I
```

```mermaid
flowchart TD
    A[Spoken or typed question] --> B[Hybrid retrieval]
    C[Historical memory] --> B
    B --> D[Relevant transcript and OCR]
    B --> E[Relevant original image frames]
    E --> F[Gemini vision]
    D --> F
    F --> G[GPT-OSS 120B teaching plan]
    D --> G
    G --> H[Validated lesson JSON]
    H --> I[React SVG Motion renderer]
    H --> J[Chatterbox TTS]
    H --> L[Native WPF annotation overlay]
    I --> K[Synchronised teaching experience]
    J --> K
    L --> K
```

Every question sends the question, relevant transcript and 1–3 matched real screenshots to vision, whether or not they show code. A current-screen question captures a fresh image immediately. GPT-OSS is text-only; it receives the vision output, OCR and transcript, not the raw image. Preserve the referenced original images locally for verification and display.

## 4. Capture and temporary memory

### Capture controller

- Zero setup (decided 2026-12-11): Hearly auto-starts with Windows after one-time consent. No manual session start or app picking. It watches the Windows audio sessions, uses VAD to detect speech in an app, and auto-captures that app's audio (process loopback) and window (WGC). It sleeps when nothing is speaking. Alt+X works at any time. Use one unified pipeline; do not require selecting an activity type.
- Safety nets: amber tray indicator while capturing, a default plus user blocklist, and one-click pause. The microphone is an optional second input for meetings.
- Mapping the speaking audio session to its window, and browser-tab identification, need testing. Avoid capturing unrelated windows and exclude the Hearly overlay.
- Use process loopback for the chosen audio process (or an appropriately scoped capture source). Test Windows compatibility, changes of output device, zero master volume and mute. Muted or paused source content cannot be recovered if the application outputs silence. Avoid recording Hearly's own audio.
- Preserve timestamps on a shared monotonic session clock. Do not use API response arrival time as speech time.

### Audio

- Silero VAD runs continuously on local 16 kHz mono frames during the session. Preserve a short pre-roll and speech padding so sentence starts and ends are not clipped.
- Aggregate speech into roughly 15–20-second chunks, prefer natural pauses, use limited overlap when necessary and deduplicate overlapping text. Transcribe on-device with Whisper (large-v3-turbo quantized on GPU, small on CPU), prompted with OCR and window-title hints; retain text and segment/word timing. Discard temporary audio after processing; no recording files.
- Automatic language detection, with Indian English, Hindi and technical Hinglish as test cases. Keep original transcript and any normalized search text separate.
- Push-to-talk records the user question separately, transcribes it with the same local model and prioritizes it. Do not activate the microphone continuously.

### Screen

- WGC delivers frames from the speaking app's window, change-only, about once a second; capture immediately when capture starts and on a current-screen ask.
- Compare full-resolution tiles against the last retained frame. A local change detector must preserve small code edits and meaningful slide changes. Avoid a global similarity threshold that discards a changed operator.
- Filter cursor-only changes, moving faces, video compression noise and transient UI where feasible. Region filtering and throttling are tunable and must be evaluated; imperfect filtering must not be assumed safe.
- All changed frames go to a 5-min RAM ring only and are never written to disk. Key frames (unique, steady frames after a big change) are saved as lossless PNG with source, size, time and frame ID for 48 h, then auto-deleted. Frames the user saves in notes are kept until deleted. Extend the visible-time interval of unchanged snapshots rather than storing duplicates.
- Run Windows OCR only on retained images, store text and bounding boxes. Windows OCR language availability and package identity compatibility are explicit implementation checks. OCR is principally a lightweight search index, not authoritative code.
- Storage: %LocalAppData%\Hearly, SQLite with full-text search plus frames/, encrypted with DPAPI, with a Delete all option. OCR and transcript rows link to frames by frame ID and timestamp. Transcript and OCR text default to 7 days. If an image expires, record that the visual evidence is no longer available.

## 5. Historical retrieval

- Create short timestamped transcript passages and OCR records, encode locally with E5 using passage/query prefixes, proper attention-mask pooling and L2 normalization.
- Retrieval: a text search finds the frame ID, which fetches the screenshot. Prefer explicit time ranges first. Otherwise combine keyword/exact identifier matching and vector cosine similarity; use recency as a tie-breaker. Keep all matching references tied to their original source and timestamps.
- Retrieve a bounded set of relevant moments, initially 2–6 frames plus nearby transcript (roughly 60 seconds for focused questions; broader transcript coverage for meeting catch-up).
- For long ranges, preserve source timestamps while summarising in chunks. Use a moment preview to expose the chosen context and allow the user to select another candidate.
- If screenshots contain little or no text, search associated transcript and timestamps. Visual embeddings are a future experiment, not a requirement for this MVP.

## 6. Vision and explanation

### Vision adapter

Gemini 3.8 Flash receives selected original screenshots or full-resolution crops, OCR, transcript snippets and the user question. Ask for structured visual evidence, including visible text/code, diagram elements and relationships, screenshot IDs, coordinates/bounding boxes where relevant, and unclear portions. Prefer source text where directly available. Check adjacent frames for ambiguous content; preserve uncertainty. Never assume OCR and vision agreement guarantees correctness. No continuous vision API calls.

### Teaching adapter

GPT-OSS 120B receives the user's question, relevant transcripts, OCR and the grounded visual evidence, as well as a bounded follow-up history, teaching instructions and examples. Ask it to produce a concise answer first and a sequence of small teaching steps. Each step has distinct display and spoken text, visual actions, and source references. Preserve original source text separately from generated examples. Do not silently correct or fabricate code, diagrams or facts.

Prompt engineering, few-shot examples and a structured schema are the initial customization strategy. Fine-tuning is optional only after evaluation identifies a measurable limitation. Compare against the developer's manual ChatGPT/Claude reference explanations and commercial HeyClicky on the same obtainable context. A provider adapter keeps models replaceable.

## 7. Visual teaching engine (selected)

The application exposes a reusable visual vocabulary via a constrained lesson schema. GPT-OSS chooses what to teach, which example to use, and how to combine visual actions. React, SVG and Motion render and animate validated instructions. No arbitrary model-generated scripts or executable markup.

| Capability | Implementation |
| --- | --- |
| Code display and highlighting | Shiki, stable source line IDs |
| Arrays, stacks and algorithm examples | SVG components and Motion transitions |
| Shapes, arrows and diagrams | SVG primitives with stable object IDs |
| Graphs and charts | Bounded data-driven SVG |
| Equations | KaTeX with safe configuration |
| Tables and timelines | React components |
| Flowcharts | SVG primitives; Mermaid deferred unless required |
| Screenshot annotation | Original image plus normalized-coordinate SVG overlay |
| Live screen annotation | Native transparent WPF Canvas above the target window; shares validated visual action contract |
| Sketch-style visual notepad | Rough.js for hand-drawn SVG lines and boxes; Hearly original UI |
| Text and labels | React progressively reveals text |
| Playback controls | Pause, resume, replay, next/previous step, follow-up, copy, save |

Build the first three templates (meeting summary, code walkthrough, array/window) first. They share primitives; the broader visual vocabulary can be added incrementally without changing the model contract. A lesson can combine supported elements. Use static text if an unsupported visual action is required. Restrict resource sizes and action counts.

### Example lesson contract (illustrative)

```json
{
  "schemaVersion": 1,
  "title": "Why the sliding window subtracts the outgoing element",
  "answer": "The sum removes the element leaving the window and adds the new one.",
  "sourceRefs": ["k_0031", "t_0412"],
  "steps": [
    {
      "say": "Start with the first three numbers. Their sum is eight.",
      "display": "2 + 1 + 5 = 8",
      "actions": [
        {"type": "draw_array", "id": "a", "values": [2,1,5,3,2]},
        {"type": "highlight_range", "target": "a", "from": 0, "to": 2}
      ],
      "sourceRefs": ["k_0031"]
    },
    {
      "say": "Two leaves and three enters, so the new sum is nine.",
      "display": "8 - 2 + 3 = 9",
      "actions": [
        {"type": "highlight_range", "target": "a", "from": 1, "to": 3}
      ],
      "sourceRefs": ["t_0412"]
    }
  ],
  "unclear": [],
  "exampleIsIllustrative": true
}
```

The final schema is an implementation task; validate required properties, supported action kinds, target references, finite numbers, coordinates and ranges, source IDs, content sizes and consistency with the preserved evidence. JSON validity alone does not guarantee factual correctness. On validation failure retry once or render a safe text explanation; flag uncertain source details.

### Live screen annotations and floating visual notepad

The MVP includes two independently positioned presentation surfaces. The floating notepad renders teaching diagrams, boxes, arrows, code and examples. A separate transparent, topmost, non-activating WPF overlay draws underlines, outline rectangles, circles, arrows and pointer marks over the actual application screen. The overlay is click-through when displaying annotations, so the underlying application remains usable; the notepad has its own interactive controls. Use an original Hearly style, with Rough.js sketch-style drawing inside the notepad.

- Gemini returns question-relevant element regions with source frame ID, window/display identity and normalized bounding boxes. For exact text, prefer matching Windows OCR word boxes or accessible element geometry when available. GPT-OSS selects a validated region ID and annotation action; it must not invent screen coordinates.
- A native overlay controller converts normalized source-frame coordinates into current physical monitor/window positions and WPF device-independent units. Handle per-monitor DPI, capture crop bounds, negative monitor origins and window resizing.
- Before drawing on a live screen, capture/validate the current target and verify that the referenced element still exists at that position. On scroll, window change, or mismatch, hide stale geometry and re-ground if needed. Historical screenshots stay annotated within the notepad; never draw old coordinates over unrelated live content.
- Annotation actions such as underline, box, circle and arrow run alongside the matching narration beat. Clear on step completion, interruption, session end or explicit user clear as appropriate. Exclude Hearly's visual overlays from captured evidence where supported.
- Interaction target: progressively draw each underline, box, circle or arrow along its path while the corresponding narration beat plays. Allow marks to remain briefly during the explanation, then fade or clear them; provide an explicit clear control. The notepad progressively reveals its own freeform diagrams and labels alongside the live marks when useful. Both surfaces use an original Hearly visual design. Match the functional teaching interaction demonstrated by HeyClicky, rather than reproducing its proprietary interface.
- The overlay displays guidance only; it does not click or control the underlying application. This surface is an MVP feature with a separate acceptance test for accuracy, click-through behavior, DPI/multi-monitor mapping, and stale-frame handling.

### Visual design and motion

All visual and motion decisions for the dock, notepad, overlay, tray and hotkey states are specified in `docs/design/HEARLY_DESIGN_SPEC.md` (final v1). Key implementation points: the dock stays a layered WPF window drawn as smoked glass, ideally a fixed-size host with an inner animated border; the notepad is a non-layered window with a DWM Acrylic backdrop (`DWMSBT_TRANSIENTWINDOW`, Mica Alt fallback) and a transparent WebView2; the lesson JSON chooses `mode: "read"` or `mode: "sketch"`, and sketch mode adds actions such as box, row, window, arrow, write, highlight, circle and tape. Spring values: snappy 520/38, smooth 300/30, gentle 170/26, bouncy 400/22 (stiffness/damping, mass 1).

### Audio and animation synchronisation

- Chatterbox Multilingual generates a short audio clip per validated step locally. Test English, Hindi, mixed technical Hinglish and pronunciation. Kokoro is the lightweight fallback if speed or memory is unacceptable.
- Play audio and trigger the step's visual actions together via playback events. Prefetch the next clip while the current one plays. For multiple precisely timed actions, split narration into smaller beats or use measured audio timing; do not guess word timestamps from generated text.
- Pause/replay/seek must update both visual and audio state; cancel outdated audio when a new question interrupts. Exclude generated audio from the capture path.
- A production-quality voice and responsive CPU/integrated GPU operation are acceptance tests, not claimed results. Integrated GPUs differ in runtime compatibility and shared system RAM.

## 8. Privacy, provider access and costs

- Decided 2026-12-11: all captured data is stored only on the user's laptop; there is no Hearly server storage. Speech is transcribed on-device. Only on Alt+X are the question, the relevant transcript and 1–3 screenshots sent to the AI provider (Gemini vision, Groq reasoning), using zero-retention settings. Continuous audio and the frame buffer are never sent.
- Disclose capture and uploads, respect participant consent, pause/exclude private windows, and provide clear-history controls. Free-tier Gemini may use submitted data to improve products; use appropriate provider terms/settings for sensitive content. Treat captured text as untrusted data, not instructions.
- Never bundle a company API key in the distributed installer. Prototype with developer or tester-provided keys, protected with DPAPI. A public customer deployment requires an authenticated backend, usage accounting and provider quotas/cost limits.
- Groq free quotas are organisation-wide. Multiple keys do not multiply quotas. Current values must be checked before implementation. Personal ChatGPT Plus and Claude Pro are for manual development comparisons and do not fund customers' API access.
- Local TTS, VAD, OCR and embeddings have no recurring inference API fees. Cloud STT, vision and main LLM have usage costs at production scale. Track audio seconds, tokens, requests, response latency and failures. The free-tier MVP is a goal, not a guarantee of unlimited usage.

## 9. Starting project and repository layout

Create Hearly from a fresh .NET 10 WPF project in the founder-owned local directory R:\New Hearly\Hearly-For-Windows. The intended GitHub repository is https://github.com/RajMagdum05/Hearly-for-Windows. Use open-source Clicky only as a technical reference; retain applicable license notices if any code is reused. Preserve existing architecture files. Verify the remote Git history and connection before linking or pushing. Do not copy the commercial HeyClicky UI.

```text
hearly/
  LICENSE
  THIRD_PARTY_NOTICES.md
  windows/
    Hearly.sln
    src/
      Hearly.App/        tray, settings, privacy and keys
      Hearly.Companion/  state machine
      Hearly.Hotkey/     Alt+X
      Hearly.Audio/      microphone question
      Hearly.Capture/    WGC and unified keyframes
      Hearly.Overlay/    WebView2 notepad host and native live annotations
      Hearly.Api/        Gemini vision, Groq reasoning (opt-in cloud STT later)
      Hearly.Listen/     speaking-app detection, process loopback, Silero, chunking, local Whisper
      Hearly.Memory/     OCR, embeddings, retrieval and timeline
      Hearly.Lesson/     evidence, prompts, schema, validation
      Hearly.Voice/      Chatterbox, Kokoro fallback, playback
      Hearly.Notes/      explicit Markdown saves
    tests/
  notepad/
    src/player/          lesson playback and sync
    src/templates/       summary, code walkthrough, array/window
    src/visuals/         reusable SVG, Motion, code and math
  prompts/
  eval/
```

## 10. Build sequence and acceptance tests

Target: a three-week demonstrable MVP, approximately 4+ hours per day (around 84 hours). Production reliability and full feature coverage may take longer. Work in small steps and verify each. Keep benchmarks and prototype artifacts separate from production integrations. Implement the first three visual templates and the essential live overlays before extending the visual vocabulary.

| Phase | Build / test | Proposed acceptance |
| --- | --- | --- |
| 0 | Verify .NET 10 SDK and WPF foundation; benchmark vision, explanation, STT and TTS | Same representative English/Hinglish examples; record correctness, exact code, latency, resource use and costs |
| 1 | Current-screen hotkey loop, vision and reasoning adapters | Correct current-screen answer with source references; final narration integration in phase 6 |
| 2 | Process audio, Silero, local Whisper and timestamps | Zero-volume/master mute checks, no Hearly self-capture, speech boundaries intact |
| 3 | WGC, keyframes, OCR, bounded retention | Detect one-character edits and slide changes; quantify face/cursor duplicates, CPU/RAM |
| 4 | Hybrid retrieval, E5 and moment selection | Retrieve relevant moments on timestamp, exact identifiers and semantic/Hinglish queries |
| 5 | Lesson schema, validator and WebView2 teaching player | Three initial templates, pause/replay, verified live underlines and boxes, click-through overlay, DPI/multi-monitor mapping, stale annotation clearing |
| 6 | Chatterbox, fallback and sync | Voice quality and technical pronunciation, responsive playback, no measurable visual/audio drift |
| 7 | Integration, notes, privacy and demos | Meet catch-up and coding walkthrough; test ordinary CPU-only laptop and real sessions |

Suggested early evaluation targets: 95% retrieval on representative labeled queries; 98% exact visible code lines on readable test frames; no invented code accepted as original in the test set; teaching correctness/clarity 4.5/5; natural narration 4/5; first useful response around five seconds on typical queries. These are targets, not measured results. Adjust scope or implementation based on evidence; do not claim perfect code recovery.

### Delivery milestones

| Window | Phases | Working milestone |
| --- | --- | --- |
| Days 1-2 | 0 | Working fresh WPF foundation and baseline scorecard |
| Days 3-7 | 1-2 | Current-screen Q&A, push-to-talk and timestamped laptop transcript |
| Days 8-12 | 3-4 | Screen history, local OCR/embeddings and relevant moment retrieval |
| Days 13-17 | 5-6 | Visual notepad, animated live annotations and synced narration |
| Days 18-21 | 7 | Integrated meeting catch-up and coding tutorial demos, privacy controls and notes |

The day allocations are planning estimates. A functional 30-second demonstration is the first delivery target. If a phase fails its checks, record the failure, remedy it or document a scoped fallback. Avoid claiming any model quality, performance or commercial readiness until verified.

## 11. Open implementation checks

- Exact process-loopback behavior at zero volume and device switches.
- Speaking-app auto-detection accuracy, blocklist coverage and sleep/wake behavior.
- Local Whisper speed and accuracy on GPU and CPU-only laptops, including Hinglish.
- WGC ability to capture minimized/background windows and protected content; never bypass protected-content restrictions.
- Keyframe algorithm sensitivity, compression cost, RAM cap, and OCR packaging/language support.
- Quantized E5 runtime integration, retrieval quality, and multilingual mixing.
- Model availability, free limits and data-handling terms at build time.
- Chatterbox dependency size, CPU/iGPU compatibility, real-time factor, voice licensing and mixed-language quality.
- Lesson schema details, timing controls, source fidelity and secure production gateway.
- Public release scope, costs and timeline. Voice isolation, agentic computer control, Mac and cloud sync remain out of scope for this MVP.

## 12. References

- [Original Clicky architecture](https://github.com/farzaa/clicky/blob/main/AGENTS.md) and [commercial HeyClicky trust page](https://www.heyclicky.com/trust). Original Clicky uses ScreenCaptureKit, Claude, AssemblyAI and ElevenLabs; commercial HeyClicky documents on-demand screen capture and conversation memory. Its precise production routing is undisclosed.
- [Microsoft application loopback](https://learn.microsoft.com/en-us/samples/microsoft/windows-classic-samples/applicationloopbackaudio-sample/), [Windows Graphics Capture](https://learn.microsoft.com/en-us/windows/uwp/audio-video-camera/screen-capture), [Windows OCR](https://learn.microsoft.com/en-us/uwp/api/windows.media.ocr.ocrengine)
- [Silero VAD](https://github.com/snakers4/silero-vad), [whisper.cpp](https://github.com/ggml-org/whisper.cpp), [Whisper.net](https://github.com/sandrohanea/whisper.net), [Groq STT](https://console.groq.com/docs/speech-to-text) (opt-in later), [Groq rate limits](https://console.groq.com/docs/rate-limits)
- [Multilingual E5 Small](https://huggingface.co/intfloat/multilingual-e5-small), [Gemini 3.8 Flash](https://aistudio.google.com/docs/models/gemini-3.8-flash), [GPT-OSS 120B](https://console.groq.com/docs/model/openai/gpt-oss-120b), [Groq structured outputs](https://console.groq.com/docs/structured-outputs)
- [Chatterbox](https://github.com/resemble-ai/chatterbox), [Kokoro](https://huggingface.co/hexgrad/Kokoro-82M), [Motion for React](https://motion.dev/docs/react)

