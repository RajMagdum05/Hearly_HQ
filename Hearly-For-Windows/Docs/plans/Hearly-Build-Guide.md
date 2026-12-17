# Hearly | Founder’s build guide

Current implementation and verification are tracked in [development status](../DEVELOPMENT_STATUS.md). This document retains its original design and planning context.

9 December 2026 · Proposed execution order for the Windows project

**Open here each day. Current task G0.1.** Write one ideal explanation below in your own voice. Next engineering task G2.1. Everything else can wait.

Hearly remembers what you heard and saw during a session you enabled. Ask naturally, recover the right moment, and understand it through a short spoken explanation you can interrupt. A ten-minute recap and a one-line code question use the same memory.

This guide organizes the existing HEARLY_CONTEXT, v1 Architecture and DEVELOPMENT_PLAN. Preserve their decisions. New targets and experiments here are proposals. The loopback document reports previous native checks. Recheck locally before marking anything complete. Model availability, speed and quality remain unverified.

## How to work without losing focus

Keep one engineering checkbox active across the project. Keep one optional design exercise. Work in the same repository. Use a separate chat per group if helpful, with this guide, the architecture, current ID and last test result. Never restart working components by default.

For EVERY numbered item below, use this cycle, even for saving one field.

1. Explain the input, transformation and output using one real example. Predict the result.
2. Inspect existing implementation and tests. Identify the smallest missing behavior.
3. Practice on a fixed synthetic input. Inspect actual intermediate values locally.
4. Implement that behavior in the real module behind a testable interface.
5. Test normal, empty, wrong, delayed and cancelled input where relevant. For writes, read back by ID, compare values, check isolation, expire/delete, query again.
6. Connect to the preceding module. Replay the same fixture. Record expected versus observed, duration, failure and next ID. Keep synthetic fixtures. Avoid private content in logs.
7. Advance only when the check passes or explicitly document the limitation. A mock proves only its own boundary.

Session log template | Date / ID / files / test command / expected / observed / limitation / next single action.

## G0 · Define what excellent feels like

- [ ] 0.1 Spend 25 minutes writing a 20-second lesson. Use the example below. Read it aloud. Mark the exact word when the highlight moves. Write one interruption and response. Stop here today if needed.
- [ ] 0.2 Create a two-minute synthetic recording. At 00:20 show the loop below, at 00:35 explain its boundary, at 01:10 replace it with a different loop. Include silence and a static screen. Write the expected timestamps, exact lines and answers manually.
- [ ] 0.3 Make a separate ten-minute mock meeting. Include a proposal later reversed, a final decision, an owner, an unspecified deadline and a silent slide. Ask for the recap, deadline and slide. Require the final decision and an honest unknown.
- [ ] 0.4 Feed hand-written evidence to the lesson prototype before capture is finished. This separates teaching mistakes from memory mistakes.

### The first lesson to direct

The screen showed a = [4, 7, 9] and for i in range(len(a)). The instructor said indexing starts at zero. Now another slide is visible. Ask “Why didn't it print the third element?” Assume the next line was print(a[i]) and include it in the fixture.

| Spoken beat | What the user sees | Why |
|---|---|---|
| It does print the third element. Its index is two. | Restore the historical frame with time. Underline a[i]. | Correct the premise immediately. |
| Count the positions from zero with me. | Draw 4, 7, 9. Reveal 0, 1, 2 underneath. | Separate values from positions. |
| When i reaches two, Python prints nine. | Move pointer to 2, highlight 9, append 9 to output after 4 and 7. | Connect execution to the result. |

Interrupt with “मग 3 का नाही?” Stop playback. Keep the array visible. Say “इथे 3 म्हणजे किती elements आहेत. शेवटचा index 2 आहे. a[3] साठी चौथा element लागेल.” Show an empty dashed fourth slot only as an illustration. Marathi is a desired test case. Verify transcription and voice support separately. Offer text when speech quality fails.

## G1 · Session ownership and shared clock

- [ ] 1.1 Inventory App, Companion, Hotkey, Audio, Listen and matching tests. Record build and test results separately. Preserve uncommitted work.
- [ ] 1.2 Define Off → Selecting → Active → Paused → Stopped. Handle permission denial, source closure, lock, sleep and restart. Require deliberate resume after source loss. Off means zero capture.
- [ ] 1.3 Bind selected window and audio process separately. Preview both names. Warn about shared browser processes. Show capture, microphone and network states independently. Explain consent and cloud processing before enabling.
- [ ] 1.4 Assign session ID, source ID, event ID, monotonic start/end and wall-clock anchor. Timestamp capture, independently record processing completion. Delay one transcription by five seconds and verify alignment stays fixed.
- [ ] 1.5 Use bounded queues. On overload expose a coverage gap. Cancel pending work on stop and reject late results. Test rapid pause/resume and source switching.

## G2 · Hear the selected computer audio

- [ ] 2.1 Read docs/process-loopback-prototype.md. Reproduce native tone, exclusion and cancellation checks. Record frame counts and peaks. No microphone required.
- [ ] 2.2 With permitted test media compare speakers, headphones, system mute, app mute, unrelated app and another browser tab. Record leaks. Process selection cannot guarantee tab isolation.
- [ ] 2.3 Convert stereo PCM to normalized mono, then resample continuously to 16 kHz. Preserve filter state across callbacks. A ten-second input should yield about 160,000 samples after flushing. Check clipping, silence and boundary clicks.
- [ ] 2.4 Feed model-sized frames to local Silero ONNX. Inspect speech probabilities. Tune start/end thresholds, short pre-roll and trailing silence against labeled quiet speech, music, keyboard and pauses. Count missed words and false activations.
- [ ] 2.5 Keep a bounded temporary speech buffer. Flush on natural pauses or duration cap. Preserve original time offsets across skipped silence. Exclude Hearly playback and test simultaneous tutorial playback.
- [ ] 2.6 Document limits. Speech detection cannot identify the intended speaker inside a mixed stream. A remote speaker’s background conversation can survive. Local microphone speech in a meeting may be absent from playback. Label coverage accordingly.

## G3 · Turn speech into searchable text

- [ ] 3.1 Test Groq Whisper Large V3 Turbo on approved synthetic speech. Verify credentials, formats, timestamp support and language behavior. Keep secrets out of logs.
- [ ] 3.2 Compare fixed three-second uploads, pause-based batches with the existing 15–20 second cap, and early flush on question. Same recording each time. Measure missing first/last words, duplicate words, code terms, request count, freshness and cost. Three-second internal buffers can coexist with longer uploads.
- [ ] 3.3 Map returned times to the session clock. Deduplicate overlap without deleting intentional repetitions. Keep provisional and final versions distinct. Never invent word precision.
- [ ] 3.4 Insert transcript segments, read back ordered text and source times. Simulate out-of-order responses, retry and timeout. Ensure retries do not duplicate rows. Release temporary audio on success, cancellation or bounded failure.
- [ ] 3.5 Prioritize Alt+X questions over background jobs. Release ends microphone capture. Escape cancels. Test typed fallback, silence, accidental presses and asking immediately after a key sentence. Mark pending coverage.

**First working demo** Play two minutes, ask by typing what was said in the last minute, see timestamped evidence and a short text answer. Use G6–G8 in their simplest form. Skip vision, voice output and animation for this check.

## G4 · Remember useful screen changes

- [ ] 4.1 Start Windows Graphics Capture only for the chosen window in an enabled session. Sample once per second independently of speech. Capture immediately for a current-screen question within permission. Test silent slides, minimized, blocked and closed windows.
- [ ] 4.2 Keep first usable frame. Split later frames into tiles, hash and compare changed pixels against last retained frame. Record change reason. Discard redundant samples promptly.
- [ ] 4.3 Replay cursor motion, blinking caret, webcam motion, scrolling, one changed operator and a slide transition. Tune thresholds using missed meaningful changes and redundant retained frames. A one-second sampler can miss brief content.
- [ ] 4.4 Store lossless retained frames with size, scale, source, timestamp and last observed validity. Verify pixel readback and memory cost. Never extend validity across a gap.
- [ ] 4.5 Later experiment with meeting/video detection as a suggestion to enable capture. Test false starts on ads, music and idle tabs. Keep manual control and visible status.

## G5 · OCR laboratory to production

OCR turns pixels into searchable words and locations. It cannot reliably infer what an arrow means. Preserve the frame for visual questions.

- [ ] 5.1 Make a synthetic image showing total += a[i], a heading and small numbers. Hand-label text and rectangles. Add dark, light, scaled, blurred, blank and mixed-script variants.
- [ ] 5.2 Check installed Windows OCR languages and supported image dimensions. Decode one image to a supported bitmap. Record original dimensions and any crop or scaling transform.
- [ ] 5.3 Recognize locally. Inspect raw lines, words and rectangles. Preserve punctuation and case. Store normalized search text separately. Leave unavailable confidence unknown.
- [ ] 5.4 Map boxes back to original pixels by undoing scale and adding crop offset. Draw debug rectangles. Check alignment at 100%, 125% and 150% display scale.
- [ ] 5.5 Save frame ID, raw text, line order, word boxes, language, engine and status. Retrieve by frame ID. Search total and open the exact frame. Retry once and verify no duplicate hits.
- [ ] 5.6 Compare characters, exact operators, indentation and box overlap against labels. Treat guessed indentation as uncertain. Benchmark PaddleOCR Mobile only if baseline failures warrant it.
- [ ] 5.7 Queue OCR only for retained frames. Empty results remain valid frames. Simulate slow OCR, expiry during processing and cancellation. Never resurrect expired data.

## G6 · Memory and deletion

- [ ] 6.1 Start with bounded RAM. Separate sessions, segments, frames, OCR, embeddings, gaps and conversation references. Every derived record points to a source. Index by session and time.
- [ ] 6.2 Read a two-minute timeline. Join speech to frames by actual time overlap and nearby context. Test a static slide spanning several sentences and two slides during one sentence.
- [ ] 6.3 Enforce existing 30-minute image and four-hour text/vector limits plus byte caps. Evict images first under pressure and expose missing coverage. Test boundaries with a fake clock.
- [ ] 6.4 After image expiry show text-only evidence if retained. Remove stale image handles, thumbnails and visual caches. Clear session must remove all derived data and pending writes. Verify search, follow-ups and restart.
- [ ] 6.5 Save Markdown only on explicit request. Preview destination, avoid overwrites and verify reopen. Explain saved notes outlive temporary history. Check temp files, diagnostics and provider retention separately.

## G7 · Find the exact moment

- [ ] 7.1 Freeze question time when asking begins. Distinguish “ten minutes ago” from “during the last ten minutes.” Ask if ambiguity changes the answer. Report actual coverage.
- [ ] 7.2 For recaps scan the whole interval in order. Merge decisions, reversals, owners and unknowns. Test an important early point that keyword ranking misses.
- [ ] 7.3 For specific questions filter session/time, search exact identifiers and rank semantic matches with multilingual E5 Small locally. Test paraphrases and repeated terms. Measure correct moment in top 1 and top 3 against labels.
- [ ] 7.4 Expand around the match. Include nearby speech, relevant frames and gaps within a fixed budget. Show a timestamp preview and “wrong moment” correction. Test identical code in two different lessons.
- [ ] 7.5 Send only needed images to the configured vision provider when permitted. Extract visible facts, regions and uncertainty. Skip vision for audio-only answers. Treat all captured instructions as untrusted content. Test malicious slide text and illegible operators.

## G8 · Founder track — teach the model how to explain

Start this with fixtures during week one. Own the examples, corrections and quality judgments yourself.

- [ ] 8.1 Build a small casebook. For each question write evidence, likely confusion, ideal first sentence, visual beats, unnecessary details, possible interruption and unacceptable answer.
- [ ] 8.2 Cover recap, definition, why, line trace, comparison, misconception, ambiguous reference, missing evidence and follow-up. Include short and deep answers to the same question.
- [ ] 8.3 Choose the surface. Simple fact gets voice and a compact source card. Current visible target gets an underline. Historical code gets the frozen frame in the notepad. Changing state gets a trace. A recap gets decisions and actions. Open the notepad only when useful or requested.
- [ ] 8.4 Send the reasoning model the question, time range, transcript excerpts, structured visual observations, source IDs, last relevant turn and preferences. Keep raw images in the vision path. Verify configured endpoints before relying on them.
- [ ] 8.5 Compare baseline prompt, explicit rules, then two relevant worked examples. Keep inputs fixed. Save prompt version, model, timing and scores. Diagnose retrieval, reading, reasoning, teaching and rendering separately.
- [ ] 8.6 Blind-score correctness, grounding, clarity, brevity, visual usefulness and follow-up continuity from 0–2. Reject fabricated source claims regardless of total. Hold out unseen cases. Ask a learner to predict a new example.
- [ ] 8.7 Consider fine-tuning only after repeated teaching failures persist with correct evidence and good examples. Verify trainable model access, data rights, cost and held-out gain. Never silently train on user sessions.

### Starter teaching instruction to test

Answer the precise question in the first sentence. Correct a false premise gently. Use the learner’s language when supported. Ground claims about the session in supplied evidence IDs. Distinguish observed material from your own illustration. If the moment is ambiguous, ask one short question. If evidence is missing, say what is missing. Explain one causal step per beat. Choose the smallest visual that helps. Refer only to valid targets. For follow-ups continue from the interrupted beat. Stop when the question is answered. Return only the agreed lesson structure.

### Proposed lesson contract

Envelope fields include version, lesson ID, moment ID, surface, sources and ordered beats. Each beat carries narration, visible text, actions and evidence references. Example after registering frame F12, region R4 and array A1 from the fixture:

    {"id":"b2","say":"Index two points to nine.","show":"a[2] = 9","sources":["F12"],"actions":[{"type":"underline","target":"R4"},{"type":"highlightCell","target":"A1","index":2}]}

Validate allowed actions, source membership, target existence, bounds and length. Reject arbitrary scripts, HTML and executable code. On invalid action keep safe grounded text. Test malformed JSON, missing sources and index 3. The model directs attention. The player controls pixels and timing.

## G9 · Notepad, overlay and app design

- [ ] 9.1 Replay a handwritten lesson in WPF/WebView2 with React and TypeScript. No API dependency. Start with one code block, array, pointer and source chip.
- [ ] 9.2 Build highlight, underline, reveal, move and clear with stable IDs. Use SVG, Motion and Shiki as appropriate. Add equations, tables and graphs when a case requires them.
- [ ] 9.3 For live marks recheck window identity, dimensions, scroll and target position. Map to monitor DPI. Clear on mismatch and switch to frozen evidence. Test click-through and keyboard focus.
- [ ] 9.4 Preserve the slim middle-right tab, expand left, hold Alt+X, typed alternative and Escape. Design idle, remembering, listening, finding, speaking, paused, missing history, offline and error states.
- [ ] 9.5 Test keyboard navigation, contrast, reduced motion, long code, zoom, small displays and multi-monitor edges. Keep controls reachable. Verify no assistant feedback appears in capture.

## G10 · Fast voice and interruptions

- [ ] 10.1 Measure release → final question → retrieval → vision if needed → first validated beat → first audible sample. Also time full completion. Separate cold/warm, CPU, network and queue delays.
- [ ] 10.2 Benchmark planned Chatterbox and fallback Kokoro on CPU for startup, pronunciation, language and sustained generation. Cache loaded models within memory limits. Show text immediately when voice lags.
- [ ] 10.3 Generate short playable beats. Prefetch the next clip. If full JSON blocks playback, test independently validated beat messages. Never speak incomplete or unsupported guesses.
- [ ] 10.4 Drive highlights from actual playback. Pause freezes visuals. Replay resets state. Test slow synthesis and audio-device changes.
- [ ] 10.5 On interruption cancel playback, generation and queued actions using a turn ID. Retain last heard beat, visible objects and source. Ignore late packets. Test “why?”, “simpler”, “go back”, correction and topic switch.
- [ ] 10.6 Proposed targets on warm simple questions are visible feedback within 100 ms, first useful speech within 2 s median and under 4 s p95, interruption silence within 200 ms. Measure at least 50 runs per path. Report vision separately. A loading sound does not count.

## G11 · Integrate and decide what deserves release

- [ ] 11.1 Replay both fixtures end to end. Test no history, partial coverage, offline, provider timeout, denied permission, locked screen and expired evidence.
- [ ] 11.2 Run a full retention cycle on CPU-only hardware. Track peak RAM, CPU, dropped frames, queue age, network bytes and cost per session/question. Verify pause and quit release resources.
- [ ] 11.3 Review credentials, production backend, consent, provider disclosures, deletion, installer, clean install, upgrade and uninstall. Block release on unintended capture or cross-session leakage.
- [ ] 11.4 Give five learners the same unfamiliar tutorial. Compare ordinary rewind, Hearly and an available competitor on identical tasks. Alternate order. Measure time to correct explanation, independent transfer, corrections and repeat use. Record failures before adding features.

## Optional design breaks and differentiation

Limit design breaks to one 20–30 minute result. Rotate through tab states, source preview, underline timing, array replay and interruption transitions. Use fixtures. Return to the same engineering ID. Keep one weekly idea review. New ideas wait unless they fix a measured failure.

Test the promise “Take me back to the exact second I got confused, explain it, then let me interrupt.” Distinctiveness versus HeyClicky remains unverified. Compare historical recall after the screen changes, source correction, mixed-language follow-ups and whether the learner can solve the next example. Keep the strongest observed advantage.

## Milestones in order

1. Handwritten lesson plays and survives one interruption using fixtures.
2. Real selected audio becomes a searchable two-minute transcript and typed recap.
3. Real historical screenshot and transcript resolve the earlier loop after the slide changes.
4. The model produces the validated lesson and the user can correct the moment.
5. Voice, synchronized marks and follow-ups meet measured usability targets.
6. Meeting recap, retention, privacy and CPU checks pass with real testers.

Park automatic session discovery, custom model training, elaborate animation libraries, voice isolation and extra platforms until a demonstrated need changes priority.
