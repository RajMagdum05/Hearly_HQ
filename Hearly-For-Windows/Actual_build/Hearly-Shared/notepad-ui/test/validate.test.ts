import { describe, expect, it } from "vitest";
import { fixtures } from "../src/lesson/fixtures";
import { seedFromId, validateLesson } from "../src/lesson/validate";

describe("validateLesson", () => {
  it("accepts every simulated fixture without warnings", () => {
    for (const [name, raw] of Object.entries(fixtures)) {
      const r = validateLesson(raw);
      expect(r.ok, name).toBe(true);
      if (r.ok) {
        expect(r.warnings, name).toEqual([]);
        expect(r.lesson.simulated, name).toBe(true);
      }
    }
  });

  it("rejects structurally broken lessons", () => {
    expect(validateLesson(null).ok).toBe(false);
    expect(validateLesson({ ...fixtures.followup, schemaVersion: 2 }).ok).toBe(false);
    expect(validateLesson({ ...fixtures.followup, steps: [] }).ok).toBe(false);
    expect(validateLesson({ ...fixtures.followup, mode: "html" }).ok).toBe(false);
  });

  it("drops unsupported or unsafe actions with a warning instead of failing", () => {
    const raw = structuredClone(fixtures.slidingWindow) as { steps: Array<{ actions: unknown[] }> };
    raw.steps[0].actions.push(
      { type: "script", id: "x", code: "alert(1)" },
      { type: "write", id: "far", beat: 0, x: 9999, y: 10, text: "off canvas", size: 20, color: "ink" },
      { type: "window", id: "w9", beat: 0, target: "nope", from: 0, to: 1 },
    );
    const r = validateLesson(raw);
    expect(r.ok).toBe(true);
    if (!r.ok) return;
    expect(r.warnings).toHaveLength(3);
    const ids = r.lesson.steps[0].actions.map((a) => a.id);
    expect(ids).not.toContain("x");
    expect(ids).not.toContain("far");
    expect(ids).not.toContain("w9");
  });

  it("clamps durations and fills stable seeds", () => {
    const raw = structuredClone(fixtures.slidingWindow) as { steps: Array<{ durationMs: number; actions: Array<{ seed?: number }> }> };
    raw.steps[0].durationMs = 5;
    delete raw.steps[0].actions[0].seed;
    const r = validateLesson(raw);
    if (!r.ok) throw new Error("expected ok");
    expect(r.lesson.steps[0].durationMs).toBe(300);
    expect((r.lesson.steps[0].actions[0] as { seed: number }).seed).toBe(seedFromId("title"));
  });

  it("does not mark a lesson simulated unless it says so", () => {
    const r = validateLesson({ ...fixtures.followup, simulated: undefined });
    expect(r.ok && r.lesson.simulated).toBe(false);
  });
});
