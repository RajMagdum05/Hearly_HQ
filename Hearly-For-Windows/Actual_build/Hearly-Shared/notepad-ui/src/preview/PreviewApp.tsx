// PREVIEW HARNESS ONLY: a desk backdrop, the notepad, and controls that stand in
// for the native host (Alt+X gestures, foreground context, failures). In the
// real app the WPF shell owns all of these.

import { MotionConfig } from "motion/react";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import type { ForegroundContext } from "../contract/types";
import { Notepad } from "../components/Notepad";
import { createSimulatedHost } from "../lifecycle/simulatedHost";
import { useLifecycle } from "../lifecycle/useLifecycle";
import { PHASE_LABEL } from "../lifecycle/machine";
import { ShortcutGesture } from "./gesture";

const SAMPLE_CONTEXT: Omit<ForegroundContext, "capturedAt"> = {
  appName: "VS Code",
  windowTitle: "sliding_window.py",
  processName: "Code.exe",
};

export function PreviewApp({ latencyMs = 1400 }: { latencyMs?: number }) {
  const [failNext, setFailNext] = useState(false);
  const [hasContext, setHasContext] = useState(true);
  const [theme, setTheme] = useState<"system" | "dark" | "light">("system");
  const failRef = useRef(failNext);
  failRef.current = failNext;
  const ctxRef = useRef(hasContext);
  ctxRef.current = hasContext;

  const host = useMemo(
    () =>
      createSimulatedHost({
        latencyMs,
        failNext: () => {
          if (!failRef.current) return false;
          setFailNext(false);
          return true;
        },
      }),
    [latencyMs],
  );
  const getContext = useCallback(
    () => (ctxRef.current ? { ...SAMPLE_CONTEXT, capturedAt: new Date().toISOString() } : null),
    [],
  );
  const now = useCallback(() => Date.now(), []);
  const lc = useLifecycle({ host, getContext, now });
  const lcRef = useRef(lc);
  lcRef.current = lc;

  // Simulated Alt+X, page-local only.
  const gesture = useMemo(
    () =>
      new ShortcutGesture((g) => {
        const l = lcRef.current;
        if (g === "tap") l.openTyping();
        else if (g === "doubleTap") l.startVoice("handsfree");
        else if (g === "holdStart") l.startVoice("hold");
        else if (g === "holdEnd" && l.state.phase === "listening" && l.state.voice?.mode === "hold") l.submit();
      }),
    [],
  );
  const shortcutDown = useCallback(() => {
    const l = lcRef.current;
    if (l.state.phase === "listening" && l.state.voice?.mode === "handsfree") {
      gesture.reset(); // next press in hands-free submits
      l.submit();
      return;
    }
    if (!l.state.visible) l.reopen();
    gesture.keyDown();
  }, [gesture]);
  const shortcutUp = useCallback(() => gesture.keyUp(), [gesture]);

  useEffect(() => {
    const isAltX = (e: KeyboardEvent) => e.altKey && (e.key === "x" || e.key === "X" || e.code === "KeyX");
    const down = (e: KeyboardEvent) => {
      if (!isAltX(e)) return;
      e.preventDefault();
      if (!e.repeat) shortcutDown();
    };
    const up = (e: KeyboardEvent) => {
      if (e.code === "KeyX" || e.key === "Alt") shortcutUp();
    };
    window.addEventListener("keydown", down);
    window.addEventListener("keyup", up);
    return () => {
      window.removeEventListener("keydown", down);
      window.removeEventListener("keyup", up);
    };
  }, [shortcutDown, shortcutUp]);

  const { state } = lc;
  return (
    <MotionConfig reducedMotion="user">
      <main className="desk" data-theme={theme}>
        <aside className="sim" aria-label="Simulated host controls">
          <h1>Hearly notepad · lifecycle preview</h1>
          <p className="sim__note">
            Everything here is simulated: no AI, no microphone, no transcription, no system-wide hotkey. Alt+X works only while this
            page has focus.
          </p>
          <button
            type="button"
            className="btn btn--key"
            onPointerDown={(e) => {
              e.currentTarget.setPointerCapture?.(e.pointerId);
              shortcutDown();
            }}
            onPointerUp={shortcutUp}
          >
            Alt+X <span>tap · hold · double tap</span>
          </button>
          <label className="sim__row">
            <input type="checkbox" checked={hasContext} onChange={(e) => setHasContext(e.target.checked)} /> Foreground app detected
          </label>
          <label className="sim__row">
            <input type="checkbox" checked={failNext} onChange={(e) => setFailNext(e.target.checked)} /> Next request fails
          </label>
          <label className="sim__row">
            Theme{" "}
            <select value={theme} onChange={(e) => setTheme(e.target.value as typeof theme)}>
              <option value="system">Follow system</option>
              <option value="dark">Dark</option>
              <option value="light">Light</option>
            </select>
          </label>
          {!state.visible && (
            <button type="button" className="btn btn--accent" onClick={lc.reopen}>
              Reopen notepad
            </button>
          )}
          <dl className="sim__state">
            <dt>State</dt>
            <dd data-testid="sim-phase">{PHASE_LABEL[state.phase]}</dd>
            <dt>Visible</dt>
            <dd>{state.visible ? "yes" : "no (dismissed)"}</dd>
            <dt>Turns</dt>
            <dd>{state.conversation.length}</dd>
          </dl>
        </aside>
        <div className="desk__stage">
          <Notepad
            state={state}
            level={lc.level}
            now={now}
            onEdit={lc.edit}
            onSubmit={lc.submit}
            onCancel={lc.cancel}
            onRetry={lc.retry}
            onDismiss={lc.dismiss}
            onHoldMicStart={() => lc.startVoice("hold")}
            onHoldMicEnd={() => {
              const l = lcRef.current;
              if (l.state.phase === "listening" && l.state.voice?.mode === "hold") l.submit();
            }}
          />
        </div>
      </main>
    </MotionConfig>
  );
}
