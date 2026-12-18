# Hearly — sequential beta execution plan

Prepared 18 December 2026 from the founder's product discussion, the seven workstream briefs, and the local lecture experiment. This is an execution plan, not evidence that its features already work. No implementation, new paid experiments, launch, or funding commitment is authorized merely by reading this file.

## How to use the seven chats

The founder is building alone with assistant help. Keep **one active build milestone across the project**, not seven simultaneous projects. Chat numbers identify responsibilities; they are not the order of execution. Use chat 3 as the engineering checkpoint and [01-STATUS.md](01-STATUS.md) as the shared state. The same chat can own several successive milestones.

Read this plan, the status board, and the relevant workstream handoff before starting. Old briefs remain historical/source background. Their recommended first milestones do not override this sequence. Existing code remains the source of implemented behavior. Reinspect it before edits; do not rebuild a component just because its earlier plan says it is unfinished.

When the founder starts a milestone, complete its bounded work and verification. Record new unrelated findings in the backlog and return to the active task. If a finding prevents the active task from passing, address only that dependency or record the blocker. TTS is a known later milestone, not a reason to interrupt retrieval now. Do not start work in another chat just because a new idea occurred.

## Accepted direction and open choices

Accepted in this discussion:

- Hearly listens to approved computer audio and answers about what the user heard or saw. Removing listening would break the intended promise.
- First establish current-context help: the question, a current screenshot when available/permitted, and a bounded recent transcript. Use 60 seconds as the initial test window, not a proven optimum.
- Add question-relevant historical transcript and images for past-context questions. Never send the full retained history by default.
- Keep past screenshots locally for possible retrieval; storing an image does not itself incur LLM tokens. Local capture/storage still costs resources.
- Include a small free allowance of sessions with historical questions so users experience that value. Expanded history is the proposed Pro direction; price, allowances, retention and reset cadence are not settled.
- Fix components in sequence, then prove the full experience. Explanation and animation are not considered finished merely because demos exist.
- Add bounded app actions as a later phase: opening installed apps, drafting into a user-focused field, finding the destination field, then one verified multi-step workflow. The founder requested these additions without interrupting the core beta sequence; full-computer autonomy is not established by them.

Open: launch date/cohort, exact capture/retention policies, API access and test budget, production narrator/model, quantitative device/resource limits, historical allowances, and Pro price. Do not silently resolve these by copying historical proposals.

Do not create separate lecture/meeting product modes. Current versus past describes evidence selection. For a meeting, transcript-only may suffice; screenshots are conditional. A historical image is evidence, not a verified live annotation target.

## Current evidence

The [development status](../../Hearly-For-Windows/Docs/DEVELOPMENT_STATUS.md) and [module map](../../Hearly-For-Windows/Actual_build/MODULE_MAP.md) describe capture, storage, a connected retrieval baseline, streamed text answers and narration. The structured lesson renderer has a separate development flow. Recheck the live integration boundary.

The [18 December experiment](../../output/hearly-lecture-20261218/README.md) used the exact video frame at 02:01 and local ASR for 01:01–02:01. GPT-6 Sol and Sonnet 5.5 received the same evidence and planner prompt through account CLIs. Both generated lessons were rendered with the existing engine and narrated with the installed Kokoro worker.

| Observation | GPT-6 Sol | Sonnet 5.5 |
|---|---:|---:|
| CLI request to complete lesson | 14.91 s | 19.40 s |
| Total spoken audio | 47.7 s | 37.4 s |
| Sum of sentence synthesis times | 170.5 s | 137.6 s |
| First sentence synthesis | 27.17 s | 13.29 s |
| Structurally valid / skipped actions | Yes / 0 | Yes / 0 |

These are offline component measurements, not actual question-to-first-speech timings. Kokoro loading was about 8.6 s for the shared worker. Its slow synthesis is observed; its cause is not established. Sonnet's side-by-side code blocks overlap despite validation passing. Word alignment is unavailable. GPT better qualifies the lecturer's claim that reaching return zero proves preceding work succeeded.

The first Claude attempt unexpectedly used an automatic Haiku helper. It was excluded; the final rerun reported only Sonnet 5.5. See experiment metadata. CLI overhead/cache reports are not clean direct-API unit economics. Earlier examples of 4 paise for transcript or about 72 paise per answer were hypothetical, not measured production costs or ceilings.

The founder observed HeyClicky beginning speech around 3 s and drawing around 8 s. Treat these as comparison goals, not independently verified timings or Hearly commitments. Define first **useful** speech and first **correct, useful** visual; a filler acknowledgement or loading animation does not count.

## Ordered milestones

| Order | Outcome | Lead chat | Dependency |
|---|---|---|---|
| M0 | Reconcile source and write the small shared contracts | 3, with bounded input from 1/2/4 | This plan |
| M1 | Correct current screenshot + recent transcript bundle | 2; capture fixes in 3 | M0 |
| M2 | Grounded, simple, incrementally deliverable explanation | 1 | M1 |
| M3 | Measured, reliable and responsive narration | 1; integration help in 3 | M2 |
| M4 | Readable animation/design and coherent playback | 1 | M2, M3 |
| M5 | One complete live current-context journey | 3 | M1–M4 |
| M6 | Bounded historical questions in a selected session | 2, then 3 | M5 |
| M7 | Measured beta economics and limited free history | 6, then 3 for enforcement | M5/M6 usage traces |
| M8 | Second-laptop beta acceptance and release decision | 3; 4 decides release scope | M5–M7 |
| M9 | Truthful launch materials and optional funding package | 5 and 7, as separately started tasks | Verified release facts; measured budget |

These are gates, not a dated delivery promise. Marketing drafts and funding questions can be parked without blocking engineering; publication and commitments are separate founder actions.

After M8, follow the separate [app actions phase](09-APP-ACTIONS.md): A0 action foundation → A1 open apps → A2 write into the focused field → A3 find the field → A4 one bounded multi-step workflow. M9 launch/funding is not an engineering prerequisite for these gates. Keep one milestone active; these additions do not move the current task away from M0.

### M0 — establish the baseline and interfaces

The founder requested a public Clicky reuse investigation. The [initial source audit](10-CLICKY-REUSE-AUDIT.md) is complete. Include its R0 keep/adapt/build review in M0, then execute R1–R5 only at their existing explanation, TTS, animation, integration or app-action gates. Preserve Hearly's richer lesson/evidence architecture. This audit does not establish modern HeyClicky internals or latency parity.

Inspect the current capture → retrieval → provider → narrator path and the separate renderer path. Read the real classes before changing architecture. Record current branch/source locations, checks that can run, and actual missing connections. Use the existing C++ clip as the primary fixture; its offline extraction is not proof that the live capture path works.

Create a small versioned evidence contract, a lesson/chunk contract, and a timing-event contract in the existing technical documentation. Agree fields with chats 1/2 through written handoffs; this is not an instruction to run agents or message other chats automatically. Prefer adapting the existing types over introducing another parallel format.

Evidence fields should cover request ID, question, source/session ID, question cutoff time, transcript spans and their timestamps/IDs, optional frame metadata, evidence availability, and live-versus-historical identity. Preserve uncertainty and ASR text. Keep source content separate from application instructions. Images must remain permission gated. Define missing/ambiguous/cancelled outcomes and who owns disposal.

The lesson contract starts from status/mode/title/beats/segments/say/actions/evidence and existing missing-target behavior. If incremental delivery is selected, define complete chunk framing, ordering, object-ID validity, completion and cancellation. No player may execute an unfinished JSON fragment. Agree semantic layout constraints without making the model responsible for pixel placement.

Timing events: question-end, evidence-ready, request-sent, first-token, first-playable-segment, TTS-start, first-audio-ready, first-audible-sample, first-useful-visual, completion/cancellation. Use monotonic elapsed timing and retain source timestamps separately. Log token/image/retry usage without secrets.

Pass: contracts, a concrete example payload and owner boundaries are documented; a source inventory identifies existing implementation versus gaps; API/budget prerequisites are recorded before paid testing. No unresolved architecture choice is disguised as implemented code. The status board names M1 as next.

### M1 — current-context evidence

At question end, capture an approved current frame and fetch transcript spans overlapping the preceding 60 seconds from the selected source/session. Assemble them chronologically, avoiding duplicated overlaps and unrelated app audio. Do not include material recorded after the question cutoff. Handle a sentence crossing the start boundary with a bounded policy documented in the contract. Keep text/image size bounds explicit; measure actual payloads rather than assuming every minute is 200 tokens.

If ASR is behind the live lecture, report the latest transcribed time and missing coverage. Do not silently present stale text as the latest minute or add an unbounded wait. A screenshot timestamp need not exactly equal a transcript timestamp; report the difference. Do not alter capture permission or retention settings as a side effect of retrieval work.

Checks: the C++ case; current-screen/no-speech; recent speech/no-image; general question bypass; wrong session excluded; missing/expired/blocked evidence. Add a small independent lecture example when available. General and transcript-only routes already present must continue working. A manual fixture can test logic, but at least one check must use actual app capture/storage.

Pass: expected IDs, time window and source scope are returned for the agreed fixtures; no wrong-session or unauthorized evidence is included; missing evidence is explicit; cold/warm evidence preparation times and payload sizes are recorded. Do not expand semantic/history retrieval in this milestone unless required to fix the current path.

### M2 — explanation and incremental output

Feed the fixed M1 bundle to the existing planner. Use a concise first sentence that answers the confusion, then a small concrete example and useful visual actions. Explain return-zero execution order and the header transition without blindly repeating the lecturer's overstatement. Retain evidence IDs and distinguish general teaching knowledge from claims about the recording.

Compare GPT-6 Sol and Sonnet 5.5 only if access and the bounded paid test are authorized. The earlier comparison is evidence, not an automatic production-model decision. Do not silently add helper/fallback models. Avoid agent wrappers when measuring the direct explanation request; inspect helper behavior if account tooling is used.

Implement or prove a path that can deliver one complete speech segment and its actions before the full lesson finishes. Decide framing from the actual provider/renderer constraints, not a new elaborate architecture. Keep the complete raw output and validate each playable unit. Text can be inspected without invoking TTS or redesigning the renderer yet.

Pass: the founder can understand the main C++ explanation, a second example transfers the format, unsupported claims are absent, and first-playable-segment versus full-output timing is measured. Missing/malformed/truncated output fails coherently. Original and revised prompts/results are saved; no claim of teaching quality based on schema validation alone.

### M3 — narration

Reproduce the observed slow first-sentence synthesis using the actual runtime, one fixed sentence and a warm worker. Separate model loading, preprocessing, inference, queueing and playback. Record versions, thread/model settings and device load sufficient to diagnose the cause. Avoid speculative claims that INT8, CPU-only hardware, or memory is the culprit before measurement.

Fix the smallest verified cause first. Keep warm speech workers available within measured resource bounds, queue short segments, and prefetch subsequent speech. Compare an alternative local/cloud voice only if necessary and authorized; add cost/installation/privacy consequences to the choice. Do not eagerly load the heavy Chatterbox fallback or run several heavy workers simply to compare them.

Pass: first actual audible sample is measured in the app, speech is intelligible, there is no clipped ending or overlapping old answer, and cancel/new-question behavior works. Record cold/warm results and CPU/RAM impact on the available device. Explicitly decide whether the observed performance is acceptable; do not call the 3 s comparison goal achieved from synthesis-only or prerecorded audio. Word alignment is optional unless required by the chosen visual; use honest sentence timing when it is unavailable.

### M4 — animation, product design and playback

Use the existing renderer. Repair the reproduced side-by-side code overlap; add a meaningful regression fixture. Cover code comparison, short sequence, and one equation/diagram example instead of adding many drawing primitives. The first visual should explain something, not merely decorate a caption.

The model decides teaching relationships and semantic actions; the engine owns geometry, wrapping, page breaks, minimum readability and unsupported-layout handling. Make quality checks catch layout failures that schema validation misses. Avoid refreshing the entire brand/capsule while the lesson player is the active scope.

Tie visual progression to the actual narration timeline. Keep speech/visual pause, replay and dismissal consistent. Where word alignment does not exist, use segment-level cues rather than fabricated word timestamps. Only mark verified current targets; if one moves/disappears, clear the stale mark and continue on the notepad.

Pass: the actual C++ lesson has readable, nonoverlapping comparison blocks; a second subject works with the same engine; the founder can replay and dismiss coherently; first-useful-visual time and playback errors are recorded. Approve visual quality in actual playback, not a single ideal screenshot.

### M5 — live current-context flow

Connect M1 evidence, M2 incremental lesson, M3 speech and M4 renderer through the normal Windows question entry point. Do not duplicate the player or replace working capture. Correlate all stages with one request ID. Test a real question, one follow-up, a new question interrupting the first, a changed/closed source, provider failure and no-evidence behavior.

Measure question-end → first-useful-speech and question-end → first-correct-visual with repeated small runs, cold/warm states and visible device conditions. Start with a small agreed sample (for example 10 runs), report raw observations and median/tail values without claiming statistical certainty. Compare to 3 s / 8 s goals; list the bottleneck and any founder-accepted compromise.

Pass: real source audio/screen produces a grounded, understandable narrated/drawn answer with cancellation and cleanup. No prerecorded fixture substitutes for capture in the acceptance journey. Instrumentation records the complete payload usage and resource impact. A visual-only question, a transcript-only question and a general question still work. If a target is missed, document and resolve it rather than silently marking the gate done.

### M6 — historical context

First improve search within the active or explicitly selected retained session. Automatic search across all saved sessions is deferred. Reconcile the existing replay harness/current runtime rather than assume retrieval starts from zero. Preserve session/source/time provenance and reuse existing lexical/semantic machinery where it passes.

Use a small labeled set: earlier lecture example; previous slide/code change; a meeting catch-up window; meeting proposal followed by a later condition/decision; repeated similar moments; missing/expired image; ambiguous session. Retrieve coherent transcript neighbourhoods and candidate frames. Timestamp proximity is a clue, not proof. Include later corrections needed for a decision question, but never source data from after the actual question cutoff.

For “I zoned out,” respect an explicit requested window or clearly label a bounded default. Use quiet text for meeting assistance where appropriate. Do not invent speaker identity, owners or commitments not present in the evidence. For “did we agree,” distinguish topic search from a simple recent recap.

Pass: evidence IDs match the labels for the bounded cases; ambiguous/insufficient cases do not produce confident fabricated history; images are omitted when unnecessary; real end-to-end latency/resources and image/text budgets are recorded. Pass this before advertising free historical sessions as available. Do not change existing retention silently; proposed retention needs a product/cost decision.

### M7 — economics and beta allowances

Chat 6 uses M5/M6 real requests to measure attempt cost, useful-answer cost, session cost and active-user cost. Include fixed prompt, images, cached/uncached input correctly, billed reasoning/output, retries, microphone STT, any cloud TTS, infrastructure and retention costs actually present. Local work has a device/installation burden even when API cost is zero.

Prepare small/expected/heavy cohort scenarios, a spending cap and reserve. Propose limited free historical sessions plus a bound on questions/duration/retention within them. Define what a session is and when allowance resets. Pro expands usage/history; answer correctness is not a paid privilege. Prices, caps and paid checkout are not predetermined by the old ₹99 proposal.

Chat 3 implements the selected entitlement/metering mechanism only after the founder chooses the policy. Distributed beta access must not expose shared provider secrets or rely on an editable client counter to enforce a hard shared budget. An invite-controlled beta may use a smaller operational solution than a full commercial billing platform. Verify the actual account/provider setup; consumer subscriptions do not establish API service access.

Pass: dated rates and real usage support the budget; free history is demonstrable and bounded; failures/retries and concurrent requests cannot bypass the chosen limits; cohort cap and spend review date are explicit. No published plan or charged subscription merely because this document proposes Pro.

### M8 — beta acceptance

Use the [release checklist](../../Beta%20%26%20Feedback/RELEASE_CHECKLIST.md). Install on another Windows laptop when available; CPU-only/small-GPU compatibility remains unverified until tested. Check setup, permissions/source selection, capture, useful first answer, history access/expiry, quiet mode, error recovery, support path and uninstall/cleanup expectations. Review packaged models/runtimes and relevant licenses.

Record real supported environments and laptop impact. Confirm signup/invite/support details, cohort size, budget, capture/upload/deletion wording and public date against the tested build. The previously discussed 23 December date is not a fixed deadline that overrides this gate.

Pass: a versioned build and real acceptance record support the actual advertised promise; critical failures are resolved or scope is explicitly narrowed by the founder; remaining limitations are visible. Chat 3 supplies release facts to 5 and usage facts to 6. Chat 4 records release/scope decisions.

### M9 — launch and funding work

Chat 5 prepares a real-build demo and drafts based on M8 facts. No edited waiting time may imply a measured live speed. Label offline/concept footage. Free-history/Pro claims use the accepted entitlements only. Publishing remains a separately instructed action.

Chat 7 turns Chat 6's measured budget into an internal funding scenario tied to an observable milestone and spend period. Do not infer amount, terms, commitments or received money. External outreach/agreements are separate actions. These two workstreams do not reopen technical scope automatically.

## Deferred list

Bounded app opening and prompt insertion now have explicit A0–A4 milestones in [09-APP-ACTIONS.md](09-APP-ACTIONS.md). Broader automatic computer control remains deferred beyond that scope.

| Idea | Revisit when |
|---|---|
| Automatic cross-session historical search | Selected-session historical retrieval passes and users need broader recall |
| Longer history / more saved sessions | Measured usefulness, retention costs and entitlement policy support it |
| Unrestricted full-computer/task-execution agent | Bounded A0–A4 workflows pass and a concrete need justifies broader action support |
| Voice isolation | New evidence makes it a priority again |
| Quizzes, rich interactive/3D visuals, custom model training | Core teaching quality/latency is established and a specific gap justifies them |
| Pixel/word-perfect pointers | A verified target and alignment path justify the extra work |
| Commercial checkout, referrals, recruiter plans | Measured beta retention/economics justify implementation |

Record new ideas in chat 4 with an example and revisit trigger. Do not delete existing code to enforce a deferred scope.

## Completion and handoff

At each gate use [08-MILESTONE-TEMPLATE.md](08-MILESTONE-TEMPLATE.md). Chat 3 updates the board with changed files, tests actually run, observed failures, measurements, open choices and next owner. Reopen a completed gate only for a regression, broken dependency, or accepted scope change. Prefer a small working improvement to a system-wide rewrite.

Accepted decisions go in [Decision-Log.md](../Notes/Decision-Log.md). The plan's proposed details remain proposals until selected during the relevant milestone. No automatic messages were sent to the seven chats while preparing these files.
