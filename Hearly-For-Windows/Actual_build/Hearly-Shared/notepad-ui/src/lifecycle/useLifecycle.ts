// Wires the pure reducer to a QuestionHost, the 60 s voice limit, simulated
// step playback and a simulated mic level. The mic level is synthetic: this
// preview never opens a microphone.

import { useCallback, useEffect, useReducer, useRef, useState } from "react";
import type { ForegroundContext, QuestionHost } from "../contract/types";
import { initialState, reduce, VOICE_LIMIT_MS, type VoiceMode } from "./machine";

let counter = 0;
export const newRequestId = () => `req_${Date.now().toString(36)}_${(++counter).toString(36)}`;

export interface LifecycleOptions {
  host: QuestionHost;
  /** Host-captured foreground app; the notepad never asks the user to pick one. */
  getContext: () => ForegroundContext | null;
  now?: () => number;
}

export function useLifecycle({ host, getContext, now = Date.now }: LifecycleOptions) {
  const [state, dispatch] = useReducer(reduce, initialState);
  const [level, setLevel] = useState<number[]>(() => Array(7).fill(0));

  // Processing: ask the host; abort on cancel/dismiss/retry change.
  const pendingId = state.phase === "processing" ? state.pending?.requestId : undefined;
  const pendingRef = useRef(state.pending);
  pendingRef.current = state.pending;
  useEffect(() => {
    const request = pendingRef.current;
    if (!pendingId || !request) return;
    const ctrl = new AbortController();
    host.ask(request, ctrl.signal).then(
      (res) =>
        res.status === "ok"
          ? dispatch({ type: "RESPONSE_OK", requestId: res.requestId, lesson: res.lesson, warnings: res.warnings })
          : dispatch({ type: "RESPONSE_ERROR", requestId: res.requestId, error: res.error }),
      (err: unknown) => {
        if ((err as Error)?.name !== "AbortError")
          dispatch({ type: "RESPONSE_ERROR", requestId: request.requestId, error: { code: "processing_failed", message: "Something went wrong preparing the answer.", retryable: true } });
      },
    );
    return () => ctrl.abort();
    // re-run on each new attempt (retry keeps the id but re-enters processing)
  }, [pendingId, state.phase, host]);

  // Listening: enforce the 60 s cap and animate a simulated level meter.
  const voiceStart = state.voice?.startedAt;
  useEffect(() => {
    if (state.phase !== "listening" || voiceStart === undefined) return;
    const left = Math.max(0, VOICE_LIMIT_MS - (now() - voiceStart));
    const cap = setTimeout(() => dispatch({ type: "SUBMIT", requestId: newRequestId(), at: voiceStart + VOICE_LIMIT_MS }), left);
    let t = 0;
    const meter = setInterval(() => {
      t += 1;
      setLevel(Array.from({ length: 7 }, (_, i) => 0.25 + 0.6 * Math.abs(Math.sin(t * 0.45 + i * 0.9)) * (0.6 + 0.4 * Math.sin(t * 0.13))));
    }, 80);
    return () => {
      clearTimeout(cap);
      clearInterval(meter);
      setLevel(Array(7).fill(0));
    };
  }, [state.phase, voiceStart, now]);

  // Responding: simulated playback walks the steps by their durations, then Follow-up.
  const lesson = state.conversation.at(-1)?.lesson;
  useEffect(() => {
    if (state.phase !== "responding" || !lesson) return;
    const step = lesson.steps[state.stepIndex];
    const t = setTimeout(() => {
      if (state.stepIndex < lesson.steps.length - 1) dispatch({ type: "STEP", index: state.stepIndex + 1 });
      else dispatch({ type: "RESPONSE_DONE" });
    }, step.durationMs);
    return () => clearTimeout(t);
  }, [state.phase, state.stepIndex, lesson]);

  const actions = {
    openTyping: useCallback(() => dispatch({ type: "OPEN_TYPING", context: getContext() }), [getContext]),
    edit: useCallback(
      (text: string) => {
        // Starting to type from Ready/Follow-up asks the host for the current context first
        // (the host keeps the last foreground app when Hearly itself has focus).
        if (state.phase !== "typing") dispatch({ type: "OPEN_TYPING", context: getContext() });
        dispatch({ type: "EDIT", text });
      },
      [state.phase, getContext],
    ),
    startVoice: useCallback((mode: VoiceMode) => dispatch({ type: "START_VOICE", mode, context: getContext(), at: now() }), [getContext, now]),
    submit: useCallback(() => dispatch({ type: "SUBMIT", requestId: newRequestId(), at: now() }), [now]),
    cancel: useCallback(() => dispatch({ type: "CANCEL" }), []),
    retry: useCallback(() => dispatch({ type: "RETRY" }), []),
    dismiss: useCallback(() => dispatch({ type: "DISMISS" }), []),
    reopen: useCallback(() => dispatch({ type: "REOPEN" }), []),
    fail: useCallback((message: string) => dispatch({ type: "FAIL", error: { code: "microphone_unavailable", message, retryable: false } }), []),
  };
  return { state, level, ...actions };
}
