# 2) Hearly — Retrieval Engine

**Current execution addendum:** read [chat 2's sequential handoff](../Execution%20Plan/02-CHAT-2-RETRIEVAL.md) and the shared status first. M1 current context precedes M6 historical search. Preserve this original brief as background.

Read [shared context](COMMON_CONTEXT.md) first. This brief was prepared on 18 December 2026 for the dedicated retrieval chat.

This chat owns selecting the right evidence for the user's question. Its work supports concise teaching about a lecture, tutorial, meeting, earlier screen, or general topic. The first reply in the new chat should acknowledge this scope, summarize the current baseline, and name one next milestone. Wait for the founder's task before modifying code, launching the app, downloading models, or running model-heavy tests.

## Evidence coverage and limitations

The original discussions were not fully reread during this handoff. A fresh request to list ChatGPT history failed with the chat-management service error -32000. Historical points below come from the conversation summaries inherited by this workstream. Current implementation statements were checked against the source and documents linked below. Treat those as different evidence classes.

Relevant earlier discussion titles are Hearly Architecture testing, Animation and Explanation Engine, Review MVP Build Plan, Track 1 - Audio, and Hearly Teaching Focus. The parent context pass also retrieved a Personal Context summary of Hearly-Retrieval-Engine-Context.md, associated with 13 December. That is a retrieved summary, with no full original conversation text or exact conversation IDs returned. Its earlier plan favored local keyword/FTS5 selection first and preservation of source/session/timestamp provenance, with missing or conflicting evidence reported explicitly. Current source uses the baseline described below. The full Library document was not retrieved in this pass.

## How the retrieval direction developed

| Period | Discussion or decision | Current interpretation |
|---|---|---|
| Early teaching pivot, around 8–10 December | Voice isolation was deprioritized. Hearly would answer a hotkey question from recent audio transcripts, then add screenshots later. | The user wants the relevant context selected automatically rather than manually pasted into a chatbot. |
| Audio-first planning | Capture, chunking, local transcript storage, and question-time selection were planned before the teaching model. | Retrieval depends on trustworthy timestamped capture records. It is not a replacement for the capture pipeline. |
| Screenshots brought back into scope | The user asked how unique frames are detected, why OCR is needed when vision exists, and how an old relevant frame is found. | OCR supplies searchable text. Images supply pixels for question-time interpretation. Candidate timestamps alone do not establish what is visible. |
| Retrieval debate | The user compared Hearly with HeyClicky, questioned whether retrieval was needed, and asked for an honest assessment. | The agreed reason for retrieval is access to relevant earlier lecture/meeting context. Avoid assuming every question requires history. |
| Meeting clarification | The user asked what retrieval should do when a meeting discussion changes or a person misses part of it. | Select the proposal, later correction, condition, owner, and timing when those are needed to answer. The explanation layer interprets that evidence. |
| Three evidence modes | The user explicitly required screenshot plus transcript, transcript-only, and pure general Q&A. | These modes now have code-level routes. Current-screen requests have their own capture branch. |
| Current build | The user still referred to retrieval as undeveloped in one later organizational message. Source inspection found runtime retrieval code, a semantic model, and a replay project. | There is a connected baseline to evaluate and improve. Start from it rather than rebuilding from an empty project. |
| Later model routing | Earlier planning used vision output followed by a teaching LLM. The current answer adapter sends selected screenshots and text directly to gpt-6-sol. | The old retrieval design's separate vision-to-teacher handoff is historical. Verify the current adapter when defining the next evidence contract. |

Earlier transcript retention values of 5–6 hours were later revised. Current source retains transcripts and OCR text for 48 hours. Archived screenshot pixels have a 24-hour maximum, with a 256 MiB archive cap. RAM/request image handling has a separate five-minute maximum. These lifetimes must be rechecked after policy changes.

## User goals and examples

The founder wants strong, fast retrieval and candid evaluation of its accuracy, latency, and resource cost. Explain design choices simply using connected examples and build one verified step at a time.

The main questions include these.

- “I zoned out—what happened?” should recover the relevant recent discussion.
- “Explain this” should resolve the intended source or ask a small clarifying question when it is unclear.
- “Why did the teacher subtract 2?” can need the spoken explanation and frames before and after the change.
- “Did we agree on Friday?” can need the original proposal, the QA delay, and a later conditional Monday resolution. The recorded planning example says Monday if QA signs off, with Priya confirming. That does not by itself assign Priya ownership of the whole deliverable.
- A standalone question should reach the explanation model with appropriate general context.
- A follow-up should use the prior topic and source scope, then retrieve again. Generated answer text is not evidence of what happened in the source.

The user's expectation is a useful exact explanation with minimal delay. Accuracy claims and a 2–3 second total response target need real end-to-end measurements. Retrieval-only timing cannot establish model or animation latency.

## Current implementation

The main runtime is in [Hearly.App/retrival_engine](../../Hearly-For-Windows/Actual_build/windows/src/Hearly.App/retrival_engine/). The directory spelling is currently retrival_engine.

| File or component | Current responsibility |
|---|---|
| [QuestionRetrieval.cs](../../Hearly-For-Windows/Actual_build/windows/src/Hearly.App/retrival_engine/QuestionRetrieval.cs) | Route, establish source scope, filter permissions/expiry, clarify ambiguous or missing context, and assemble ScreenEvidence. Also contains the App retrieval method. |
| [Retriever.cs](../../Hearly-For-Windows/Actual_build/windows/src/Hearly.App/retrival_engine/Retriever.cs) | Score passages/OCR, choose anchors and neighboring speech, handle meeting continuations, and select one or two candidate frames. |
| [LocalSemanticSearch.cs](../../Hearly-For-Windows/Actual_build/windows/src/Hearly.App/retrival_engine/LocalSemanticSearch.cs) | CPU MiniLM inference, WordPiece tokenization, normalized vectors, weak-reference passage cache, and background pre-encoding queue. |
| [LocalTranscriptStore.cs](../../Hearly-For-Windows/Actual_build/windows/src/Hearly.Listen/LocalTranscriptStore.cs) | Timestamped transcript persistence, 48-hour expiry, parsed record cache, and deletion behavior. |
| [ScreenTextIndex.cs](../../Hearly-For-Windows/Actual_build/windows/src/Hearly.App/ScreenTextIndex.cs) | Frame-linked OCR text, word boxes, app/session identity, and 48-hour retention. |
| [AutomaticScreenHistory.cs](../../Hearly-For-Windows/Actual_build/windows/src/Hearly.App/AutomaticScreenHistory.cs) | Frame observations, pixel lifetime, staging, deduplication, and archive access. |
| [App.ScreenQuestions.cs](../../Hearly-For-Windows/Actual_build/windows/src/Hearly.App/App.ScreenQuestions.cs) | Current-screen versus historical flow, follow-up scope, pixel loading, image upload checks, model request, cancellation, and answer delivery. |
| [ScreenQuestionModels.cs](../../Hearly-For-Windows/Actual_build/windows/src/Hearly.App/ScreenQuestionModels.cs) | Current direct screenshot/text answer request and streamed text parsing. |
| [Replay README](../../Hearly-For-Windows/Actual_build/retrival_engine/README.md) and [design record](../../Hearly-For-Windows/Actual_build/retrival_engine/DESIGN.md) | Standalone historical replay, controlled scenarios, previous measurements, and boundary tests. |

The semantic weights are the quantized Xenova conversion of sentence-transformers/all-MiniLM-L6-v2. The [model notice](../../Hearly-For-Windows/Actual_build/Models/Retrieval/NOTICE.txt) records its revision, license, and file hashes. Centralized development weights are in Actual_build/Models/Retrieval. Build output copies are loaded from models/retrieval next to the app.

Current behavior includes the following.

1. Routes are QuestionOnly, TranscriptOnly, and ScreenshotAndTranscript. A specific current-screen request can capture a fresh frame. English rules currently classify the intent.
2. Scope uses an active session or foreground app where possible. Multiple eligible sessions need a distinctive match or a clarification.
3. Records are filtered by app, session, capture time, permission, and expiry before selection.
4. Lexical overlap is the normal ranking path. Semantic ranking is used when no passage has more than one matching lexical term. A semantic-only hit needs at least 0.40 similarity. These thresholds are baseline choices to calibrate.
5. The encoder uses CPU threads and a 128-token cap. The background queue holds 32 chunks and drops the oldest pending work when full. Missing vectors can be calculated on demand.
6. Widely separated near-tied anchors can produce ambiguity. Current margins and time windows are implementation choices, not established accuracy guarantees.
7. Ordinary topics include neighboring speech. Decision questions can continue forward for up to 30 minutes and stop at a recognized topic transition. Results are bounded to twelve passages.
8. A recap samples up to twelve passages across a retained session. That is selected context from a long session, so evaluate whether it covers the user's requested recap adequately.
9. Named slide transitions use OCR labels and an ordered same-window pair. Other before/after questions use frames around the speech anchor. These are candidate images for model interpretation.
10. Follow-ups preserve the previous topic and session/app scope. General questions bypass captured evidence.
11. Pixel loading happens after image permission checks, and the permission is checked again before sending. Cancellation and image disposal remain part of the app-level flow.
12. Current payloads carry original question, source IDs, session/capture timing, transcript text, OCR, and selected images. Transcript/OCR excerpts are capped at 1,800 characters in the adapter.

## Verification history and how to interpret it

The retrieval design record reports a prior recorded graph lecture, deterministic meeting and lecture fixtures, and offline HTTP payload checks. It reports three replay runs passing 38 assertions, two Windows submission paths, and a 172-check App suite. These are dated recorded results.

The graph lecture asks why a vertex is marked when it enters a queue. The expected passage explains that marking on insertion prevents duplicate work. The visible current slide concerns adjacency lists, while the relevant historical frame is WALNUT Visited set. This is the useful regression example showing why recent-only context may miss the answer.

The design record reports warm lexical selection around 0.61 ms p50 and 1.13 ms p95, and archived pixel loading around 11.43/15.69 ms. A synthetic 512-passage semantic case reported a 2.09-second cold load/encode and cached 10.59/16.82 ms. These values exclude remote model generation.

Later migration work in the inherited conversation found the standalone replay's older model-adapter fixture incompatible with the newer app constructor. A replay against an archived assembly recovered the labeled slide and passage, then a semantic check hit an ONNX API/runtime mismatch. Thus the historical replay report is not proof that every current replay command passes against the newest assembly. The later current App regression suite did pass 172 checks using temporary files on R:.

No tests or model inference were run while preparing this handoff. Inspect and reconcile the current harness before rerunning it. Its README still names a fixture path beginning Hearly_Testing, while the organized fixture lives under Hearly-For-Windows/Local/Hearly_Testing. Resolve paths from the current layout.

## Open work

- Measure recall and ambiguity behavior on held-out real lecture/meeting sessions, including Hindi/Hinglish and mixed-language questions.
- Check English regex routing on actual user phrasing, including pointing language and short follow-ups.
- Test similar repeated slides, multiple sessions, implicit topic changes, and long-session cold semantic encoding.
- Evaluate how recap sampling and the twelve-passage cap affect catch-up answers.
- Reconcile replay fixtures with the current direct model adapter and current ONNX runtime.
- Agree with chat 1 on the next structured evidence/lesson contract while preserving exact source provenance.
- Measure storage read, lexical selection, semantic cold/warm work, pixel load, model generation, TTS, and rendering as separate stages.
- Retain resource bounds. Earlier heavy speech tests caused memory pressure, and local STT has occupied roughly 1 GiB in one observation. Re-measure current conditions before load tests.

## Boundaries with other workstreams

Chat 1 owns explanation content, lesson actions, and animation decisions. Retrieval provides candidate evidence and provenance. A historical image does not authorize a live screen mark.

Chat 3 owns capture plumbing, app-wide request lifecycle, integration, packaging, and complete beta acceptance. Coordinate shared files such as App.ScreenQuestions.cs before simultaneous edits.

Chat 4 owns product trade-offs and accepted scope. Chat 6 owns monetary estimates and API usage policy. Keep those concerns out of retrieval scoring unless an agreed contract requires a limit.

## First milestone

Reconcile the current replay harness with the current app adapter, then establish a small labeled baseline with an explicit acceptance table.

Use at least one recorded historical lecture question, one general question, one transcript-only meeting question with a later conditional update, one before/after visual question, one ambiguous source, and one missing/expired-evidence case. Check exact returned source IDs and source scope, then record the correct evidence, wrong evidence, ambiguity, latency, and resource use.

Before implementing a new retrieval approach, report the observed failures and propose the smallest improvement that addresses them. Preserve current behavior already exercised by the existing tests. End the milestone with changed files, checks, unresolved issues, and the next dependent step.
