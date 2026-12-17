import { AnimatePresence, motion, useReducedMotion } from "motion/react";
import { useEffect, useRef } from "react";
import { AppIcon, FlatMark } from "../brand/SignalMark";
import { colors, reducedFade, springs } from "../design/tokens";
import { PHASE_LABEL, type LifecycleState } from "../lifecycle/machine";
import { Composer, type ComposerProps } from "./Composer";
import { Conversation } from "./Conversation";

export interface NotepadProps extends Omit<ComposerProps, "state" | "level"> {
  state: LifecycleState;
  level: number[];
  onRetry(): void;
  onDismiss(): void;
}

export function Notepad(props: NotepadProps) {
  const { state, onRetry, onDismiss, onCancel } = props;
  const { phase } = state;
  const reduce = useReducedMotion();
  const enter = reduce ? reducedFade : springs.gentle;
  const lesson = state.conversation.at(-1)?.lesson;
  const live = phase === "listening" || phase === "responding";
  const scrollRef = useRef<HTMLDivElement>(null);

  const headerLabel =
    phase === "responding" && lesson ? `${PHASE_LABEL.responding} · step ${state.stepIndex + 1} of ${lesson.steps.length}` : PHASE_LABEL[phase];

  useEffect(() => {
    const el = scrollRef.current;
    if (el) el.scrollTo?.({ top: el.scrollHeight, behavior: reduce ? "auto" : "smooth" });
  }, [state.conversation.length, state.stepIndex, phase, reduce]);

  // The notepad is its own window in the app, so Esc is handled document-wide:
  // cancel an active request, otherwise dismiss.
  const escRef = useRef<(e: globalThis.KeyboardEvent) => void>(() => {});
  escRef.current = (e) => {
    if (e.key !== "Escape" || e.defaultPrevented || !state.visible) return;
    e.preventDefault();
    if (phase === "typing" || phase === "listening" || phase === "processing") onCancel();
    else onDismiss();
  };
  useEffect(() => {
    const h = (e: globalThis.KeyboardEvent) => escRef.current(e);
    document.addEventListener("keydown", h);
    return () => document.removeEventListener("keydown", h);
  }, []);

  // Keep keyboard focus inside the notepad when the focused control unmounts
  // (e.g. the text box after submit), so Esc and Tab keep working.
  const sectionRef = useRef<HTMLElement>(null);
  useEffect(() => {
    const el = sectionRef.current;
    if (el && (document.activeElement === document.body || !document.activeElement)) el.focus({ preventScroll: true });
  }, [phase]);

  return (
    <AnimatePresence>
      {state.visible && (
        <motion.section
          key="notepad"
          className="np"
          role="dialog"
          aria-label="Hearly notepad"
          data-phase={phase}
          ref={sectionRef}
          tabIndex={-1}
          initial={reduce ? { opacity: 0 } : { opacity: 0, y: 12, scale: 0.98 }}
          animate={{ opacity: 1, y: 0, scale: 1, transition: enter }}
          exit={{ opacity: 0, transition: { duration: 0.12, ease: [0.4, 0, 1, 1] } }}
        >
          <header className="np__top">
            <FlatMark size={18} color={live ? colors.lime : "currentColor"} quiet={phase === "processing"} />
            <span className={`np__label np__label--${phase}`} data-testid="phase-label">
              {phase === "error" && <span className="dot dot--danger" aria-hidden="true" />}
              {phase === "listening" && <span className="dot dot--lime" aria-hidden="true" />}
              {headerLabel}
            </span>
            <span className="chip chip--sim" title="No real AI, microphone or transcription is connected">
              Simulated
            </span>
            <div className="cap">
              <button type="button" aria-label="Dismiss" title="Dismiss (Esc)" onClick={onDismiss}>
                <svg width="14" height="14" viewBox="0 0 14 14" aria-hidden="true">
                  <path d="M3 3l8 8M11 3l-8 8" stroke="currentColor" strokeWidth="1.5" strokeLinecap="round" />
                </svg>
              </button>
            </div>
          </header>

          <ContextChip state={state} />

          <div className="np__body" ref={scrollRef}>
            <AnimatePresence mode="popLayout" initial={false}>
              {state.conversation.length === 0 && phase !== "processing" && phase !== "error" ? (
                <motion.div key="empty" className="empty" initial={{ opacity: 0 }} animate={{ opacity: 1, transition: enter }} exit={{ opacity: 0, transition: { duration: 0.1 } }}>
                  <AppIcon size={48} />
                  <h2>Ask about what's on your screen</h2>
                  <p>
                    Tap <kbd>Alt</kbd>+<kbd>X</kbd> to type, hold to talk, or double tap for hands-free.
                  </p>
                </motion.div>
              ) : (
                <motion.div key="conv" initial={{ opacity: 0 }} animate={{ opacity: 1, transition: enter }}>
                  <Conversation state={state} />
                </motion.div>
              )}
            </AnimatePresence>

            {phase === "error" && state.error && (
              <motion.div className="error" role="alert" initial={{ opacity: 0, y: 6 }} animate={{ opacity: 1, y: 0, transition: enter }}>
                <span className="dot dot--danger" aria-hidden="true" />
                <p>{state.error.message}</p>
                <div className="error__actions">
                  <button type="button" className="btn btn--accent" onClick={onRetry} autoFocus>
                    {state.error.retryable && state.pending ? "Try again" : "OK"}
                  </button>
                  <button type="button" className="btn btn--ghost" onClick={onDismiss}>
                    Dismiss
                  </button>
                </div>
              </motion.div>
            )}
          </div>

          <footer className="np__dock">
            <Composer {...props} />
          </footer>

          <p className="sr-only" aria-live="polite" data-testid="announcer">
            Hearly: {headerLabel}
          </p>
        </motion.section>
      )}
    </AnimatePresence>
  );
}

function ContextChip({ state }: { state: LifecycleState }) {
  const c = state.context;
  if (state.phase === "ready" && !c) return null;
  return (
    <div className={`src ${c ? "" : "src--missing"}`} data-testid="context-chip">
      <b aria-hidden="true" />
      {c ? (
        <span>
          Asking about {c.appName} · {c.windowTitle}
        </span>
      ) : (
        <span>No foreground app detected. Hearly will answer without screen context.</span>
      )}
    </div>
  );
}
