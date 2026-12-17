# Hearly — Audio-first MVP execution plan

Current implementation and verification are tracked in [development status](../DEVELOPMENT_STATUS.md). This document retains its original design and planning context.

Updated 2026-12-10. This is the proposed working implementation plan for the founder's audio-first direction. It takes precedence over the screenshot-first execution sequence in older plans; the full architecture is retained as the later roadmap. Do not change agreed model choices without evidence and a founder decision.

## 1. Product outcome and scope
Demo: a user explicitly starts audio memory, plays a coding lecture, and asks via Alt+X: "Explain what the teacher meant by sliding window." Hearly transcribes the question (or accepts typed text), retrieves the lecture's relevant transcript and timestamps, explains why it works, displays a simple animated visual, narrates in sync, and answers a follow-up. The user can pause/stop capture, clear history and cancel a lesson. The first MVP must work without screen images or vision models. When the answer depends on unseen visual content, say that screen context is not available. Do not pretend to see code or draw on a real application. Notepad visuals are allowed, real-screen annotations are deferred.

Architecture: opt-in computer audio session -> active playback-source discovery -> per-process WASAPI loopback -> PCM normalization -> VAD -> speech chunks -> STT -> timestamped bounded local transcript memory. Separately, Alt+X microphone or text -> question text -> retrieve evidence + bounded conversation -> GPT-OSS -> validated structured lesson -> notepad / voice / synchronized actions.

Cloud-processing decision: the agreed prototype uses Groq STT and GPT-OSS; audio upload and retrieved text transmission must be explicit and consented. Raw audio is transient RAM, not a saved recording. Local memory is bounded by time and size; no claim of fully offline operation while cloud providers are used.

## 2. Working method — sequential engineering plus teaching research
The founder explicitly chose one engineering sequence, not separate Codex and Claude development tracks. Work through ONE component at a time together: explain the concept and current source, agree a small acceptance test, reuse suitable existing code, build, test on the real desktop or with a fixture, and review the result before proceeding. Codex and Claude are interchangeable engineering collaborators; hand a narrowly scoped task to either, not two simultaneous competing implementations. The founder learns and approves changes with the collaborators. The role names in the gate descriptions below identify useful expertise, not separate schedules or independent task queues.

One separate optional research track is LLM intelligence and explanation quality: the founder studies how Hearly teaches, creates gold questions/explanations, evaluates prompts/models and designs useful visual explanations. It can progress independently with sample transcripts. Do not let it block building the audio-first infrastructure or silently alter the agreed models.

Engineering order: (1) basic app, (2) user question capture and transcription, (3) automatic playback source discovery, (4) machine audio capture, (5) VAD/chunking/STT/transcript memory, (6) relevant transcript retrieval, (7) structured LLM answer integration, (8) visual teaching + narration and synchronized playback. Questions should be answerable without manually selecting an app; background capture remains consented, visible and stoppable. Screenshots are deferred.

For each step: Understand -> Inspect/reuse -> Implement -> Test -> Review, then next. One owner edits a shared file at a time. Reuse existing notepad and native projects; no duplicate apps. Use focused commits with founder direction and record actual verification and blockers.

## 3. Reuse before writing code
Local repos: R:\New Hearly\Clicky-Reference (mesomya/clicky-windows d6539242fff5c70496f6bab8fac944ba123ae98b); R:\New Hearly\Clicky-WPF-Reference (emreyilmaz46/clicky_windows 74dbbbe50c3786b5337ebdf27f9c4c6509a9cd07). Original farzaa/clicky is MIT but macOS; current official commercial HeyClicky is not this source. Read licenses, retain attribution/THIRD_PARTY_NOTICES.md, document adapted paths/commits, test dependencies, keep Hearly original identity. No wholesale proprietary UI reproduction or unrelated AI provider copying.

| Need | Existing reusable code / library | Decision |
| --- | --- | --- |
| App lifecycle/preferences | mesomya Program.cs, ClickySettings.cs, Ui/TrayIconManager.cs; HearlySettings.cs, ShowPanelSignal.cs | already adapted; verify real desktop before expanding |
| Listening, processing | WPF OverlayWindow.xaml.cs; Hearly ClickyMotion.cs | already adapted; original graphic identity |
| Alt+X input and question microphone | Hearly.Hotkey, Hearly.Audio; review mesomya Hotkey/GlobalPushToTalkShortcutMonitor.cs and Audio/BuddyDictationManager.cs | keep existing tested chord behavior; avoid general key hooks if not needed |
| Actual computer audio | Hearly.Listen ProcessLoopbackCapture.cs, SessionAudioMonitor.cs | keep tested process loopback; add Core Audio active-session discovery, not a rewrite; explicit opt-in, visible source(s), exclude Hearly |
| PCM and STT | mesomya Audio/BuddyAudioConversionSupport.cs, BuddyTranscriptionProvider.cs; WPF Services/AudioCaptureService.cs | adapt compatible mono/resample and provider boundary; verify samples, do not import unrelated credentials/services |
| Speech segmentation | existing planned Silero VAD via ONNX Runtime (CPU) | benchmark and test padding, silence, noise, pauses |
| Transcription | existing planned Groq Whisper Large V3 Turbo | same provider for question and background with separate priorities; evaluate local Whisper from reference as future offline fallback only |
| Memory / retrieval | bounded RAM, timestamp + keyword + local multilingual E5-small ONNX embeddings | start time/keyword, add semantics after baseline; do not build custom ML model |
| LLM | existing planned GPT-OSS 120B via Groq | validate quality/cost/latency using real fixtures, structured messages, no fine-tuning initially |
| Visuals | existing notepad React/Vite/TypeScript, Motion, SVG, lesson schema/fixtures; Rough.js, KaTeX, Shiki as needed | extend current renderer, don't create a second app or renderer |
| TTS | existing planned Chatterbox Multilingual; Kokoro 82M fallback | verify CPU and Hinglish, benchmark first; reference EdgeTtsClient.cs only as playback/streaming design reference, do not silently adopt unofficial backend |
| Screenshot/real screen pointing | Clicky Capture/CompanionScreenCaptureUtility.cs, Ui/OverlayWindow.cs, Native/NativeMethods.cs, WPF Helpers/CoordinateHelper.cs | later; NOT on audio-first critical path |

## 4. Sequential work packages and checkpoints
Proposed schedule: 10-14 focused development days to first integrated demo, not a delivery guarantee. Day labels are sequencing targets; gates decide when to advance. Use real tests before marking done.

### Gate A — Native foundation (Day 1)
Codex: finish real launch on the user's interactive desktop. Close only old test instance with permission. Verify tray, right-edge badge, hover/click, saved preferences, three Alt+X gestures (tap type, hold 200ms speak/release, double tap hands-free/stop), cancellation, focus and duplicate launch. No screenshot required. Verify actual microphone and no microphone on text input. Keep audio indicators truthful. Current build succeeded; 35 app + 7 audio + 11 session + 18 native audio tests passed; physical UI and native hotkey registration remain blocked by old instance 5032 at last check. Re-check current process before action.
Claude: run existing notepad tests/build, retain existing simulated fixtures/reducer, show one original lesson preview, identify schema gaps rather than duplicating native shell.
Founder: play both previews and choose lesson interaction: readable explanation first, then visuals, narration, follow-ups. Define visual style examples using own content.
Exit: visible dock + actual keyboard/mic interaction; mock notepad independently runs. No fake answers marked real.

### Gate B — Audio capture and question transcription (Days 2-3)
Codex B1: enumerate active Windows render audio sessions via Core Audio, identify process/start identity, rank actual audible sources; capture only authorized session scope. For first MVP auto-select a single clearly active allowed source; ambiguous simultaneous sources report current attribution and request only when necessary, never silently record unrelated apps. Explicit session start, pause, stop, clear and source indicator. Test YouTube browser, meeting app, headphones, silent/muted, source switch, process exit, multiple sources, Hearly self-playback exclusion.
B2: per-source bounded PCM queue (do not block capture thread), normalize PCM to 16kHz mono using reviewed reference utility; preserve discontinuity markers, monotonic timing. Silero speech gating local CPU; pre-roll, padding, ~15-20 second target chunks split on pauses with small overlap and hard limits. Verify no speech in silence/music-only fixture where appropriate; no clipped first/last words. Drop and report gaps under overload.
B3: implement testable STT adapter and fake provider; use same client for background and user question, prioritize question requests and cancel stale work; retry bounded, rate limits, timeout. Verify prerecorded consented English and Hinglish clips before live processing, compare exact words and timings. No API key in repo. Send audio to Groq only with agreed consent. No persistent raw PCM. Exit: user question returns a real transcript; allowed lecture audio returns ordered timestamped speech chunks.
Claude: build reusable primitives (text, boxes, arrows, highlights, arrays, step transitions), test fixture-driven changes and unsupported action handling; do not depend on live STT.
Founder: create 10-15 real question examples from *your own/consented* lecture transcripts, capture exact quote/timestamp and the best explanation; rate STT output for code terms and Hinglish. Mark questions answerable versus requiring screenshot.

### Gate C — Memory and exact retrieval (Days 4-5)
Codex C1: bounded RAM transcript store per session with stable chunk IDs, sourceId, source label, start/end UTC + session-relative ms, original transcript, language, gap/confidence metadata when actually available. Four-hour TTL is existing maximum; cap bytes/count, clear on quit/sleep/user request, delete/pause semantics. No screenshot fields. Test ordering, overlaps/dedup, source separation, eviction, cancellation and empty memory.
C2: retrieval baseline: query + recent conversation + time/source filters + lexical relevance, neighbor chunks, top-k budget. Then local E5 embeddings (prefix rules, CPU), hybrid rank, compare against lexical on labeled evidence. Never call the LLM with all historical transcripts. Distinguish no evidence, ambiguous source, follow-up and general knowledge. Return exact chunk references and original text; no invented timestamps. Tune on founder dataset, not held-out test examples.
Claude: implement evidence/source chips and read/sketch modes from fixture IDs; teach step-wise playback and accessibility, no real capture.
Founder: label expected relevant chunk(s) for 20-30 questions (include distractors, "what he said 2 minutes ago", follow-up, no matching transcript). Score retrieval hit@k and evidence quality; specify what counts as exact and when Hearly should ask a clarification.
Exit: baseline and hybrid compared, target hit@5 >= 90% on small held-out answerable set (proposed target, not measured), no false claims when evidence unavailable.

### Gate D — Teaching brain (Days 6-8)
Founder leads: develop teaching playbook, not just prompt tricks. Start with 5 types: definition, mechanism, why, step-by-step algorithm, comparison; use the preferred conversational explanation structure: direct answer -> mental model/example -> stepwise visuals -> short recap/check-understanding. Decide how to switch depth, when visual is useful, how to say uncertainty. Create >= 10 gold lessons and a held-out test set, compare baseline GPT-OSS and manual alternative model answers blind; revise prompts and examples from failures. Avoid premature fine-tuning.
Codex: agree the shared contract with Claude; build actual GPT-OSS API adapter, prompt template supplied by founder, source-grounded evidence, bounded conversation memory, cancellation/request ID. Validate output with versioned JSON schema; reject invalid or unsupported actions, retry once with bounded repair, fall back to a truthful text answer. Treat transcripts as untrusted content, not instructions. Separate quoted evidence from invented teaching examples. Track latency, usage and failures. No vision or image calls.
Claude: align the schema consumer, fixture tests, robust readable/visual layouts, rendering of supported instructions, no arbitrary model-generated JavaScript/HTML.
Exit: 10+ held-out lessons evaluated for factual correctness, grounding, teaching clarity, visual usefulness and schema validity. Proposed target >= 90% valid structured responses and zero fabricated source IDs in sample; exact quality judged by founder, no claim of parity with HeyClicky's private models.

### Gate E — Voice and visualization (Days 8-11)
Claude: benchmark local Chatterbox Multilingual and Kokoro on CPU (and GPU when available). Implement step-level synthesis/voice playback prototype; use real timestamps from playback/audio durations, not guessed reading time. Queue next clip, interrupt on cancel, pause/resume, replay, seek/step navigation, playback speed if supported. One canonical clock drives visuals; no drift accumulation. Test offline voice with technical English/Hinglish, not just short English. Keep TTS via shared host contract; native audio owner integrates playback. No feedback into background audio; Hearly process excluded. If local models miss ordinary-laptop latency/quality goals, report measured results and ask founder before choosing another provider.
Codex: embed existing notepad via agreed WebView2 host, restricted message bridge, session evidence and validated events, native tray/foreground and cancel integration. Protect secrets from JS. Connect voice service to host; ensure playback doesn't become lecture memory.
Founder: review 10 lessons with narration, rate teaching usefulness, visual timing and voice pronunciation; compare read vs sketch modes, remove decorative animations that don't teach.
Exit: full lesson with real voice and synchronized visuals, follow-up, cancel/stop and reopen, no UI freeze or repeated stale responses.

### Gate F — End-to-end product (Days 12-14)
Codex: fresh start/quit, CPU-only performance, memory/retention, multiple audio sources, switching apps, provider errors, no-network fallback, privacy permissions; telemetry only local timing counters, no accidental transcript upload. Test 20 min lecture and follow-up; build/package.
Claude: end-to-end lesson fixtures and error states, visual polish, accessibility/reduced motion, long lesson performance and regression suite.
Founder: run the full demo without coaching: start session, play real/consented lecture, ask question, get relevant answer with visual + voice, follow-up, pause/clear. Keep a bug/quality log and prioritize P0 launch/capture issues, P1 wrong answers or evidence, then P2 polish. Record demo only after consent. No screenshot feature until audio-first end-to-end acceptance.

## 5. Shared contracts and handoffs
Schemas are proposals until reviewed; existing notepad/src/contract/types.ts and lesson/schema.ts are the starting point and must not be discarded. Store agreed shared version + fixtures in a shared contracts folder; Codex owns schema edits, Claude reviews.
- TranscriptChunk: sessionId, chunkId, sourceId, sourceLabel, startMs, endMs, text, language?, gap?; stable ID even when indexed.
- QuestionRequest: requestId, conversationId, inputType, text (real transcript or typed), context metadata, previous request ID, createdAt. Never send raw audio into the renderer.
- Evidence: chunkId, source label, exact text, start/end; rank separately. Context bundle is bounded by token budget.
- Lesson: version, requestId, directAnswer, mode, steps[{id, displayText, spokenText, actions, sourceIds}], explicit uncertainty/insufficientEvidence. Reconcile with existing schema before implementation. Validated action primitives only.
- Playback: requestId, stepId, state, elapsedMs, durationMs; progress events follow actual playing audio. Stale request IDs ignored. Cancel -> stop all work and keep previous completed lesson.

Every task ticket: purpose, owner, inputs, expected outputs, reusable source paths, files allowed, tests, acceptance criteria, blockers. Each handoff: changed file list, commit/diff, commands, actual test outputs, limitations and the exact next dependency. No claims of testing by simply building or of AI quality from mocked data.

## 6. Founder scorecard and learning rhythm
A simple evaluation table: question | exact source IDs/time | ideal answer | model answer | factual/grounded (0-5) | clarity (0-5) | teaching structure (0-5) | visual usefulness (0-5) | narration/timing (0-5) | latency | failure | fix. Record unsupported screenshot-dependent questions separately. Use held-out examples and actual elapsed time. Check same question across versions. No arbitrary model code execution.
Morning: founder sets one quality goal and gives Codex/Claude one bounded task each. Midday: agents report tests and blockers. Evening: founder reviews one working end-to-end or isolated demo, accepts only verified changes, updates tracker. Use fixtures so lanes can progress while capture is incomplete.
First actual next tasks: Codex A (launch/physical shortcut verification), then B1 discovery; Claude A (check current notepad and expand primitive renderer); founder A/B (collect 10 real transcript/question/gold-answer cases and draft rubric). Do not start isolated screenshot/vision research in this sprint.

### Source detection checkpoint - 2026-12-10
- `AudioSessionDiscovery` scans active Windows render devices and active audio sessions read-only, maps a single-process session to PID plus process start time, excludes Hearly, and reports the session meter when exposed. An open silent session is shown as active with no measurable sound.
- The capsule session card refreshes every 1.5 seconds. One detected app is selected as a candidate; multiple apps require a manual choice. Capture still starts only through Start session. A source that exits is cleared. The picker now lists detected active audio sources.
- Full solution build and six test suites passed. UI tests cover silent source, two sources, expiry; the native probe listed NVIDIA Broadcast as an active silent session across two Windows output devices.
- The tool process's synthetic tone was not exposed as an audio session, so audible-session discovery and master/app volume zero still require a live desktop test. No system audio was saved or sent for transcription in this step.
- The earlier STT checkpoint describes an explicit consent prompt, but the currently running testing variant has an ElevenLabs-first provider preference and bypasses that prompt. Reconcile that before a production release.

### Automatic capture correction - 2026-12-10
- Founder clarified that background playback capture should start automatically without a per-app selection or Start action. Hearly now opens one local process-loopback worker per detected active playback app, including silent-but-active sessions, and stops workers when the playback session disappears. All detected apps are included, so two simultaneous sources require no picker. The app never uploads background audio in this stage.
- The session card and tray show capture status. Stop/Pause suspends automatic capture; Resume restarts discovery. The chooser is hidden from the ordinary UI. Capture failures stay visible and do not cause retry loops until the app stream restarts or the user resumes.
- This is live PCM capture with aggregate peak/frame counters only. PCM is not stored, chunked or transcribed yet. Do not describe it as durable transcript memory.
- Native volume-zero and multiple-app desktop checks remain pending. The earlier detection checkpoint's manual-choice behavior is superseded by this correction.

### Transcript retention checkpoint - 2026-12-10
- Founder clarified that raw playback audio must never be stored; only its transcript should remain on the user's laptop, for a rolling six-hour window. `LocalTranscriptStore` uses `%LOCALAPPDATA%\Hearly\Transcripts` and per-chunk JSON containing source identity, UTC start/end and text. Expiry is calculated from the original chunk start. Reads reject expired content, and startup plus a 30-second cleanup timer remove expired files and abandoned temporary writes. If the app is closed, deletion resumes on launch.
- `PlaybackChunkBuffer` converts stereo 44.1 kHz capture to mono 16 kHz PCM in bounded 20-second chunks; silence is skipped, a gap or stop discards partial audio. `BackgroundTranscriptPipeline` accepts an explicitly configured `IAudioTranscriber`, has one worker and an eight-chunk bounded queue, and clears owned PCM on completion, failure, cancellation and queue overflow. No WAV or PCM files are written by these components. Basic energy filtering is not speech recognition or VAD.
- Build and app fixture tests passed: downsampling, silent chunk rejection, returned text persisted, PCM cleared, reopen, six-hour boundary deletion, and late expired writes rejected. No real background STT calls made. Automatic live capture still uses metrics-only mode until the background STT provider is selected and connected. Existing user-question STT remains unchanged. Live playback, multi-source and zero-volume testing remains outstanding.


### Implementation checkpoint - 2026-12-10
- Native foundation: all six automated suites passed; founder confirmed all six live interactions.
- Question STT 2.1: added `IAudioTranscriber` and `GroqTranscriber` in windows/src/Hearly.Audio/GroqTranscriber.cs. The provider boundary follows the interchangeable-provider approach inspected in Clicky-Reference/src/Clicky/Audio/BuddyTranscriptionProvider.cs; the Groq WAV adapter is newly implemented.
- Existing 16 kHz mono signed 16-bit PCM is wrapped as an in-memory WAV, sent via the Groq transcription endpoint using whisper-large-v3-turbo, and parsed into text. Silence/invalid PCM is rejected, 60-second capture limit preserved, 30-second request timeout, no automatic retries, no files or transcript logging.
- Full solution built without errors/warnings; audio suite and simulated HTTP checks passed, including multipart format, byte integrity, error handling and cancellation. No microphone capture or external API requests were performed. API credentials were not configured in the execution environment. Real STT latency and accuracy remain unmeasured.
- Next 2.2: integrate the adapter with the existing microphone question lifecycle, with explicit cloud-audio consent and secure API key configuration. Leave the existing user-facing foundation intact until integration. Do not turn on background audio uploads yet.

### Question STT 2.2 checkpoint
- Wired the existing hold/release, hands-free stop and 60-second automatic submission path to GroqTranscriber. The microphone is stopped and disposed before sending a request.
- First cloud voice submission each launch asks explicit permission to send the current and subsequent spoken questions to Groq until quit. Declining discards the recording. Missing credentials prevent any request. Typed questions and background capture remain independent.
- GROQ_API_KEY is read from the process or Windows user environment. No key is embedded, logged or written by Hearly.
- Added distinct Transcribing state and visible status details. Successful transcript becomes the user question in the existing bounded conversation; responses remain explicitly simulated. Cancellation, replacement and quit invalidate pending requests; raw audio arrays are cleared on exit paths.
- Solution build and app/audio fixture tests passed (including stale completion, pre-cancelled request, audio clearing and compact state). Latest verification build is windows/src/Hearly.App/bin/verify-stt-integration/Debug/net10.0-windows/Hearly.App.exe. Older foundation process remains running. Real Groq consent, credential and latency/accuracy verification pending.
