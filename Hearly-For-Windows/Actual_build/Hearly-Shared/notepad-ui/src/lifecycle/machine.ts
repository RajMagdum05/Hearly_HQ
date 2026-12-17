// Pure lifecycle reducer for the question/lesson flow in APP_FOUNDATION_CONTRACT.md:
//   Ready/Typing -> Listening (voice only) -> Processing -> Responding -> Follow-up.
//   Error is truthful and recoverable. Follow-up stays open until dismissed.
// No timers, I/O or randomness here, so every transition is unit-testable.

import type { ForegroundContext, HearlyError, QuestionRequest } from "../contract/types";
import type { Lesson } from "../lesson/schema";

export type Phase = "ready" | "typing" | "listening" | "processing" | "responding" | "followup" | "error";

/** Exact user-facing lifecycle labels. */
export const PHASE_LABEL: Record<Phase, string> = {
  ready: "Ready",
  typing: "Typing",
  listening: "Listening…",
  processing: "Processing",
  responding: "Responding",
  followup: "Follow-up",
  error: "Error",
};

/** Local question audio is bounded to 60 s, then stopped and submitted. */
export const VOICE_LIMIT_MS = 60_000;

export type VoiceMode = "hold" | "handsfree";

export interface Turn {
  request: QuestionRequest;
  lesson: Lesson;
  warnings: string[];
}

export interface LifecycleState {
  phase: Phase;
  /** false after Dismiss; conversation is kept for reopen. */
  visible: boolean;
  draft: string;
  context: ForegroundContext | null;
  voice: { mode: VoiceMode; startedAt: number } | null;
  /** The request in flight (processing) or that failed (error). */
  pending: QuestionRequest | null;
  conversation: Turn[];
  stepIndex: number;
  error: HearlyError | null;
}

export type LifecycleEvent =
  | { type: "OPEN_TYPING"; context: ForegroundContext | null }
  | { type: "EDIT"; text: string }
  | { type: "START_VOICE"; mode: VoiceMode; context: ForegroundContext | null; at: number }
  | { type: "SUBMIT"; requestId: string; at: number }
  | { type: "CANCEL" }
  | { type: "RESPONSE_OK"; requestId: string; lesson: Lesson; warnings: string[] }
  | { type: "RESPONSE_ERROR"; requestId: string; error: HearlyError }
  | { type: "FAIL"; error: HearlyError }
  | { type: "STEP"; index: number }
  | { type: "RESPONSE_DONE" }
  | { type: "RETRY" }
  | { type: "DISMISS" }
  | { type: "REOPEN" };

export const initialState: LifecycleState = {
  phase: "ready",
  visible: true,
  draft: "",
  context: null,
  voice: null,
  pending: null,
  conversation: [],
  stepIndex: 0,
  error: null,
};

/** Where to go when nothing is active: keep the last lesson open as Follow-up. */
const restPhase = (s: LifecycleState): Phase => (s.conversation.length ? "followup" : "ready");
const lastRequestId = (s: LifecycleState) => s.conversation.at(-1)?.request.requestId;
const isActive = (p: Phase) => p === "listening" || p === "processing";

export function reduce(s: LifecycleState, e: LifecycleEvent): LifecycleState {
  switch (e.type) {
    case "OPEN_TYPING":
      if (isActive(s.phase)) return s;
      return { ...s, phase: "typing", visible: true, context: e.context ?? s.context, error: null };

    case "EDIT":
      // Typing into the composer from Ready, Responding or Follow-up moves to Typing.
      if (s.phase !== "typing" && s.phase !== "followup" && s.phase !== "ready" && s.phase !== "responding") return s;
      return { ...s, draft: e.text, phase: "typing", visible: true };

    case "START_VOICE":
      if (isActive(s.phase)) return s;
      return {
        ...s,
        phase: "listening",
        visible: true,
        context: e.context ?? s.context,
        voice: { mode: e.mode, startedAt: e.at },
        error: null,
      };

    case "SUBMIT": {
      const createdAt = new Date(e.at).toISOString();
      const prior = lastRequestId(s);
      if (s.phase === "typing") {
        const text = s.draft.trim();
        if (!text) return s;
        const request: QuestionRequest = { requestId: e.requestId, inputType: "text", text, context: s.context, priorRequestId: prior, createdAt };
        return { ...s, phase: "processing", draft: "", pending: request, error: null };
      }
      if (s.phase === "listening" && s.voice) {
        const durationMs = Math.min(VOICE_LIMIT_MS, Math.max(0, e.at - s.voice.startedAt));
        const request: QuestionRequest = {
          requestId: e.requestId,
          inputType: "voice",
          audioRef: { id: `sim-audio-${e.requestId}`, durationMs, simulated: true },
          context: s.context,
          priorRequestId: prior,
          createdAt,
        };
        return { ...s, phase: "processing", voice: null, pending: request, error: null };
      }
      return s;
    }

    case "CANCEL":
      // Esc or Cancel discards the active request; the last lesson stays.
      if (s.phase === "typing") return { ...s, phase: restPhase(s), draft: "" };
      if (isActive(s.phase)) return { ...s, phase: restPhase(s), voice: null, pending: null };
      return s;

    case "RESPONSE_OK":
      // Ignore late answers for cancelled or superseded requests.
      if (s.phase !== "processing" || s.pending?.requestId !== e.requestId) return s;
      return {
        ...s,
        phase: "responding",
        pending: null,
        stepIndex: 0,
        conversation: [...s.conversation, { request: s.pending, lesson: e.lesson, warnings: e.warnings }],
      };

    case "RESPONSE_ERROR":
      if (s.phase !== "processing" || s.pending?.requestId !== e.requestId) return s;
      return { ...s, phase: "error", error: e.error };

    case "FAIL":
      if (s.phase === "error") return s;
      return { ...s, phase: "error", voice: null, error: e.error };

    case "STEP": {
      if (s.phase !== "responding" && s.phase !== "followup") return s;
      const steps = s.conversation.at(-1)?.lesson.steps.length ?? 0;
      return { ...s, stepIndex: Math.max(0, Math.min(steps - 1, e.index)) };
    }

    case "RESPONSE_DONE":
      if (s.phase !== "responding") return s;
      return { ...s, phase: "followup" };

    case "RETRY":
      if (s.phase !== "error") return s;
      if (s.pending && s.error?.retryable) return { ...s, phase: "processing", error: null };
      return { ...s, phase: restPhase(s), pending: null, error: null };

    case "DISMISS":
      // Collapses without losing conversation; any active request is discarded.
      return {
        ...s,
        visible: false,
        phase: isActive(s.phase) || s.phase === "typing" || s.phase === "error" ? restPhase(s) : s.phase === "responding" ? "followup" : s.phase,
        voice: null,
        pending: null,
        error: null,
      };

    case "REOPEN":
      return { ...s, visible: true };
  }
}
