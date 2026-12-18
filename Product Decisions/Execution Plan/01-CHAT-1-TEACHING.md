# Chat 1 — explanation, narration, animation and design

Read [master plan](00-MASTER-PLAN.md), [status](01-STATUS.md), and the [original technical brief](../Chat%20Context/01-Explanation-and-Animation.md). This handoff supplies the latest discussion context. Its three milestones are sequential, not simultaneous.

## Context to preserve

The founder is working alone and wants one concrete change at a time, simple pointwise explanations, and candid results. The core experience is a question grounded in approved machine audio and screen context. First solve current-context help, then selected-session history. Retrieval chooses evidence; you teach from that evidence. Do not start rebuilding retrieval, pricing or the app shell here.

Existing code includes a lesson contract/validator/renderer and a local narrator. The Windows provider's text path and standalone structured lesson flow still need reconciliation. Do not call explanation/animation complete based on the existence of these components.

The [C++ experiment](../../output/hearly-lecture-20261218/README.md) is the primary reproduction. Inputs: frame 02:01, raw transcript 01:01–02:01, and “I am not understanding what he is teaching. Explain it to me simply.” Both models explain return-zero/order and headers; GPT more clearly corrects the lecturer's overstatement. Sonnet's comparison overlaps in the renderer. Kokoro lacks word timing and was slow. All are observations, not diagnosed causes.

## M2 — explanation first

Dependency: M1 evidence bundle and M0 lesson/chunk contract. Work from fixed input so changes in retrieval cannot disguise explanation changes.

1. Read current planner, types, validator and provider adapter. Identify what the running app actually returns.
2. Define the teaching result: answer the confusion immediately; demonstrate print-before-return versus return-before-print; explain the cmath/iostream transition briefly and accurately.
3. Review content against source IDs and general C++ knowledge. Do not repeat the claim that return zero proves every preceding operation succeeded.
4. Produce the first complete playable speech/action segment before the whole plan, using agreed framing. Validate complete units and preserve ordering/object IDs; do not execute partial JSON.
5. Compare a small number of authorized model requests with the same input. Record prompt/request path, helper behavior, raw output, first-segment and full-output timing. No unapproved substitute/helper model.
6. Check another simple example and an insufficient-evidence case to avoid fitting the prompt only to the C++ clip.

Deliver: reviewed prompt/contract examples, measured provider path, actual generated lesson, and a short correctness review. Pass on explanation usefulness and valid incremental delivery, not speech speed yet. Do not redesign drawings while this gate is active.

## M3 — narration next

Dependency: M2 stable segments. The experiment measured first-sentence synthesis at 27.17 s for GPT's sentence and 13.29 s for Sonnet's; total synthesis was 170.5/137.6 s. These are not first-audible response timings.

Reproduce with one fixed sentence and one existing worker. Separate loading, preprocessing, inference, queue and playback. Inspect the centralized runtime/model/thread configuration and device conditions before assigning a cause. Fix the smallest demonstrated issue, keep warm loading bounded, and consume the first segment immediately. Prefetch subsequent speech and stop old audio on cancellation/new question. Compare another narrator only if needed and specifically authorized; involve chat 6 for a paid-service consequence. Avoid eager heavy fallback loading.

Deliver: diagnosis with measurements, chosen runtime/configuration, actual audible sample, cancellation check, cold/warm first-audio timing, and resource observations. Have chat 3 confirm actual playback timing; a faster WAV file alone is insufficient. Do not promise word-level alignment when the worker returns none.

## M4 — animation and focused design

Dependency: stable content and narration. Reproduce the Sonnet overlap using the unchanged raw lesson before fixing it. Check the code-object right_of implementation and visual bounds. Keep model content unchanged when isolating a renderer fix; label any separately revised model output.

Create a compact visual sequence: normal execution, early return, then header distinction. The engine controls placement/wrapping/page breaks; semantic model actions describe the relationship. Add meaningful regression examples for overlap and readable text, and inspect actual playback. Coordinate pause/replay/dismissal with audio. Current live marks require verified targets; historical screenshots cannot authorize them. Test notepad fallback when a target changes.

Deliver: existing-engine changes, before/after reproduction, current/transfer example playback and validation, actual first-useful-visual timing, and remaining layout/alignment limits. Avoid capsule relocation or broad brand redesign in this gate.

## Relevant entry points

Read the [public Clicky audit](10-CLICKY-REUSE-AUDIT.md) before M2–M4 work. R1 tests spoken-first style without losing grounding; R2 compares speech lifecycle with warmup already present; R3 compares pointer polish while keeping our renderer. The public path waits for full responses/audio and does not establish a latency fix or provide a rich diagram engine.

- `Hearly-For-Windows/Actual_build/Animation_engine_build/{prompts/planner.md,src/types.ts,src/validate.ts,src/engine.ts}`
- `Hearly-For-Windows/Actual_build/windows/src/Hearly.App/{ScreenQuestionModels.cs,AnswerNarrator.cs}`
- `Hearly-For-Windows/Actual_build/windows/src/Hearly.Voice/{LocalTtsWorker.cs,Tts/worker.py}`
- [Experiment prompt, lessons, scripts, voice and playback reports](../../output/hearly-lecture-20261218/)

Reserve shared provider/coordinator files on the status board before edits. Chat 3 consumes your lesson/narration/player boundary; chat 2 consumes only changes needed to the evidence contract.

## Ready-to-paste task when M2 becomes active

Later expansion: [09-APP-ACTIONS.md](09-APP-ACTIONS.md) assigns prompt composition to this chat for A2–A4. Reuse relevant source evidence, distinguish drafting/insertion/submission, and keep this work queued until the action phase. Chat 3 owns destination verification and typing.

> Work on M2 only. Read COMMON_CONTEXT.md and Product Decisions/Execution Plan/00-MASTER-PLAN.md, 01-STATUS.md and 01-CHAT-1-TEACHING.md. Use the passed M1 evidence bundle and existing C++ experiment. Inspect current code, then make the explanation grounded, simple and deliverable as a complete first teaching segment before the whole lesson. Keep TTS optimization and animation redesign queued for M3/M4. Finish with actual checks, raw output/timing and a handoff to chat 3. If M1 has not passed, report the dependency instead of starting another implementation.
