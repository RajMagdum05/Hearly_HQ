# 1) Hearly — LLM Explanation & Animation

**Current execution addendum:** read [chat 1's sequential handoff](../Execution%20Plan/01-CHAT-1-TEACHING.md) and the shared status first. M2 explanation, M3 TTS and M4 animation/design are separate gates. Preserve this original brief as background.

This chat owns the teaching experience, explanation-planner contract, temporary notepad, live annotations, lesson playback, and narration timing. Read [shared context](COMMON_CONTEXT.md) and this brief before beginning a task.

## Evidence and limits of this handoff

Prepared on 18 December 2026. This handoff combines the inherited conversation history and its summaries with project documents and source inspected during this pass. The chat-management service returned error -32000 when listing ChatGPT history. Full transcripts of the older chats could not be retrieved, so this is a reconstructed topic handoff with its evidence identified.

Earlier relevant discussion titles include Animation and Explanation Engine, Hearly Teaching Focus, and the explanation-related parts of Hearly Architecture testing. The earlier voice-isolation learning threads are background to the pivot. Their implementation decisions should not govern this teaching engine.

Inspect current source before treating a plan, a historical checkpoint, or a recorded test result as current behavior.

## What the founder wants

Hearly helps a person understand what they heard, saw, or asked about on their Windows laptop. A learner presses Alt+X and asks about the exact point of confusion. The reply should answer that question first, explain in short natural steps, and use a worked example or visual where it helps.

The explanation engine must support a screenshot with transcript context, transcript-only context, standalone questions, and current-screen questions that have a screenshot without speech. Lectures and meetings use the same teaching runtime. A meeting answer should distinguish a proposal, an actual decision, and a named commitment using captured evidence.

The desired experience opens a temporary interactive notepad for each explanation. Where current content can be verified, use both the live screen and that notepad. The visual experience includes small drawings, trees or branching diagrams when appropriate, a pointer, boxes, rings and underlines on verified current content, and Previous, Next and Replay. The source can move during speech. Clear stale live marks and continue the same explanation on the notepad. Dismissal should stop playback and clear the temporary lesson and its owned audio.

The founder prefers a premium compact interface, very little filler text, clear examples, and connected step-by-step explanations. Respond candidly about model quality, latency and resource use. Treat the user as the founder. The latest remembered capsule preference was compact middle-right opening left, while some existing tests and source still describe a top-center capsule. Resolve actual UI scope with the founder before changing it.

## How decisions evolved

| Period | Relevant direction |
|---|---|
| 8–10 December | Hearly pivoted from voice isolation to teaching from recent laptop audio. Screenshots were initially deferred to keep the first build understandable. The founder wanted a hotkey, a specific question, a grounded explanation, visual guidance, and voice. |
| 11–14 December | The animation discussion was to settle the design first and begin implementation after founder approval. Screenshot/OCR context returned to the plan. The discussion compared screenshot-plus-transcript, transcript-only, and general-question paths. An earlier architecture used a separate vision stage before the main explanation model. Retrieval was requested for missed moments and historical questions. |
| 15–16 December | The founder emphasized the notepad, replay controls, tree-style explanations, off-screen fallback, and the distinction between model content and engine drawing. Eight scripted scenes became visual references. Staged build plans and a structured planner prompt were written. |
| 16 December | The beta plan recorded direct screenshot/transcript input to gpt-6-sol with low reasoning effort, following comparison work. That plan also proposed a fallback and request caps. These plan entries must be checked against actual app code. |
| 17 December | Models and runtime copies were centralized on R:. TTS debugging found memory pressure from Chatterbox and a missing Kokoro package in the original environment. The existing Kokoro ONNX assets were wired into a lighter CPU worker. The Windows answer flow was connected to AnswerNarrator. The full live structured-lesson-to-renderer path remained pending. |

Additional Personal Context summaries retrieved by the parent agent confirm the 11 December design-first instruction and the 15 December request for live-screen plus notepad teaching where possible. They also confirm that the staged reusable player, speech/navigation, verified pointer, second-domain reuse and model integration sequence was discussed. These are dated summaries, with full histories still unavailable.

A 9 December discussion explored quality from fast open models. Benchmarking, a contract and reviewed examples before possible LoRA were assistant proposals. Fine-tuning was not established as an accepted build decision.

Earlier documents can still call the Gemini-plus-GPT-OSS stack locked. The current inspected Windows provider uses a direct OpenAI Responses request. Record the actual source state and founder decisions when reconciling those documents.

## What is implemented now

| Part | Inspected implementation | Limits |
|---|---|---|
| Windows explanation request | ScreenQuestionModels.cs uses model ID gpt-6-sol, the Responses endpoint, and streamed text parsing. It supplies selected transcript/OCR information and any selected images. | It returns text rather than the structured lesson consumed by the standalone renderer. The supplied materials are treated as evidence. |
| Question coordination | App.ScreenQuestions.cs gathers evidence, checks permissions and missing context, handles cancellation and follow-up topic, displays the response, and submits a completed nonempty answer to AnswerNarrator. | A small prior-topic record is different from a complete visual lesson-state history. |
| Local narration | AnswerNarrator splits speech into sentences, prefetches the next sentence, plays WAV audio, and stops previous speech when a new question begins. | Kokoro ONNX is primary. Chatterbox is an automatic on-demand fallback after primary failure or its 90-second deadline. The fallback still carries a memory risk. |
| Voice runtime | Hearly.Voice selects per-engine runtimes and discovers the centralized model cache. Kokoro uses the existing INT8 graph, af_heart for English, and hf_alpha for Hindi. | The current worker returns clip duration and an empty word-alignment list. |
| Standalone renderer | Animation_engine_build contains the TypeScript contract, validator, renderer, sketch strokes, layout, sample lessons, scenarios, browser harness, and native WPF overlay project. | Existing demos and renderer code do not establish that real Alt+X questions drive that renderer inside the shipping app. |
| Shared notepad | Hearly-Shared/notepad-ui contains a separate React prototype. | Hearly-Shared/animation-engine and llm-teacher were empty when the development map was prepared. Inspect before creating a competing implementation. |

Source and current evidence:

- [Current development status](../../Hearly-For-Windows/Docs/DEVELOPMENT_STATUS.md)
- [Application module map](../../Hearly-For-Windows/Actual_build/MODULE_MAP.md)
- [Windows explanation provider](../../Hearly-For-Windows/Actual_build/windows/src/Hearly.App/ScreenQuestionModels.cs)
- [Question coordination](../../Hearly-For-Windows/Actual_build/windows/src/Hearly.App/App.ScreenQuestions.cs)
- [Answer narration](../../Hearly-For-Windows/Actual_build/windows/src/Hearly.App/AnswerNarrator.cs)
- [Local voice worker host](../../Hearly-For-Windows/Actual_build/windows/src/Hearly.Voice/LocalTtsWorker.cs)
- [Python speech worker](../../Hearly-For-Windows/Actual_build/windows/src/Hearly.Voice/Tts/worker.py)
- [Renderer README](../../Hearly-For-Windows/Actual_build/Animation_engine_build/README.md)
- [Renderer contract](../../Hearly-For-Windows/Actual_build/Animation_engine_build/src/types.ts)
- [Planner prompt](../../Hearly-For-Windows/Actual_build/Animation_engine_build/prompts/planner.md)
- [TTS verification record](../../Hearly-For-Windows/Docs/test-reports/TTS_CENTRALIZED_VERIFICATION.md)

## The structured lesson contract already available

The standalone planner prompt returns one lesson with status, mode, title, and beats. A beat holds evidence IDs and short segments. A segment holds say and actions. It may provide an if_target_missing branch containing an alternate spoken line and notepad actions.

Actions use semantic object IDs and roles. Existing operations cover show, frame, move, highlight, connect, remove, mark, fill, circle, box, underline, cross, strike, check, brace, note, and page. A visual action may carry on as a word cue. The renderer calculates geometry and placement.

The prompt tells the planner to ground screen/lecture/meeting claims in supplied evidence IDs, reuse object IDs during follow-ups, use an illustrative example label where needed, and ask a short question when evidence is missing. Quiet mode retains concise readable segments while suppressing speech.

The actual contract file currently accepts op and kind as strings. Check validator behavior before assuming the TypeScript type alone enforces the operation vocabulary.

## Planned playback behavior to carry forward

Use actual audio playback as the timeline source. Pause, seek, replay and dismissal must affect narration and visuals together. The historical design recommends deterministic reconstruction of state at a playback time, which makes replay and seeking reproducible.

Keep model responsibilities focused on what to teach, what to say, object IDs and semantic actions. Let engine code own geometry, verification of live targets, drawing, and playback. An earlier request asked for model coordinates and timings. The later contract and inspected prompt use IDs and word cues instead. Reconcile that evolution explicitly before implementing a coordinate-producing model format.

The [build handoff](../../Hearly-For-Windows/Actual_build/Animation_engine_build/CLAUDE_BUILD_HANDOFF.md) suggests a staged sequence. Start with an authored in-app notepad lesson, add synchronized voice and replay, add a verified live pointer, prove another subject such as a meeting or general question, and connect real model output. Its recommendation to consider WPF was a starting proposal. The later [animation plan](../../Hearly-For-Windows/Actual_build/Animation_engine_build/PLAN.md) uses SVG/WebView2 for the notepad and native WPF for the overlay. Inspect the implemented renderer before settling that integration.

The [older engine specification](../../Hearly-For-Windows/Actual_build/Animation_engine_build/HEARLY_ENGINE_BUILD.md) contains formats, validation rules, timing ideas and move-library detail. Its model stack and some paths are historical. Reuse verified concepts after checking their fit with current source.

## Recorded checks and resource constraints

The latest TTS report records valid English and Hindi WAV output through both the Python worker and C# adapter. A Release process reported the centralized R-drive model/runtime paths. The final recorded voice warm-up was 3.7 seconds. Earlier standalone runs loaded in roughly 21 seconds and synthesized short clips in roughly 14–21 seconds under that machine load. Audible quality was not assessed in that automated check.

The recorded Release build had zero warnings and errors. The App regression suite passed 172 checks with temporary files on R:. These checks are dated evidence and do not prove the complete live visual explanation flow.

Heavy Chatterbox tests generated memory pressure, a Python crash, and a paging-file error. A later snapshot found the main app, STT worker and Kokoro worker consuming approximately 122 MB, 1,093 MB and 205 MB of private committed memory respectively, with system memory usage at 85%. Re-measure before diagnosing current use. Avoid routine eager loading of large fallbacks.

## Work that remains open

1. Decide the single lesson contract used between the real Windows provider and renderer, including evidence references and missing-target branches.
2. Decide the first in-app notepad host using the existing renderer and prototype work.
3. Integrate one actual question-to-lesson-to-renderer path.
4. Choose a tested timing approach. Current TTS lacks word alignment. The staged handoff allows short speech segments at intended cues when phrase timings are unavailable.
5. Define current verified live-target identity, revision, and content-change behavior with the integration workstream.
6. Make replay, seeking, cancellation, interruption and follow-up state consistent across voice, overlay and notepad.
7. Evaluate teaching quality on lecture, meeting and standalone questions with correct and incomplete evidence.
8. Measure question-end to first speech and first correct visual on the real app, including ordinary CPU-only Windows hardware when available.
9. Review whether automatic Chatterbox fallback is appropriate under the observed memory limits.

## Ownership and next milestone

This chat owns explanation planning, the lesson contract, rendering behavior and speech/visual timing. Chat 2 owns evidence selection and its source contract. Chat 3 owns overall application integration, capture plumbing, packaging and release acceptance. Chat 4 owns broader product changes. Marketing, pricing and fundraising work belongs to chats 5–7.

The recommended next milestone is one authored sliding-window lesson inside the real app, using the current reusable renderer and a second array to prove reuse. Advance it with manual steps first, then voice and replay. If current source inspection shows that milestone already exists, verify it through its actual app entry point and choose the next missing stage.

Before implementing, agree on the milestone's acceptance criterion. The founder should be able to open the notepad in Hearly, see a window move across fixed cells, try a different array, replay a step, and close/reopen to a fresh lesson. Add the real model only after the player behavior is checked.

## First reply in the new chat

Acknowledge this workstream, summarize the current implemented boundary and the unresolved lesson/renderer connection, and propose one milestone. Wait for the founder's next task before changing files, launching apps, downloading dependencies, posting externally, or running heavy tests. Do not start implementation merely because this context was pasted.

After an authorized milestone, report changed files, checks actually run, failures or uncertainty, and the next dependent workstream. Record accepted decisions in the shared decision log.
