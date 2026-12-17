import { describe, expect, it } from "vitest";
import { initialState, PHASE_LABEL, reduce, VOICE_LIMIT_MS, type LifecycleEvent, type LifecycleState } from "../src/lifecycle/machine";
import { validateLesson } from "../src/lesson/validate";
import { fixtures } from "../src/lesson/fixtures";

const ctx = { appName: "VS Code", windowTitle: "a.py", capturedAt: "2026-12-10T00:00:00Z" };
const lesson = (() => {
  const r = validateLesson(fixtures.slidingWindow);
  if (!r.ok) throw new Error("fixture invalid");
  return r.lesson;
})();
const run = (events: LifecycleEvent[], s: LifecycleState = initialState) => events.reduce(reduce, s);

describe("lifecycle machine", () => {
  it("uses the contract's labels", () => {
    expect(Object.values(PHASE_LABEL)).toEqual(["Ready", "Typing", "Listening…", "Processing", "Responding", "Follow-up", "Error"]);
  });

  it("typed path: Ready → Typing → Processing → Responding → Follow-up", () => {
    let s = run([{ type: "OPEN_TYPING", context: ctx }]);
    expect(s.phase).toBe("typing");
    s = run([{ type: "SUBMIT", requestId: "r1", at: 0 }], s);
    expect(s.phase).toBe("typing"); // empty text does not submit
    s = run([{ type: "EDIT", text: "  why subtract?  " }, { type: "SUBMIT", requestId: "r1", at: 0 }], s);
    expect(s.phase).toBe("processing");
    expect(s.pending).toMatchObject({ requestId: "r1", inputType: "text", text: "why subtract?", context: ctx });
    expect(s.pending?.priorRequestId).toBeUndefined();
    s = run([{ type: "RESPONSE_OK", requestId: "r1", lesson, warnings: [] }], s);
    expect(s.phase).toBe("responding");
    expect(s.conversation).toHaveLength(1);
    s = run([{ type: "STEP", index: 99 }], s);
    expect(s.stepIndex).toBe(lesson.steps.length - 1);
    s = run([{ type: "RESPONSE_DONE" }], s);
    expect(s.phase).toBe("followup");
  });

  it("voice path builds a voice request with a simulated audio ref and duration", () => {
    const s = run([
      { type: "START_VOICE", mode: "hold", context: ctx, at: 1000 },
      { type: "SUBMIT", requestId: "v1", at: 4200 },
    ]);
    expect(s.phase).toBe("processing");
    expect(s.pending).toMatchObject({ inputType: "voice", audioRef: { durationMs: 3200, simulated: true } });
    expect(s.pending?.text).toBeUndefined();
  });

  it("caps voice duration at 60 seconds", () => {
    const s = run([
      { type: "START_VOICE", mode: "handsfree", context: ctx, at: 0 },
      { type: "SUBMIT", requestId: "v1", at: VOICE_LIMIT_MS + 5000 },
    ]);
    expect(s.pending?.audioRef?.durationMs).toBe(VOICE_LIMIT_MS);
  });

  it("follow-up keeps the conversation and references the prior request", () => {
    let s = run([
      { type: "OPEN_TYPING", context: ctx },
      { type: "EDIT", text: "q1" },
      { type: "SUBMIT", requestId: "r1", at: 0 },
      { type: "RESPONSE_OK", requestId: "r1", lesson, warnings: [] },
      { type: "RESPONSE_DONE" },
      { type: "EDIT", text: "q2" },
    ]);
    expect(s.phase).toBe("typing");
    s = run([{ type: "SUBMIT", requestId: "r2", at: 0 }], s);
    expect(s.pending?.priorRequestId).toBe("r1");
    expect(s.conversation).toHaveLength(1);
  });

  it("cancel discards the active request and ignores its late answer", () => {
    let s = run([{ type: "OPEN_TYPING", context: ctx }, { type: "EDIT", text: "q" }, { type: "SUBMIT", requestId: "r1", at: 0 }, { type: "CANCEL" }]);
    expect(s.phase).toBe("ready");
    expect(s.pending).toBeNull();
    s = run([{ type: "RESPONSE_OK", requestId: "r1", lesson, warnings: [] }], s);
    expect(s.phase).toBe("ready");
    expect(s.conversation).toHaveLength(0);
  });

  it("cancel during listening returns to Follow-up when a lesson exists", () => {
    const base = run([
      { type: "OPEN_TYPING", context: ctx },
      { type: "EDIT", text: "q" },
      { type: "SUBMIT", requestId: "r1", at: 0 },
      { type: "RESPONSE_OK", requestId: "r1", lesson, warnings: [] },
    ]);
    const s = run([{ type: "START_VOICE", mode: "hold", context: ctx, at: 0 }, { type: "CANCEL" }], base);
    expect(s.phase).toBe("followup");
    expect(s.conversation).toHaveLength(1);
  });

  it("errors are recoverable: retry re-enters Processing with the same request", () => {
    let s = run([
      { type: "OPEN_TYPING", context: ctx },
      { type: "EDIT", text: "q" },
      { type: "SUBMIT", requestId: "r1", at: 0 },
      { type: "RESPONSE_ERROR", requestId: "r1", error: { code: "processing_failed", message: "x", retryable: true } },
    ]);
    expect(s.phase).toBe("error");
    s = run([{ type: "RETRY" }], s);
    expect(s.phase).toBe("processing");
    expect(s.pending?.requestId).toBe("r1");
  });

  it("non-retryable error returns to rest on OK", () => {
    const s = run([{ type: "FAIL", error: { code: "microphone_unavailable", message: "x", retryable: false } }, { type: "RETRY" }]);
    expect(s.phase).toBe("ready");
  });

  it("dismiss hides without losing the conversation; reopen restores it", () => {
    let s = run([
      { type: "OPEN_TYPING", context: ctx },
      { type: "EDIT", text: "q" },
      { type: "SUBMIT", requestId: "r1", at: 0 },
      { type: "RESPONSE_OK", requestId: "r1", lesson, warnings: [] },
      { type: "DISMISS" },
    ]);
    expect(s.visible).toBe(false);
    expect(s.phase).toBe("followup");
    expect(s.conversation).toHaveLength(1);
    s = run([{ type: "REOPEN" }], s);
    expect(s.visible).toBe(true);
    expect(s.conversation).toHaveLength(1);
  });

  it("dismiss during processing discards the request", () => {
    const s = run([{ type: "OPEN_TYPING", context: ctx }, { type: "EDIT", text: "q" }, { type: "SUBMIT", requestId: "r1", at: 0 }, { type: "DISMISS" }]);
    expect(s.pending).toBeNull();
    expect(s.phase).toBe("ready");
  });

  it("ignores new questions while one is active", () => {
    const s = run([{ type: "START_VOICE", mode: "hold", context: ctx, at: 0 }, { type: "OPEN_TYPING", context: ctx }]);
    expect(s.phase).toBe("listening");
  });

  it("records a missing foreground context honestly as null", () => {
    const s = run([{ type: "OPEN_TYPING", context: null }, { type: "EDIT", text: "q" }, { type: "SUBMIT", requestId: "r1", at: 0 }]);
    expect(s.pending?.context).toBeNull();
  });
});
