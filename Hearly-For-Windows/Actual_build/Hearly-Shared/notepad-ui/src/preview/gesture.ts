// PREVIEW ONLY. Simulates the native Alt+X gestures from APP_FOUNDATION_CONTRACT.md
// inside this page, so the lifecycle can be exercised in a browser. The real
// system-wide shortcut lives in windows/ (Hearly.Hotkey) and is not touched here.
//   short tap            -> "tap"        (after the 300 ms double-tap window)
//   hold >= 200 ms       -> "holdStart", release -> "holdEnd"
//   two short taps       -> "doubleTap"  (hands-free)
//   short tap + long press -> push-to-talk (holdStart/holdEnd), not a double tap

export const DOUBLE_TAP_WINDOW_MS = 300;
export const HOLD_THRESHOLD_MS = 200;

export type Gesture = "tap" | "doubleTap" | "holdStart" | "holdEnd";

export class ShortcutGesture {
  private down = false;
  private holding = false;
  private tapPending = false;
  private holdTimer: ReturnType<typeof setTimeout> | undefined;
  private tapTimer: ReturnType<typeof setTimeout> | undefined;

  constructor(private readonly emit: (g: Gesture) => void) {}

  keyDown() {
    if (this.down) return; // ignore auto-repeat
    this.down = true;
    // A second press inside the window: decide on release (double tap) or hold (push-to-talk).
    if (this.tapPending) clearTimeout(this.tapTimer);
    this.holdTimer = setTimeout(() => {
      if (!this.down) return;
      this.tapPending = false;
      this.holding = true;
      this.emit("holdStart");
    }, HOLD_THRESHOLD_MS);
  }

  keyUp() {
    if (!this.down) return;
    this.down = false;
    clearTimeout(this.holdTimer);
    if (this.holding) {
      this.holding = false;
      this.emit("holdEnd");
      return;
    }
    if (this.tapPending) {
      clearTimeout(this.tapTimer);
      this.tapPending = false;
      this.emit("doubleTap");
      return;
    }
    this.tapPending = true;
    this.tapTimer = setTimeout(() => {
      this.tapPending = false;
      this.emit("tap");
    }, DOUBLE_TAP_WINDOW_MS);
  }

  /** Drop any half-finished gesture (e.g. after a hands-free submit). */
  reset() {
    clearTimeout(this.holdTimer);
    clearTimeout(this.tapTimer);
    this.down = this.holding = this.tapPending = false;
  }
}
