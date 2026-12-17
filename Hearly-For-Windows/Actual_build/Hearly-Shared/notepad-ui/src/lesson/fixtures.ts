import slidingWindow from "./fixtures/sliding-window.sketch.json";
import followup from "./fixtures/followup.read.json";

/** Raw, unvalidated simulated lessons: they go through validateLesson like real output will. */
export const fixtures = { slidingWindow, followup } as const satisfies Record<string, unknown>;
export type FixtureName = keyof typeof fixtures;
