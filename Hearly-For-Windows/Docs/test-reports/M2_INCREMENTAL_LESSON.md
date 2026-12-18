# M2 incremental lesson verification

18 December 2026 · Chat 1. The requested local delivery proof passed. Live provider generation and first-segment timing remain unverified. [Execution board](../../../Product%20Decisions/Execution%20Plan/01-STATUS.md) · [M1 evidence](M1_CURRENT_EVIDENCE.md)

## The 02:01 result

> When return zero runs, main ends, so any print statement below it is skipped.

The first segment draws two rows showing what changes when `return 0` comes before or after printing. The remaining segments relate this to the paused code, qualify that the print would run if the program compiles and runs, and explain why reporting exit status zero does not verify preceding work. The header segment distinguishes `<cmath>` from `<iostream>`, which declares `std::cout`. The screenshot shows source code and an empty output pane, so the lesson makes no claim that this program ran. The raw ASR is kept unchanged, including the garbled final words. The frame supports the readable header names.

This turn authored the C++ lesson under the existing planner rules using the verified timestamp, exact PNG and all 15 transcript spans. The deterministic test double returned that authored output in Responses-style SSE chunks. The older [original prompt and comparison](../../../output/hearly-lecture-20261218/README.md) remain the record of the earlier external complete-lesson runs. Those runs collected no first-playable-segment timing.

## Implementation and proof

- The [existing planner](../../Actual_build/Animation_engine_build/prompts/planner.md) keeps the original lesson JSON mode. With `outputFormat=lesson-stream-v1`, it emits a start record, one complete record per speech/action segment, then an end record. It starts with the answer and keeps exact code syntax in the drawing.
- The [stream reader](../../Actual_build/Animation_engine_build/src/lessonStream.ts) accepts Responses text deltas, reconstructs split UTF-8 and JSON lines, checks turn identity, ordering and allowed evidence IDs, and validates each accumulated lesson prefix with the existing validator before emitting the new segment. It rejects dangling references, reused IDs and references that only exist on one missing-target branch. It requires both a valid lesson end and a provider completion event. It can return the same `Lesson` object the existing renderer accepts. The current Windows question adapter still returns completed text. App and player wiring is M5.
- Ran `npm.cmd run typecheck` and `node tests/m2-lesson-stream.mjs` in `Actual_build/Animation_engine_build`. The test inspected the assembled request containing the planner instructions, full 01:01–02:01 transcript and exact 341,429-byte PNG. It withheld the rest of the response, first sent a partial segment and verified it emitted nothing, then sent the rest of the segment with a multibyte character split across transport chunks. Only after that segment validated did it release the remaining records. All four segments assembled into a valid lesson.
- The test also accepted a different worked example and a source-specific question with insufficient evidence. Fourteen failure checks covered malformed or truncated input, wrong turn or sequence, unapproved evidence, invalid object references, invalid terminal counts, provider error or incomplete output, and cancellation without further segment emission. The proof involved neither the installed narrator nor a running renderer.

| Single local replay | Elapsed |
|---|---:|
| First text delta | 2.31 ms |
| First complete validated segment | 5.75 ms |
| Remaining records released by the test | 6.09 ms |
| Complete four-segment lesson | 9.15 ms |

The first segment was accepted with 484 text bytes received, before the remaining lesson bytes were available. The mock request body was 467,541 bytes. These are harness observations, with no model inference, network, audio, or renderer time included.

## Artifacts and handoff

- [Revised prompt](../../../output/hearly-m2/planner.txt), [verified input payload](../../../output/hearly-m2/cpp-0201.evidence.json) and [exact input PNG](../../../output/hearly-lecture-20261218/pause-02-01.png).
- [Raw JSON Lines output](../../../output/hearly-m2/cpp-0201.raw.jsonl), [assembled lesson](../../../output/hearly-m2/cpp-0201.lesson.json) and [timing trace](../../../output/hearly-m2/cpp-0201.trace.json).
- [Transfer example](../../../output/hearly-m2/transfer.check.json) and [insufficient evidence example](../../../output/hearly-m2/insufficient.check.json).

Chat 1 and Chat 3 can use this boundary for the live verification once direct-provider access and a bounded test budget are authorized. Send the same evidence and prompt once through the approved streaming provider and capture real text deltas, model/usage, first validated segment and final completion. Check that the final lesson was still pending when the first validated unit arrived. The local replay proves the consumer can release a unit early, and the live test would establish whether the model delivers one early. Keep M3 queued for a separate founder start.
