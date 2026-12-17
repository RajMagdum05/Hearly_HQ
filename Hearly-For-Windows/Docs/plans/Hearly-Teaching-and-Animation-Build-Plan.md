# Hearly teaching and animation engine

Current implementation and verification are tracked in [development status](../DEVELOPMENT_STATUS.md). This document retains its original design and planning context.


## What we are building

Hearly answers a question with short spoken steps and drawings that follow the voice. It can explain the lecturer’s actual example using saved evidence, or teach a general concept using an example of its own. It draws on the live screen when the referenced content is still there. When the user has moved on, it teaches on the virtual notepad.

The first product test is a real question from a lecture: **“Why did he subtract 2?”** A successful answer identifies the right example, shows the actual `2` leaving the window, and explains why in a short spoken line.

## The complete flow

```text
User asks through the existing question entry point
  → Resolve what the question refers to
  → Select one of three evidence paths
  → Find the relevant lecture moment when needed
  → Read the selected screenshot when needed
  → Teaching LLM emits narration and drawing actions one step at a time
  → App validates each step and resolves where it can draw
  → TTS plays the line and the renderer draws against the audio clock
```

The vision model, teaching model, and renderer have separate jobs. Vision reports visible facts. The teaching LLM turns the evidence into a short lesson. Hearly owns placement, playback, and the final decision to switch to the notepad.

### Three automatic evidence paths

| Path | Example | What the teaching model receives |
| --- | --- | --- |
| Screenshot + transcript | “Why did he move this box to the right?” | The question, relevant lecturer’s words, and observations from the screenshot of that moment. |
| Transcript only | “Why did he say the second approach is faster?” | The question and the relevant lecturer’s words, if the reason was spoken. |
| Question only | “Show me how sliding window works.” | The question. Hearly can choose its own example and draw it on the notepad. |

Use the smallest set of evidence that supports the answer. “Just now” and “he said” favor recent lecture evidence. “This box” and “that line” may require the screen. These are clues, so evaluate them on real questions before treating them as rules. If a question refers to a specific lecture moment and the evidence is missing, tell the user briefly and label any illustrative example. Keep the user’s question separate from the lecturer’s transcript.

## Founder research before choosing models

1. Select a small batch of real lecture questions. Include all three paths, English and Hinglish, repeated examples, and a slide change just before a question. For each, record the correct lecture moment, the shortest answer that resolves the doubt, and the drawing that would help.
2. Compare two ways of solving the same doubt on those clips: explain from the visible frame alone, then explain with the recovered lecture moment. Check which questions actually benefit from Hearly’s history. Include a question for which there is no answer in the captured material.
3. Review lessons for four things: whether they answer the actual doubt, whether the drawing marks the right object, whether the voice and drawing feel connected, and how long the user waits for the first useful visual.
4. Compare open-weight candidates by task on the same held-out examples. Measure quality and speed on representative Windows laptops, including a CPU-only machine. Treat running cost, RAM, and where inference runs as separate decisions. Keep captured context and its indexes local under the active retention policy. Any hosted inference route needs separate approval before captured content is sent.

## Two tracks and who owns what

**Track 1 starts with retrieval. Track 2 starts with your creative decisions.** The teaching pipeline can use a text preview while the visual track is being designed. The renderers can use authored fixtures while the teaching model is being evaluated.

| Track | Owner | Work in order | Deliverable |
| --- | --- | --- | --- |
| **1. Retrieval and teaching** | **Codex** | Retrieval → vision accuracy test → model input/output contract → lecture and meeting examples → validated lesson output | Evidence and lesson fixtures that either renderer can play. |
| **2A. Creative direction** | **You** | Decide what appears on screen and on the notepad, how drawings move, and how they follow the spoken steps. | One approved storyboard for a lecture and one for a meeting. Rough sketches and spoken lines are enough. |
| **2B. Virtual notepad** | **Claude**, after your design handoff | Build the notepad layout, how content appears, and its drawing actions and transitions. Use authored lesson fixtures first. | A notepad that can play the approved storyboards using the shared lesson format. |
| **2C. Windows overlay and playback** | **Codex**, after your design handoff and the first retrieval milestone | Build target-to-screen mapping, live drawing, stale-target handling, and the playback coordinator. Use the same fixtures as Claude. | A live overlay that draws on verified targets and can hand playback to the notepad. |

**Shared handoff.** Codex owns the shared lesson contract and canonical fixtures. Agree on a first version before either renderer is built. Claude owns notepad layout and rendering files. Codex owns the Windows overlay, playback coordinator, evidence mapping, and shared contract. If either side needs a contract change, agree on it and update the fixture first. Codex integrates the renderers after each works on the same fixture.

### Your creative handoff for Track 2

- **Lecture storyboard:** Use the sliding-window example. Show what appears first, how the box moves, what the voice says during the movement, and how the same explanation looks if the slide is gone.
- **Meeting storyboard:** Pick one real question, such as “What did we agree to do next?” Decide whether to draw decisions and follow-ups, a timeline, or another layout. Show how missing owners and due dates appear. Decide when a spoken line without a drawing is enough.
- **For each storyboard:** Give the before and after state, placement, spoken wording, action order, and what happens if the user switches windows. You own the visual direction. Use the drawing actions needed by the approved storyboard for the first build.

## Phase specifications

**Track 1:** sections 2 → 3 → 4 → integration and measurement. **Track 2:** start the creative handoff in parallel, then use sections 1 and 5 to build the approved visual behavior. Section 1 is the first fixture for the visual track.

### 1. Prove one voiced lesson on the notepad

**Build:** Reuse the lesson schema, validator, and sliding-window fixture under `notepad/src/lesson/` where they fit. First play an authored lesson for `[2, 1, 5, 1, 3]` with a window of three cells. Start with writing, a box, highlighting, an arrow, and moving the box. Give objects stable IDs so the two occurrences of `1` can be distinguished.

| Spoken line | Drawing |
| --- | --- |
| “Start with 2, 1, and 5.” | Box the first three cells. |
| “As we slide right, the 2 leaves.” | Highlight the first cell and move the box one cell right. |
| “The next 1 enters, so eight becomes seven.” | Mark the fourth cell and show `8 − 2 + 1 = 7`. |

**Timing:** Start with one short audio segment per step. The renderer advances based on the actual playback position. Prefetch the next segment while the current one plays. For a cue inside a line, split the line into short timed clauses or use word timing when the chosen TTS supports it. Pause, replay, or cancel must affect voice and drawing together.

**Pass when:** The authored lesson plays in order, the box moves on cue, and pausing during a step freezes both the voice and drawing.

### 2. Build the three paths and local retrieval

**Build:** Reuse Hearly’s existing capture and transcript pipeline where possible. Record a source or session ID and capture time on each transcript segment and frame. Index transcript text and screenshot OCR text locally. Start with ranked keyword search. Add semantic search if the tests show misses on paraphrases. For a lecture-specific question, rank by relevance, source, and recency, then match transcript passages with frames from the same source and time window. Return only the evidence needed to answer. Remove index entries when their underlying records expire.

**Pass when:** The system retrieves the labeled passage and frame for an earlier-slide question, selects transcript only for a spoken explanation, and skips lecture retrieval for a standalone question. It must also handle missing evidence and keep separate examples from being mixed.

### 3. Constrain the vision model to screenshot observations

**Build:** Analyze only selected frames that add evidence. Give the vision model a fixed output shape for each frame: frame ID, relevant visible text or objects, groups or relationships it can see, and anything unreadable or absent. For the example above, the result should preserve the array order and which cells the box covers. Use OCR and a crop when a tiny digit or line of code matters. Cache observations by frame and requested detail when reusable.

Start with instructions and a few examples of correct outputs, including “unreadable” and “target absent.” Measure accuracy on held-out screenshots. Consider fine-tuning a suitable open-weight model only after identifying a recurring failure that prompting, OCR, cropping, or a better candidate fails to solve.

**Pass when:** The model reads the correct array and box in clear frames, preserves duplicate values by position, and reports uncertainty when a digit or target cannot be resolved.

Run this test against hand-labeled screenshots before connecting the teaching model. Record value/text accuracy, unsupported observations, missing targets, and inference time. When the model proposes a region, compare it with the labeled region. Save failures for repeat testing.

### 4. Make the teaching model produce complete, short lessons

**Build:** Pass the exact question and the selected evidence to the teaching model. Teach it with examples that start with the answer to the specific doubt, use conversational sentences, and stop once the explanation is complete. Use the user’s language where supported by the chosen voice. Each complete step should carry:

- A spoken line and optional delivery cue such as a pause or emphasis.
- A supported drawing action and the object ID it applies to.
- The cue for when the drawing appears, tied to the line or clause being spoken.
- The source for lecture-specific details and a corresponding notepad action if live drawing is unavailable.

**Teaching-model input format:** Use distinct fields for the exact current question, use case, selected evidence path, a short relevant history of previous user/Hearly turns, timestamped lecture or meeting excerpts with IDs, and frame-linked vision observations with target IDs and unreadable details. Attach only the available evidence. Prior chat can clarify a follow-up. Lecture and meeting claims should be grounded in the selected source evidence.

**Teaching-model output format:** Use a common lesson envelope regardless of the use case. Each step has a step ID, spoken line, optional delivery cue, evidence IDs, and an optional drawing command with action, target ID, audio-relative trigger, and fallback. Lecture examples should directly answer the doubt and animate one useful change per line. Meeting examples should answer the specific question and show relevant decisions or next actions, with owners and dates only when the source supports them. Add reviewed good/bad examples for both use cases. Keep separate examples for evaluation.

Validate the step before playing it. Check that the action is supported, the referenced objects exist, and the source matches the selected lecture moment. Where rules are deterministic, check them in code. For example, moving a three-cell window from cells 1–3 to 2–4 removes cell 1 and adds cell 4. If speech and action disagree or the evidence is uncertain, use the supported portion or explain the general idea with a labeled notepad example.

**Pass when:** With manually verified evidence, the model answers the actual doubt and draws the right cells. Then rerun the same questions with retrieved evidence. A failure in both runs points toward teaching or rendering. A failure that appears only in the second run points toward retrieval or vision.

### 5. Add live-screen drawing and the notepad fallback

**Build:** The model chooses a target ID. Hearly resolves it into a screen position using a verified target, such as an OCR rectangle tied to the captured window. Check that the target is still visible just before drawing and clear the overlay if the view changes. Account for display scaling and window position. If the slide has changed, the window has moved out of view, or a target is uncertain, draw the teaching scene on the notepad. If the user switches screens mid-lesson, clear the live mark and continue on the notepad when the current step has a valid fallback.

**What each renderer needs:** The Windows overlay receives the action, target ID, and timing cue. The target resolver supplies the source frame/window, captured bounds, and live screen rectangle after scaling and visibility checks. The notepad receives a scene with content and stable object IDs, plus actions like add, highlight, move, or write. For example, the lesson creates five numbered cells and targets the first cell by ID. The notepad computes cell positions from its layout and owns the animation between states. Both renderers use the same playback position.

**Pass when:** The mark lands on the right target across normal window and display changes. Switching slides before or during a lesson must never put an old mark on the new slide. The same explanation remains understandable on the notepad.

### 6. Measure speed and decide what to optimize

**Build:** Log elapsed times for question transcription, retrieval, vision, the first validated lesson step, first speech, and first useful visual. Avoid storing raw lecture content in diagnostic logs. Measure each path separately, with cold and warm models, and with evidence both cached and uncached. Send the first complete validated step to playback while later steps are still being produced.

**Pass when:** We can identify what dominates latency on each path and compare model candidates using the same clips and hardware. The main metric is **hotkey release to first correct, useful visual**. Track first audible speech, wrong-target rate, time to find the correct lecture moment, and whether users understood the explanation. Compare typical waits and slow cases. Set speed targets from actual measurements.

## The first implementation task when approved

**Codex starts with retrieval.** Inspect the existing Windows memory module and its indexes. Pick one captured lecture with timestamped transcript segments and screenshots. Label the expected results for a screenshot-plus-transcript question, a transcript-only question, and a question that needs neither. Implement or extend the smallest local retrieval path needed for that test. Inspect the exact evidence it returns before moving to standalone vision tests.

**In parallel, you start the creative storyboards.** Once you hand off the approved design and the shared lesson contract is agreed, Claude can build the notepad using authored fixtures. Codex can build Windows overlay and playback after the first retrieval milestone. The retrieval work can proceed while the storyboard is open.

## Research references

- [SQLite FTS5](https://www.sqlite.org/fts5.html) for ranked keyword retrieval.
- [ScreenSpot-Pro](https://arxiv.org/abs/2504.07981) for the challenge of finding small targets in high-resolution screenshots.
- [llama.cpp grammars](https://github.com/ggml-org/llama.cpp/blob/master/grammars/README.md) for one way to constrain model output shape.
- [ElevenLabs streaming speech with timing](https://elevenlabs.io/docs/api-reference/text-to-speech/stream-with-timestamps) as an example of timestamped TTS, without selecting a TTS provider.

This plan uses the existing Hearly docs and lesson files as starting points. Vision and teaching models, fine-tuning, and latency targets remain open pending tests. TTS is decided: Chatterbox primary, Kokoro fallback.
