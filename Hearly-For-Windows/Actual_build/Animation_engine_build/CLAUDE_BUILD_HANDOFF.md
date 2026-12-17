# Hearly explanation and animation engine

## Start here

Build a small end-to-end lesson inside the existing Hearly Windows app. For the first milestone, an authored lesson supplies the words and drawing instructions. Hearly reads the lines aloud, draws them on the temporary notepad, and lets the user replay a step. Once that works reliably, add the live pointer and then connect actual model output.

The app project is `R:\New Hearly\Hearly-For-Windows`. The creative references are in the neighboring `Hearly-Animation-Engine` folder. Open [the eight scene demos](../../Local/Hearly-Animation-Engine/Hearly-Scenes/index.html) and [the creative brief](ANIMATION_ENGINE_CONTEXT_AND_BUILD_PLAN.md) alongside this handoff. This handoff assigns the work to Claude and updates the build sequence. Use the earlier brief for product behavior.

## The experience we're building

Every explanation opens a temporary interactive notepad. Hearly speaks in short, natural steps. When relevant content remains visible, the live pointer directs the user's attention to it while the notepad explains the idea with a drawing. When the source moves on mid-sentence, clear the live marks and finish the same step on the notepad. For missed moments and standalone questions, the notepad can carry the whole explanation.

Choose the visual that fits the question. An array can move through states, a sequence can use a flow, and a decision with real alternatives can branch. Use point-wise presentation when asked. A follow-up can reuse the same example and draw the next part. Previous, Next and Replay control the voice and drawing together. An optional prediction should offer a way to continue immediately. Closing the notepad ends playback and clears the temporary lesson, drawings, and any temporary audio the session owns. Captured source records follow their existing retention rules.

The scene demos show the desired pacing, handwriting, and interactions. Their speech is represented by captions on a scripted timeline. Use their SVG drawings and transitions as references when evaluating the Windows renderer.

## One flow for all explanations

1. The existing question flow supplies the question and any relevant context. Inputs can be transcript plus screenshot observations, transcript only, or a standalone question. A current-screen question such as the silent editor can also use a screenshot without a transcript. Treat a historical screenshot as lesson evidence. A live mark requires a separately verified current target.
2. The explanation model chooses what to teach and returns a structured lesson. It supplies short spoken lines, visual objects, the actions to perform, and evidence references where needed. Include only the conversation history that helps resolve the question.
3. The lesson validator checks the structure, object references, supported actions, and evidence references. If a live target is missing or stale, the notepad still plays. If a spoken answer is usable but the drawing plan fails validation, show the spoken step and its text on the notepad. Keep failed actions out of playback.
4. The player sends the spoken line to TTS. It uses audio playback as the timing source for the notepad and live overlay. When the TTS path lacks phrase timing, split the line into short segments at the intended cue and trigger the action as the corresponding segment starts.
5. The renderer lays out the notepad and draws from the current lesson state. The Windows overlay resolves and verifies live locations. Previous, Next, and Replay reconstruct the selected step from its saved state. A follow-up uses the current example and creates a new teaching turn.

## Keep the lesson format small

| Part | First version |
| --- | --- |
| Lesson | A short ordered list of steps and the objects the lesson uses. |
| Step | Stable ID, spoken text or short speech segments, and actions attached to a segment or supported timing cue. |
| Notepad object | Stable ID and semantic content, such as an array, a window outline, a label, or a diagram node. Let the renderer calculate placement. |
| Drawing action | A supported operation and the object it acts on. Start with show, highlight, outline, and move. Add connect when a second story needs it. |
| Live mark | Optional action referencing a current-screen target candidate. The app verifies the window and content before resolving screen coordinates. |
| Evidence | Optional reference to an actual transcript span or screenshot used for a claim. Missing or partial coverage should be reflected in the answer. |

For the first fixture, use `[1, 3, -1, -3, 5]` with a window size of three. Start with the outline over indices 0–2. On “move one place right,” move that same outline to indices 1–3. Highlight `1` as outgoing and `-3` as incoming. The cells stay in place so the overlap is visible. End once the first question is answered. Add the four-number follow-up later as a distinct turn.

## Build one stage at a time

| Stage | What Claude builds | What you check in the Windows app |
| --- | --- | --- |
| **1. Authored notepad lesson** | Inspect the app and pick an existing development entry point or a small development-only launch action. Add the minimal lesson format and one notepad fixture from Scene 1. Render the array, outline, and move using object IDs. Start with manual steps. Reuse the same renderer with different numbers. | Open the notepad from inside Hearly. Step forward and see the box move across fixed cells. Try the second array and verify it lays out without scene-specific coordinates. Close and reopen to a fresh lesson. |
| **2. Voice and playback** | Connect a working TTS path. Drive the action from actual playback. Add pause, previous, next, and replay. Cancel pending audio and drawing callbacks when the user seeks or closes, so an earlier step cannot finish over a new one. | Hear “move one place right” as the box moves. Pause mid-step. Replay it twice. Switch steps and close during speech. Check that the right state is restored and that old audio and drawing stop. |
| **3. Live pointer and safe fallback** | Add pointer, outline, and underline in a click-through Windows overlay. Start with a known target supplied by a fixture. Map captured content bounds into desktop coordinates and account for scaling and monitor offsets. Recheck window identity, visibility, and the intended content before drawing and while a mark is active. If content or placement can no longer be verified, clear the marks. | Point to the right numbers in a live window. Move the window, test different display scaling, and change the slide without changing apps. The overlay should stay correctly placed or clear. The notepad and narration should finish the step. Confirm the overlay lets clicks reach the underlying app. |
| **4. Prove the engine beyond sliding window** | Use a Scene 5 meeting excerpt for a timestamped proposal and decision, then a Scene 6-style standalone explanation on a blank notepad. Add reusable diagram connections and a second teaching turn. Add one optional choice and a skip path before attempting the full Scene 7 quiz. | Run the meeting with and without the deciding transcript span. The partial version should say the decision wasn't captured. Run the standalone lesson and a follow-up. Try choosing, skipping, and replaying the interactive step. |
| **5. Connect real model and context** | Adapt the existing question flow into the lesson format. Prompt the model with short examples covering the supported context paths, a follow-up, and incomplete evidence. Validate output before playback. Use the existing screen and retrieval interfaces where they fit. | Ask a real lecture question, a transcript-only meeting question, a standalone question, and a follow-up. Try a missing target and a malformed lesson. Record time from end of the question to first audible speech and first correct drawing. Include typical and slow runs on the development machine and an ordinary CPU-only Windows laptop when available. |

Treat the first three scenes used in testing as fixtures, not as limits on what the engine can explain. Scene 4's historical walkthrough, Scene 7's multi-question quiz, and Scene 8's full evidence-rich recap are useful acceptance scenarios once the shared player works. Copying to the clipboard, writing to other apps, and jumping to media timestamps can be scoped once the core explanation works.

## Where Claude should look in the repo

- `windows/src/Hearly.App/Hearly.App.csproj` confirms the current desktop app uses WPF.
- `MainWindow.xaml`, `MainWindow.xaml.cs`, and `DemoQuestionFlow.cs` are starting points for finding how to open the first lesson within the app.
- `App.ScreenQuestions.cs`, `ScreenWindowTarget.cs`, `WindowFrame.cs`, and `retrival_engine/QuestionRetrieval.cs` are starting points for later context and targeting integration.
- `ClickyMotion.cs` already contains attributed Clicky-derived waveform logic. Audit the app and available reference code for reusable pointer motion and overlay behavior before introducing dependencies. Preserve applicable notices if adapting code.

My starting recommendation is to try the first notepad in WPF because the app already uses it. If inspection finds an existing suitable renderer, use that and show how it opens inside Hearly. Run the relevant existing checks after changes and verify each stage from the actual app entry point. If a stage fails, fix it before moving on.

## Paste this into Claude to start

> Read `R:\New Hearly\Hearly-For-Windows\Actual_build\Animation_engine_build\CLAUDE_BUILD_HANDOFF.md`. Open Scene 1 and read the creative brief linked there. Work in `R:\New Hearly\Hearly-For-Windows`. Inspect how the WPF app launches and which existing development entry point can open a notepad. Tell me what you found, what you plan to touch, and how we will check Stage 1 in the running app. Then implement Stage 1 only, using an authored sliding-window fixture and a second array to show the renderer is reusable. Show me how to launch it and report what you verified and what still needs a live check. Pause at that milestone so I can judge the drawing and pacing before we connect voice.
