# Hearly animation engine — creative working brief

Open References for the recordings and reference notes. Open Sketches for a founder worksheet you can fill in by hand. These are planning materials. The look, motion and build choices remain open for your approval.

## Experience we want

A learner asks why something happened. Hearly uses the relevant lecture or meeting evidence to produce short spoken steps. Each visual makes a specific part easier to understand. Three paths can feed the same player: screenshot plus transcript, transcript only, or a standalone question. Relevant chat history clarifies follow-ups. Retrieval, vision and lesson generation are upstream. A saved script should exercise the entire player on its own.

Every explanation has a temporary interactive notepad. While the relevant target is visible and verified, teach on both surfaces with one voice. A live mark identifies what the speaker means. The notepad tells the story through a worked example, a sequence or a branching diagram. Coordinate both drawings with the spoken step. Prefer point-wise answers when requested.

If the slide changes, the user switches apps, or the target can no longer be located, clear the live mark and carry the story forward on the notepad. Include enough of the original example for the remaining steps to make sense on their own. Previous, Next and Replay navigate the explanation. On dismissal, stop playback and clear the temporary lesson, audio and drawings. Source records follow their separate retention rules.

Suggested interaction for founder review: let a learner predict what changes and then reveal it, with an option to continue immediately. The explanation can finish without an answer.

## The handoff between words and motion

Every step needs a stable ID, spoken line, optional delivery cue, optional visual action, target object ID, playback cue, and an alternative for the notepad if the live target disappears. The model selects the idea and object. The app verifies the target, resolves coordinates, lays out the diagram, and times drawing to actual audio playback. Proposed starting actions: write, connect, highlight, box, move and clear. Keep the design usable with different model and voice providers.

## Build order once approved

1. Founder approves two short storyboards: a lecture change and a meeting recap. Decide what remains visible between steps, what is emphasized and what triggers each movement.
2. Codex inspects the existing notepad schema and fixtures, then defines the smallest shared lesson format for both stories. Test that each step references a real object, can be replayed, and still makes sense on the notepad.
3. Claude designs the original notepad presentation and renders both approved stories from authored fixtures. Test a third, unfamiliar example with the same actions.
4. Codex connects audio, pause, previous/next, replay and cleanup. Verify that seeking restores the intended visual state and audio position together. Dismiss mid-sentence and check that no queued action or speech continues.
5. Codex adapts the public Clicky Windows reference's click-through overlay and pointer motion. Test a known target, monitor scaling, then a changing slide. If the target disappears, clear the mark and continue the lesson on the notepad.
6. Connect validated teaching-model output. Measure time to first correct visual, audio sync, wrong targets and successful recovery on a CPU-only laptop as well as the development machine.

## Responsibilities

Founder owns the creative choices. Claude owns notepad layout and visual transitions. Codex owns the shared contract, playback state, Windows placement, fallback and integration tests. Both implementers use the same fixtures. HeyClicky is the main interaction reference. Its public pointer implementation is a reuse candidate; the newer drawing system is a behavioral reference. Preserve applicable attribution if code is adapted.
