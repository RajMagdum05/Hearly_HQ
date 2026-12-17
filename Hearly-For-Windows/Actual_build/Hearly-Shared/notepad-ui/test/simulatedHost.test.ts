import { describe, expect, it } from "vitest";
import { createSimulatedHost } from "../src/lifecycle/simulatedHost";
import type { QuestionRequest } from "../src/contract/types";

const req = (extra: Partial<QuestionRequest> = {}): QuestionRequest => ({
  requestId: "r1",
  inputType: "text",
  text: "q",
  context: null,
  createdAt: "2026-12-10T00:00:00Z",
  ...extra,
});

describe("simulated host", () => {
  it("returns a validated, simulated sketch lesson for a first question", async () => {
    const res = await createSimulatedHost({ latencyMs: 1 }).ask(req(), new AbortController().signal);
    expect(res.status).toBe("ok");
    if (res.status === "ok") {
      expect(res.lesson.simulated).toBe(true);
      expect(res.lesson.mode).toBe("sketch");
      expect(res.requestId).toBe("r1");
    }
  });

  it("returns the follow-up lesson when there is a prior request", async () => {
    const res = await createSimulatedHost({ latencyMs: 1 }).ask(req({ priorRequestId: "r0" }), new AbortController().signal);
    expect(res.status === "ok" && res.lesson.title).toMatch(/add up every window/);
  });

  it("reports a retryable error when told to fail", async () => {
    const res = await createSimulatedHost({ latencyMs: 1, failNext: () => true }).ask(req(), new AbortController().signal);
    expect(res).toMatchObject({ status: "error", error: { retryable: true } });
  });

  it("rejects with AbortError on cancel", async () => {
    const c = new AbortController();
    const p = createSimulatedHost({ latencyMs: 50 }).ask(req(), c.signal);
    c.abort();
    await expect(p).rejects.toMatchObject({ name: "AbortError" });
  });
});
