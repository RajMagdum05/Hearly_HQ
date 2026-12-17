import { useEffect, useRef, useState, type KeyboardEvent } from "react";
import { PHASE_LABEL, VOICE_LIMIT_MS, type LifecycleState } from "../lifecycle/machine";

export interface ComposerProps {
  state: LifecycleState;
  level: number[];
  now: () => number;
  onEdit(text: string): void;
  onSubmit(): void;
  onCancel(): void;
  onHoldMicStart(): void;
  onHoldMicEnd(): void;
}

const fmt = (ms: number) => {
  const s = Math.floor(ms / 1000);
  return `${Math.floor(s / 60)}:${String(s % 60).padStart(2, "0")}`;
};

/** One composer for typing and voice (foundation contract). No app picker: context comes from the host. */
export function Composer({ state, level, now, onEdit, onSubmit, onCancel, onHoldMicStart, onHoldMicEnd }: ComposerProps) {
  const { phase } = state;
  const inputRef = useRef<HTMLTextAreaElement>(null);

  useEffect(() => {
    if (phase === "typing") inputRef.current?.focus();
  }, [phase]);

  if (phase === "listening" && state.voice) return <ListeningBar state={state} level={level} now={now} onSubmit={onSubmit} onCancel={onCancel} />;

  if (phase === "processing")
    return (
      <div className="composer composer--busy" role="group" aria-label="Question in progress">
        <span className="shimmer">{PHASE_LABEL.processing}</span>
        <button type="button" className="btn btn--ghost" onClick={onCancel}>
          Cancel
        </button>
      </div>
    );

  if (phase === "error") return null;

  const hasLesson = state.conversation.length > 0;
  const onKey = (e: KeyboardEvent<HTMLTextAreaElement>) => {
    if (e.key === "Enter" && !e.shiftKey) {
      e.preventDefault();
      onSubmit();
    }
  };

  return (
    <div className="composer" role="group" aria-label="Ask Hearly">
      <textarea
        ref={inputRef}
        className="composer__input"
        rows={1}
        value={state.draft}
        placeholder={hasLesson ? "Ask a follow-up…" : "Ask about what's on your screen…"}
        aria-label={hasLesson ? "Follow-up question" : "Question"}
        onChange={(e) => onEdit(e.target.value)}
        onKeyDown={onKey}
      />
      <button
        type="button"
        className="iconbtn"
        aria-label="Hold to talk (simulated microphone)"
        title="Hold to talk"
        onPointerDown={(e) => {
          e.currentTarget.setPointerCapture?.(e.pointerId);
          onHoldMicStart();
        }}
        onPointerUp={onHoldMicEnd}
        onPointerCancel={onCancel}
        onKeyDown={(e) => {
          if ((e.key === " " || e.key === "Enter") && !e.repeat) {
            e.preventDefault();
            onHoldMicStart();
          }
        }}
        onKeyUp={(e) => {
          if (e.key === " " || e.key === "Enter") {
            e.preventDefault();
            onHoldMicEnd();
          }
        }}
      >
        <MicIcon />
      </button>
      <button type="button" className="iconbtn iconbtn--accent" aria-label="Send" disabled={!state.draft.trim()} onClick={onSubmit}>
        <SendIcon />
      </button>
    </div>
  );
}

function ListeningBar({ state, level, now, onSubmit, onCancel }: Pick<ComposerProps, "state" | "level" | "now" | "onSubmit" | "onCancel">) {
  const [, force] = useState(0);
  useEffect(() => {
    const t = setInterval(() => force((n) => n + 1), 250);
    return () => clearInterval(t);
  }, []);
  const elapsed = Math.min(VOICE_LIMIT_MS, now() - (state.voice?.startedAt ?? now()));
  const handsfree = state.voice?.mode === "handsfree";
  return (
    <div className="composer composer--listening" role="group" aria-label="Listening">
      <div className="meter" aria-hidden="true">
        {level.map((v, i) => (
          <i key={i} style={{ height: `${Math.max(4, Math.round(v * 22))}px` }} />
        ))}
      </div>
      <div className="listening__text">
        <span className="listening__label">{PHASE_LABEL.listening}</span>
        <span className="listening__hint">
          {handsfree ? "Hands-free · press Alt+X or Stop and send" : "Release Alt+X to send"} · simulated mic
        </span>
      </div>
      <span className="tm" aria-label="Recording time">
        {fmt(elapsed)} / {fmt(VOICE_LIMIT_MS)}
      </span>
      <button type="button" className="btn btn--accent" onClick={onSubmit}>
        Stop and send
      </button>
      <button type="button" className="btn btn--ghost" onClick={onCancel}>
        Cancel
      </button>
    </div>
  );
}

const MicIcon = () => (
  <svg width="16" height="16" viewBox="0 0 16 16" aria-hidden="true">
    <rect x="5.5" y="1.5" width="5" height="8.5" rx="2.5" fill="none" stroke="currentColor" strokeWidth="1.4" />
    <path d="M3 7.5a5 5 0 0 0 10 0M8 12.5V15" fill="none" stroke="currentColor" strokeWidth="1.4" strokeLinecap="round" />
  </svg>
);
const SendIcon = () => (
  <svg width="16" height="16" viewBox="0 0 16 16" aria-hidden="true">
    <path d="M8 13V3M3.5 7.5 8 3l4.5 4.5" fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round" />
  </svg>
);
