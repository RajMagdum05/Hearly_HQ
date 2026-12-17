import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ShortcutGesture, type Gesture } from "../src/preview/gesture";

let out: Gesture[];
let g: ShortcutGesture;
beforeEach(() => {
  vi.useFakeTimers();
  out = [];
  g = new ShortcutGesture((x) => out.push(x));
});
afterEach(() => vi.useRealTimers());

const press = (ms: number) => {
  g.keyDown();
  vi.advanceTimersByTime(ms);
  g.keyUp();
};

describe("simulated Alt+X gestures", () => {
  it("short tap opens typing after the 300 ms window", () => {
    press(80);
    expect(out).toEqual([]);
    vi.advanceTimersByTime(299);
    expect(out).toEqual([]);
    vi.advanceTimersByTime(1);
    expect(out).toEqual(["tap"]);
  });

  it("hold of 200 ms starts voice, release submits", () => {
    g.keyDown();
    vi.advanceTimersByTime(199);
    expect(out).toEqual([]);
    vi.advanceTimersByTime(1);
    expect(out).toEqual(["holdStart"]);
    g.keyUp();
    expect(out).toEqual(["holdStart", "holdEnd"]);
  });

  it("two short taps are hands-free, not two taps", () => {
    press(60);
    vi.advanceTimersByTime(150);
    press(60);
    vi.advanceTimersByTime(1000);
    expect(out).toEqual(["doubleTap"]);
  });

  it("a long second press is push-to-talk, not a double tap", () => {
    press(60);
    vi.advanceTimersByTime(100);
    press(500);
    vi.advanceTimersByTime(1000);
    expect(out).toEqual(["holdStart", "holdEnd"]);
  });

  it("ignores key auto-repeat", () => {
    g.keyDown();
    g.keyDown();
    g.keyDown();
    vi.advanceTimersByTime(250);
    g.keyUp();
    expect(out).toEqual(["holdStart", "holdEnd"]);
  });
});
