# 3) Hearly — End-to-End Flow & Beta Readiness

**Current execution addendum:** read [chat 3's sequential handoff](../Execution%20Plan/03-CHAT-3-INTEGRATION.md) and the shared status first. Start with M0 baseline/contracts when the founder starts the task. Preserve this original brief as background.

Read [shared context](COMMON_CONTEXT.md) first. This chat owns the complete Windows experience and the engineering checkpoint that connects the other technical workstreams.

## Start here

Treat this as a context handoff. First acknowledge the scope, summarize the current integration gap, and identify one proposed milestone. Wait for the founder's next task before modifying code, downloading dependencies, launching apps, recording audio, sending external requests, or starting resource-intensive tests.

Use current source and dated verification records to establish what is working. A successful build, an implemented class, a fixture test, and a live user acceptance test provide different evidence.

## Evidence coverage

This handoff was reconstructed on 18 December 2026 from the inherited conversation, supplied summaries of earlier Hearly discussions, and current files read in this pass. Separate full chat histories were unavailable. A read-only ChatGPT history listing failed with Codex app tool request failed, error -32000. Chat IDs and missing discussions were not invented.

Earlier relevant titles include App Foundation, Track 1 - Audio, Hearly Architecture testing, Review MVP Build Plan, Animation and Explanation Engine, and the project organization and dependency-migration discussion. These identify history to revisit when chat access returns.

The parent also retrieved dated Personal Context summaries covering 11–12 December. Those summaries are identified below as historical evidence rather than fresh tests or full original chat text.

## Ownership

- Startup, capsule, tray, settings, hotkeys, permissions, and question lifecycle.
- Audio and screenshot integration, local history, and evidence handoff.
- Connecting retrieval, explanation planning, narration, and visual playback.
- Follow-ups, cancellation, source switching, cleanup, and resource behavior.
- Runtime packaging, installation, clean-machine acceptance, beta readiness, and publication coordination.
- A short daily milestone view with owner chat, dependencies, pass condition, observed result, and next step.

Chat 1 owns teaching, the drawing contract, renderer behavior, and speech/animation timing. Chat 2 owns evidence selection and retrieval evaluation. Chat 3 coordinates their interface and application-wide routing. Chat 4 owns product decisions. Chat 5 needs approved release facts. Chat 6 needs measured usage. Chat 7 needs milestones and budget inputs.

## Product intent and working style

Hearly is a Windows teaching assistant. Press Alt+X and ask about a missed lecture step, something visible, an earlier discussion, or a general question. The explanation should answer the exact confusion, use the available source values, and teach through short connected steps.

The desired product uses one flow rather than separate meeting and learning modes. Three broad evidence paths matter, screenshots plus transcript, transcript only, and question only. Live marks require a verified visible target. A temporary notepad should carry worked examples and diagrams when targets are off-screen or moving. Replay and follow-up behavior belong to the intended experience.

The user prefers compact premium overlay UI and requested a middle-right capsule opening left. Older foundation and test references include top-center placement. Inspect the current design before resolving that discrepancy.

Build one agreed milestone at a time, explain it simply, verify the normal entry point, and report pass/fail with observed limits. The founder wants automatic behavior after source permissions and repeatedly stresses avoiding disruption to other laptop programs.

## Decision history

| Period | Progression | Interpretation |
|---|---|---|
| 8–10 December | Voice isolation was deprioritized. The near-term product became teaching from recent audio context. Screenshots were initially postponed. | Preserve the teaching goal. Earlier isolation/enrollment material is historical background. |
| 10 December | Foundation work covered capsule, tray, hotkeys, single instance, and relaunch. Six tests were reported as passed. | Earlier observations do not establish current beta acceptance. |
| 11–12 December | Local STT moved to Faster-Whisper/CTranslate2 CPU INT8, English Base and Hindi/Hinglish Swift. Process loopback, VAD, chunks, timestamps, language routing, and raw-audio clearing were developed. | Check current source and provider preferences. Microphone STT is configurable. |
| 11–12 December observations | Dated summaries report zero-volume capture, NVIDIA Broadcast exclusion, and lecture selection in about 1.92 seconds. One run processed only 2 of 5 chunks by 101 seconds. Recognition mistakes and memory failures were reported. | These establish earlier capability and backlog issues, not a fresh live-performance pass. The then-24-hour transcript policy was later superseded. |
| 13 December onward | Written plan records 48-hour transcripts, five-minute RAM image lifetime, 24-hour unique automatic screenshot archive capped at 256 MiB, and 48-hour OCR. | Recheck source/settings before changes or public claims. Earlier retention examples are historical. |
| 14–16 December | Work expanded to retrieval, explanation contracts, notepad/overlay, speech timing, and launch preparation. | A direct screenshot/transcript explanation request is present in current source. Earlier two-stage vision discussions are alternatives in history. |
| 17 December | Source was grouped under Actual_build with Docs and Local. Model/runtime copies were centralized on R: and verified. Heavy TTS work exposed crashes and paging pressure. | Portable packaging remains pending. Original C-drive model duplicates remain because deletion was denied. |
| 17 December, later | Kokoro ONNX became primary. English/Hindi synthesis passed in Python and through C#. Completed text answers were wired to narration. | Component and running-dependency checks exist. Full live animation integration remains pending. |
| 17–18 December | Snapshot 96e6962 was committed locally. GitHub identified RajMagdum05 but could not access Hearly_HQ. | Publication remains pending in available context. Recheck access and remote history. |
| 18 December | Seven dedicated workstreams were requested. | This is the integration checkpoint. Full histories and sidebar operations are currently blocked. |

## Current implementation

The source root is Hearly-For-Windows/Actual_build/windows/src.

| Area | Present evidence | Acceptance work |
|---|---|---|
| Shell | Hearly.App coordinates MainWindow, tray, hotkeys, settings, permissions, and cancellation. | Repeat visible launch, tray, Alt+X, quit/relaunch, and one-instance behavior on the beta build. |
| Playback audio | Hearly.Listen and Hearly.Audio implement selection, loopback, buffers, VAD, local STT, and transcript storage. | Confirm sustained playback, endpoint volume zero, headphones, source handoff, mixed languages, and resource impact. |
| Microphone | Configured providers and local fallback exist. | Verify the selected runtime provider, terms such as Hearly, cancellation, and errors. |
| Screenshots/OCR | Capture integration, window capture, comparison, history/archive, and Windows OCR exist. | Verify correct approved target, real uniqueness, moving/covered/ambiguous windows, and low-disk behavior. |
| Retrieval | Baseline in Hearly.App/retrival_engine, plus separate replay project. | Evaluate labeled questions and agree evidence fields with the lesson contract. |
| Explanation | ScreenQuestionModels sends selected images, transcript, OCR, question, and prior-topic context to the Responses endpoint. Inspected model constant is gpt-6-sol. | Verify current API route, schema, failures, latency, and model choice before claims. |
| Narration | Kokoro primary, Chatterbox fallback. New questions stop earlier narration. | Assess audible quality and real-flow responsiveness. The fallback remains memory-risky. |
| Animation | Renderer, validator, harness, overlay, and planner prompt exist. | Connect live structured lessons to playback, interruption, follow-up state, and target loss. |

The Windows provider currently returns streamed text. App.ScreenQuestions displays it and submits completed answer text to narration. The standalone planner/renderer has a separate structured lesson flow. The two need one accepted contract and a verified live connection.

## Permissions, capture, and retention

Current App.CapturePermissions creates a setup draft, scans installed applications, seeds suggested defaults, and requires a completed setup marker plus saved choices before CanCapture permits automatic capture. Preserve explicit allow, block, and snooze choices.

Automatic screenshots follow the approved playback source and confirmed speech/transcript intervals. Browser permission covers that browser. Ambiguous source/window evidence should produce unavailable context or clarification.

Raw local audio is intended to stay temporarily in bounded memory and be cleared after processing. Transcript and image history persist locally. Selected question-time data can go to configured external providers under the relevant settings. Verify these facts before privacy copy.

History has used %LOCALAPPDATA%/Hearly. Centralizing Models and Runtimes on R: did not migrate every history file or Windows-managed OCR resource. Screenshot saving can pause under the archive's disk-space guard.

## Centralized dependencies

All paths in this table are under Actual_build.

| Purpose | Path |
|---|---|
| STT models | Models/STT/base and Models/STT/hindi-hinglish |
| Kokoro graph/voices | Models/TTS/kokoro-onnx |
| Chatterbox cache | Models/TTS/huggingface |
| Other assets | Models/Retrieval, Models/VAD, Models/WakeWord |
| STT interpreter | Runtimes/STT |
| Kokoro interpreter | Runtimes/Kokoro |
| Chatterbox environment | Runtimes/TTS and Runtimes/Python311 |

Overrides remain supported. Workers discover the development root. Hearly.App.csproj includes centralized retrieval models and references Hearly.Voice. Reproducible version/setup records and a clean-machine package still need acceptance.

## Recorded verification and limits

The dated reports record zero-warning/error Release compilation, 172 App checks with temporary files on R:, 160 owned local links, and earlier Audio/Listen regression passes. English/Hindi samples passed through both STT workers with an intentionally empty Hugging Face test cache.

The TTS worker and C# adapter returned valid English/Hindi WAV clips using R-drive files. A responsive Release process with a nonzero window handle logged the centralized Kokoro model/runtime and started the R-drive STT worker. Final recorded warm-up was 3.7 seconds. Earlier loading took 9–21 seconds and short synthesis 14–21 seconds under observed load. Audible output and voice quality were not assessed in the automated checks. Current ONNX speech has sentence durations without word-level alignment.

Heavy Chatterbox checks produced a Python crash and Windows error 1455, reporting a too-small paging file. The exact screenshot dialog was not conclusively tied to a PID. The investigation established memory pressure and possible temporary impact on other programs.

A later observation reported approximately 122 MB private memory for Hearly, 1,093 MB for STT, and 205 MB for Kokoro. Overall memory usage was then 85%, with about 2.2 GB available. The speech workers were virtually idle in a short CPU sample. These are dated samples to re-measure.

C: fell to about 160 MB free. An archive-write check hit the intended 512 MiB reserve and passed when temporary files were moved to R:. A later observation showed about 6.5 GB free. The status document retains the earlier low-disk warning, so re-measure before describing the current machine.

Kokoro warms at startup. Chatterbox remains an automatic fallback after the primary fails or times out. Inspected primary timeout is 90 seconds. Its safety on low-memory laptops remains unproven. Avoid several large speech/model workers during routine checks.

Some launches verified a process without visible UI. A later Release used --ask and logged the expected paths. Treat process presence, visible UI, audible output, and a usable complete journey as separate checks.

## Beta and publication

A 23 December 2026 Windows beta was discussed. The current release checklist remains unchecked. Signup, support contact, cohort, and public date are still placeholders in FEEDBACK.md.

The early acceptance journey is install on another Windows laptop, enable a lecture source, press Alt+X, ask about a missed step, and receive a useful grounded explanation. Public footage should match the verified beta build.

Actual_build is a development source folder. A portable distribution needs the Windows runtime, Python dependencies, model files, setup, resource footprint, provider access, and model/license/version records verified on a clean machine. Private credentials remain excluded.

Publication snapshot is Hearly-For-Windows/Local/hq-publish, commit 96e6962, message Organize Hearly HQ and centralize local speech development. It excludes private configuration, weights, runtimes, generated outputs, personal recordings, and local data. Access to RajMagdum05/Hearly_HQ remains unresolved in available context.

## Interface agreements

| Boundary | Responsibility |
|---|---|
| Capture → retrieval | Chat 3 provides timestamped app/session records, permissions, and expiry. Chat 2 selects evidence and reports missing or ambiguous states. |
| Retrieval → explanation | Chats 1/2 agree the evidence contract. Chat 3 verifies the normal request path uses it. |
| Explanation → player | Chat 1 defines validated lesson output. Chat 3 connects the live Windows provider. |
| Voice → timeline | Chat 1 specifies timing. Chat 3 coordinates cancellation, interruption, follow-up state, and playback. |
| Release → marketing | Chat 3 supplies observed build capabilities. Chat 5 uses approved facts. |
| Usage → costing | Chat 3 supplies real measurements. Chat 6 builds the budget. |

## Next milestone

Agree the smallest lesson contract with chats 1 and 2. Run one controlled missed-step example from a Windows question into a temporary notepad lesson and local narration. Start with an authored fixture, then connect the live API after the renderer path passes.

Pass when a trace ties the exact question and evidence IDs to a validated lesson, speech clip durations, visible drawing, completion/cancellation, and measured latency/resources. Verify an unavailable live target through the notepad fallback.

Then repeat with a real lecture question and one follow-up, and perform clean-install or second-laptop acceptance before declaring beta readiness.

## Source files inspected

- [Development status](../../Hearly-For-Windows/Docs/DEVELOPMENT_STATUS.md)
- [Module map](../../Hearly-For-Windows/Actual_build/MODULE_MAP.md)
- [MVP plan](../../Hearly-For-Windows/Docs/plans/MVP_BUILD_PLAN.md)
- [TTS verification](../../Hearly-For-Windows/Docs/test-reports/TTS_CENTRALIZED_VERIFICATION.md)
- [Migration record](../../Hearly-For-Windows/Docs/test-reports/MODEL_MIGRATION_RESULTS.md)
- [Beta checklist](../../Beta%20&%20Feedback/RELEASE_CHECKLIST.md)
- [Feedback tracker](../../Beta%20&%20Feedback/FEEDBACK.md)
- [Question flow](../../Hearly-For-Windows/Actual_build/windows/src/Hearly.App/App.ScreenQuestions.cs)
- [Model request](../../Hearly-For-Windows/Actual_build/windows/src/Hearly.App/ScreenQuestionModels.cs)
- [Narrator](../../Hearly-For-Windows/Actual_build/windows/src/Hearly.App/AnswerNarrator.cs)
- [Capture permissions](../../Hearly-For-Windows/Actual_build/windows/src/Hearly.App/App.CapturePermissions.cs)
- [App project](../../Hearly-For-Windows/Actual_build/windows/src/Hearly.App/Hearly.App.csproj)

No builds, downloads, app launches, recordings, or heavy tests were run to prepare this handoff.
