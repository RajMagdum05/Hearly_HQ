// Stand-in for the native host + lesson pipeline. Returns fixture lessons after a
// delay, through the same validator real lessons will use. No network, no model,
// no microphone. Every lesson it returns is marked simulated.

import type { LessonResponse, QuestionHost, QuestionRequest } from "../contract/types";
import { fixtures } from "../lesson/fixtures";
import { validateLesson } from "../lesson/validate";

export interface SimulatedHostOptions {
  latencyMs?: number;
  /** When true, the next ask fails with a retryable processing error. */
  failNext?: () => boolean;
}

export function createSimulatedHost(opts: SimulatedHostOptions = {}): QuestionHost {
  const latency = opts.latencyMs ?? 1400;
  return {
    ask(request: QuestionRequest, signal: AbortSignal): Promise<LessonResponse> {
      return new Promise((resolve, reject) => {
        const timer = setTimeout(() => {
          if (opts.failNext?.()) {
            resolve({
              requestId: request.requestId,
              status: "error",
              error: { code: "processing_failed", message: "Simulated failure: the lesson could not be prepared.", retryable: true },
            });
            return;
          }
          const raw = request.priorRequestId ? fixtures.followup : fixtures.slidingWindow;
          const result = validateLesson({ ...raw, simulated: true });
          resolve(
            result.ok
              ? { requestId: request.requestId, status: "ok", lesson: result.lesson, warnings: result.warnings }
              : {
                  requestId: request.requestId,
                  status: "error",
                  error: { code: "invalid_lesson", message: "The lesson did not pass validation.", retryable: false },
                },
          );
        }, latency);
        signal.addEventListener("abort", () => {
          clearTimeout(timer);
          reject(new DOMException("Cancelled", "AbortError"));
        });
      });
    },
  };
}
