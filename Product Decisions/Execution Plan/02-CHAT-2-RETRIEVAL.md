# Chat 2 — current evidence first, historical retrieval later

Read [master plan](00-MASTER-PLAN.md), [status](01-STATUS.md), and the [original retrieval brief](../Chat%20Context/02-Retrieval-Engine.md).

## Latest product direction

Hearly's listening promise remains. The beta starts with the user's question, current screenshot where available/permitted, and a bounded recent transcript. Initial test window: 60 seconds, adjustable after evidence. We are not asking an extra LLM to decide whether 200 transcript tokens should be omitted. This does not mean every general or transcript-only question must upload an image.

Historical retrieval is a later gate. Past screenshots stay available locally within the actual approved retention policy; only relevant images are sent. Free users should experience a small allowance of historical sessions. Entitlement numbers are not retrieval scoring rules and are not decided yet.

One flow serves lectures and meetings. “Current” and “past” are evidence scopes. A meeting recap often needs only a transcript; a diagram question may need an earlier frame. No general agent work is in this milestone.

## Existing baseline to inspect

Runtime already exists under `windows/src/Hearly.App/retrival_engine`: `QuestionRetrieval.cs`, `Retriever.cs`, `LocalSemanticSearch.cs`. There is a replay project under `Actual_build/retrival_engine`. Existing routing, lexical/semantic ranking and timestamp/session filters are not a blank project. Some recorded replay checks refer to older adapters/runtime paths and require reconciliation.

Transcript fragments are persisted with time/source identity; the founder's screenshots show sentence continuations split between entries and occasional ASR errors. A tiny fragment is not necessarily a complete explanation. Reconstruct chronology without inventing missing words or silently rewriting evidence.

## M1 — your first build gate

Dependency: M0 evidence contract. Current retrieval is primarily a source/time-window lookup, not a whole-history semantic search.

1. Snapshot question cutoff time and selected source/session via chat 3's capture contract.
2. Fetch spans overlapping the preceding minute and preserve IDs/start/end. Bound any expansion at the start to complete a sentence. Never fetch post-question speech as if it had already happened.
3. Remove duplicate overlapping text without losing distinct repeated statements. Exclude unrelated source/session records.
4. Obtain the current approved frame through the existing capture path. Preserve capture time and missing/blocked status. Do not substitute a historical frame silently.
5. If transcription is behind, return its actual coverage and staleness. Agree a bounded wait/fallback rather than waiting indefinitely.
6. Assemble the evidence contract, then measure actual payload size and cold/warm preparation time. No mandatory LLM routing or verification call.

Checks: C++ fixed fixture; real capture/store case; no recent speech; image unavailable/blocked; wrong session; general question; transcript-only request. Assert the expected IDs/source/time window and explicit absence states. Do not claim live capture passed from a manually supplied PNG/WAV.

Deliver: existing code changes needed for this path, fixture expectations/results, sample evidence bundle, timing/payload observations, known ASR coverage limitations, and handoff to chat 1 for M2. Keep historical search improvements out of M1 unless a current dependency requires them.

## M6 — return here after M5 passes

First search within an active or user-selected retained session. Full automatic multi-session recall is deferred. Reconcile replay with the current assembly and model runtime, then label correct source evidence before changing ranking.

Cases: earlier explanation, previous slide/code, specified missed meeting interval, proposal revised later, repeated similar examples, missing/expired image, ambiguous source. Use lexical and semantic signals from the existing baseline; measure failures before adding an LLM reranker or another index. Choose coherent neighbouring transcript and relevant frames, checking available screen text/content rather than timestamps alone. A screenshot pair is useful for a real comparison, not a default attachment.

Meeting decisions may need later conditions before the question cutoff. A recap should cover its labeled window rather than sample unrelated session moments. Missing speaker labels cannot be filled with invented names. Ask a short clarification when two moments fit similarly.

Deliver: labeled correct/wrong/ambiguous cases, measured recall and evidence sufficiency for that set, request budgets, cold/warm latency, resources, and real app historical acceptance through chat 3. Global accuracy claims are out of scope.

## Ownership boundary

Chat 3 owns capture permissions, clock/session identity, persistence lifecycle, pixel loading and application cancellation. Chat 1 owns explanation quality. Chat 6 owns metering policy. Coordinate `App.ScreenQuestions.cs` edits through the board. Do not change retention or free/Pro caps here as an implementation shortcut.

## Ready-to-paste task when M1 becomes active

Later expansion: [09-APP-ACTIONS.md](09-APP-ACTIONS.md) reuses M1/M6 evidence for context-aware prompts. Retrieval supplies prompt content; chat 3 verifies the live typing target. A historical screenshot must never authorize a click or paste into a current field. This does not expand M1's scope.

> Start M1 only in `R:\New Hearly`. Read `COMMON_CONTEXT.md`, `Product Decisions/Execution Plan/00-MASTER-PLAN.md`, `01-STATUS.md`, this handoff and [M0 baseline and contracts](../../Hearly-For-Windows/Docs/M0-BASELINE-AND-CONTRACTS.md). Build the current-context path inside `Hearly-For-Windows/Actual_build`. Lead selection in `windows/src/Hearly.App/retrival_engine/`. Coordinate `App.ScreenQuestions.cs`, `App.ScreenCapture.cs`, question cutoff/source snapshot and any capture-state changes with Chat 3. Reserve shared files on the board before editing.
>
> At typed submission or microphone finish, freeze the cutoff and approved app/session/target. Return the chronological, deduplicated preceding 60 seconds and one approved current frame using Evidence v1. Apply the bounded start-crossing rule, exclude post-cutoff speech and unrelated sessions, preserve ASR text and evidence IDs, and report coverage/staleness with zero added ASR wait for the first check. Keep transcript when a frame fails, keep a useful approved image when speech is missing, and keep general questions on the question-only path. Use existing permissions, capture and retention. No semantic history expansion, mandatory LLM router, paid explanation calls, TTS or animation work.
>
> For the exact C++ wording, label `t_cpp01`–`t_cpp15` and `r_cpp0201`, media 61,000–121,000 ms. Verify the normal current-lecture route because the existing classifier sends this wording to transcript-only. Also check one real app capture/store case, current screen without speech, recent speech without an image, a deliberately transcript-only request, general bypass, wrong session, pending ASR, and blocked/expired/ambiguous evidence. Include start/end boundaries and whether a target/session switch prevents stale pixels. Use existing App checks where sufficient. The standalone replay handoff still has an older model constructor; defer broad fixes unless a current check requires them.
>
> Pass when expected IDs and times match, missing states are explicit, unauthorized or post-cutoff material is excluded, and cold/warm evidence preparation and actual payload sizes are recorded. Deliver a resulting Evidence v1 bundle, fixture and actual capture/store results, sample counts, elapsed times and UTF-8 transcript/encoded image/serialized request bytes, known limits, updated board and written M2 handoff for Chat 1. M2 starts separately.
