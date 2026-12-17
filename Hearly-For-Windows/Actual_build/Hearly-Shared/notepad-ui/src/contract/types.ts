// DRAFT integration boundary, mirroring APP_FOUNDATION_CONTRACT.md
// ("Proposed integration boundary (not yet a wired API)").
// These are the notepad's view of the shape only. The native host (Codex)
// owns the real event system; nothing here registers hotkeys, opens the
// microphone or talks to a model. Replace with the agreed shared schema.

import type { Lesson } from "../lesson/schema";

export type InputType = "text" | "voice";

/** Foreground app captured by the native host before Hearly takes focus. */
export interface ForegroundContext {
  appName: string;
  windowTitle: string;
  processName?: string;
  /** ISO time the host captured it. */
  capturedAt: string;
}

export interface QuestionRequest {
  requestId: string;
  inputType: InputType;
  /** Typed text, or the transcript once STT exists. */
  text?: string;
  /** Ephemeral reference to host-held audio. Never audio bytes in the notepad. */
  audioRef?: { id: string; durationMs: number; simulated: true };
  /** null when the host could not identify a foreground window (reported honestly). */
  context: ForegroundContext | null;
  /** Previous requestId in this conversation, for follow-ups. */
  priorRequestId?: string;
  createdAt: string;
}

export type LessonResponse =
  | { requestId: string; status: "ok"; lesson: Lesson; warnings: string[] }
  | { requestId: string; status: "error"; error: HearlyError };

export interface HearlyError {
  code: "processing_failed" | "invalid_lesson" | "microphone_unavailable" | "no_context" | "timeout";
  /** Truthful, one line, calm (spec §10). */
  message: string;
  retryable: boolean;
}

/** What the notepad sends back to the host. */
export type NotepadIntent =
  | { type: "submit"; request: QuestionRequest }
  | { type: "cancel"; requestId: string }
  | { type: "dismiss" };

/** Anything that can answer a question. The simulated host is the only implementation for now. */
export interface QuestionHost {
  ask(request: QuestionRequest, signal: AbortSignal): Promise<LessonResponse>;
}
