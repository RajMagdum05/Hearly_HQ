import { act, render, screen, fireEvent } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { PreviewApp } from "../src/preview/PreviewApp";

const label = () => screen.getByTestId("phase-label").textContent;
const tick = async (ms: number) => act(async () => void vi.advanceTimersByTime(ms));

beforeEach(() => vi.useFakeTimers({ shouldAdvanceTime: true }));
afterEach(() => vi.useRealTimers());

describe("notepad lifecycle (UI)", () => {
  it("typing → processing → responding → follow-up, all keyboard", async () => {
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
    render(<PreviewApp latencyMs={500} />);
    expect(label()).toBe("Ready");
    expect(screen.getByText(/Ask about what's on your screen/)).toBeInTheDocument();
    expect(screen.queryByRole("combobox", { name: /app/i })).toBeNull(); // no manual app picker

    // Simulated Alt+X tap opens the focused composer.
    fireEvent.keyDown(window, { key: "x", code: "KeyX", altKey: true });
    fireEvent.keyUp(window, { key: "x", code: "KeyX", altKey: true });
    await tick(320);
    expect(label()).toBe("Typing");
    const box = screen.getByRole("textbox", { name: "Question" });
    expect(box).toHaveFocus();
    expect(screen.getByTestId("context-chip")).toHaveTextContent("Asking about VS Code · sliding_window.py");

    await user.type(box, "Why subtract the old number?{Enter}");
    expect(label()).toBe("Processing");
    expect(screen.getByTestId("question")).toHaveTextContent("Why subtract the old number?");

    await tick(520);
    expect(label()).toMatch(/^Responding · step 1 of 4$/);
    expect(screen.getByText("Simulated")).toBeInTheDocument();
    expect(screen.getByText(/Simulated lesson/)).toBeInTheDocument();

    for (let i = 0; i < 5; i++) await tick(6000); // steps advance one by one
    expect(label()).toBe("Follow-up");
    const follow = screen.getByRole("textbox", { name: "Follow-up question" });
    await user.type(follow, "Why not re-add?{Enter}");
    await tick(520);
    expect(label()).toMatch(/^Responding/);
    expect(screen.getAllByTestId("question")).toHaveLength(2);
  });

  it("Esc cancels an active request; dismiss and reopen keep the conversation", async () => {
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
    render(<PreviewApp latencyMs={500} />);
    await user.type(screen.getByRole("textbox", { name: "Question" }), "q{Enter}");
    expect(label()).toBe("Processing");
    await user.keyboard("{Escape}");
    expect(label()).toBe("Ready");
    await tick(1000); // late answer for the cancelled request is ignored
    expect(label()).toBe("Ready");

    await user.type(screen.getByRole("textbox", { name: "Question" }), "q2{Enter}");
    await tick(520);
    await user.click(screen.getByRole("button", { name: "Dismiss" }));
    expect(screen.getByText("no (dismissed)")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Reopen notepad" }));
    expect(label()).toBe("Follow-up");
    expect(screen.getAllByTestId("question")).toHaveLength(1);
  });

  it("hold shows Listening with a simulated meter, release submits a voice question", async () => {
    render(<PreviewApp latencyMs={500} />);
    fireEvent.keyDown(window, { key: "x", code: "KeyX", altKey: true });
    await tick(250);
    expect(label()).toBe("Listening…");
    expect(screen.getByText(/simulated mic/)).toBeInTheDocument();
    await tick(2000);
    fireEvent.keyUp(window, { key: "x", code: "KeyX" });
    expect(label()).toBe("Processing");
    expect(screen.getByTestId("question")).toHaveTextContent(/Voice question · 0:0[2-3] \(simulated, not transcribed\)/);
  });

  it("double tap is hands-free; the next Alt+X press submits", async () => {
    render(<PreviewApp latencyMs={500} />);
    const tap = () => {
      fireEvent.keyDown(window, { key: "x", code: "KeyX", altKey: true });
      fireEvent.keyUp(window, { key: "x", code: "KeyX" });
    };
    tap();
    await tick(100);
    tap();
    await tick(50);
    expect(label()).toBe("Listening…");
    expect(screen.getByText(/Hands-free/)).toBeInTheDocument();
    await tick(3000);
    expect(label()).toBe("Listening…"); // stays until told
    fireEvent.keyDown(window, { key: "x", code: "KeyX", altKey: true });
    expect(label()).toBe("Processing");
  });

  it("hands-free capture stops and submits itself at 60 seconds", async () => {
    render(<PreviewApp latencyMs={500} />);
    const tap = () => {
      fireEvent.keyDown(window, { key: "x", code: "KeyX", altKey: true });
      fireEvent.keyUp(window, { key: "x", code: "KeyX" });
    };
    tap();
    await tick(100);
    tap();
    await tick(60_050);
    expect(label()).toBe("Processing");
    expect(screen.getByTestId("question")).toHaveTextContent("Voice question · 0:60");
  });

  it("shows a truthful, recoverable error", async () => {
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
    render(<PreviewApp latencyMs={500} />);
    await user.click(screen.getByLabelText("Next request fails"));
    await user.type(screen.getByRole("textbox", { name: "Question" }), "q{Enter}");
    await tick(520);
    expect(label()).toBe("Error");
    expect(screen.getByRole("alert")).toHaveTextContent("Simulated failure");
    await user.click(screen.getByRole("button", { name: "Try again" }));
    expect(label()).toBe("Processing");
    await tick(520);
    expect(label()).toMatch(/^Responding/);
  });

  it("reports a missing foreground app instead of inventing one", async () => {
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
    render(<PreviewApp latencyMs={500} />);
    await user.click(screen.getByLabelText("Foreground app detected"));
    fireEvent.keyDown(window, { key: "x", code: "KeyX", altKey: true });
    fireEvent.keyUp(window, { key: "x", code: "KeyX" });
    await tick(320);
    expect(screen.getByTestId("context-chip")).toHaveTextContent("No foreground app detected");
  });
});

describe("composer context", () => {
  it("typing straight into the composer still attaches the host context", async () => {
    const user = userEvent.setup();
    render(<PreviewApp latencyMs={50} />);
    await user.type(screen.getByRole("textbox", { name: "Question" }), "q");
    expect(screen.getByTestId("context-chip")).toHaveTextContent("Asking about VS Code");
  });
});
