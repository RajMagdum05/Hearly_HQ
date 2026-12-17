# Hearly module map

Paths on this page are relative to Actual_build. These modules share the existing projects. Screenshot and retrieval runtime classes currently compile inside Hearly.App.

## Main application

| Responsibility | Source |
|---|---|
| Startup, tray, and overall session coordination | [App.xaml.cs](windows/src/Hearly.App/App.xaml.cs) |
| Capsule and conversation interface | [MainWindow.xaml](windows/src/Hearly.App/MainWindow.xaml) and [code](windows/src/Hearly.App/MainWindow.xaml.cs) |
| App capture permissions | [App.CapturePermissions.cs](windows/src/Hearly.App/App.CapturePermissions.cs) |
| Global hotkeys | [Hearly.Hotkey](windows/src/Hearly.Hotkey/) |
| Settings interface | [Hearly.SettingsUi](windows/src/Hearly.SettingsUi/) |
| Question coordination and response display | [App.ScreenQuestions.cs](windows/src/Hearly.App/App.ScreenQuestions.cs) |

App coordinates permission checks, cancellation, engine calls, and UI updates.

## Audio engine

| Responsibility | Source |
|---|---|
| Microphone and speech providers | [Hearly.Audio](windows/src/Hearly.Audio/) |
| Application playback capture and source selection | [Hearly.Listen](windows/src/Hearly.Listen/) |
| Background transcription queue and saved transcript notifications | [BackgroundTranscriptPipeline.cs](windows/src/Hearly.App/BackgroundTranscriptPipeline.cs) |
| Local transcript persistence and expiry | [LocalTranscriptStore.cs](windows/src/Hearly.Listen/LocalTranscriptStore.cs) |
| User-question provider selection | [App.QuestionSpeechProvider.cs](windows/src/Hearly.App/App.QuestionSpeechProvider.cs) |

Playback produces speech chunks. The transcription pipeline saves timestamped transcript records and makes confirmed speech intervals available to screenshot capture.
A completed microphone question enters the app's question-routing flow.

## Screenshot engine

| Responsibility | Source |
|---|---|
| Coordinate capture with the approved playback source | [App.ScreenCapture.cs](windows/src/Hearly.App/App.ScreenCapture.cs) |
| Native window capture | [WindowsGraphicsWindowCapture.cs](windows/src/Hearly.App/WindowsGraphicsWindowCapture.cs) |
| Target resolution | [ScreenWindowTarget.cs](windows/src/Hearly.App/ScreenWindowTarget.cs) |
| Detect changed frames | [ScreenFrameChanges.cs](windows/src/Hearly.App/ScreenFrameChanges.cs) |
| Manage captured observations | [AutomaticScreenHistory.cs](windows/src/Hearly.App/AutomaticScreenHistory.cs) |
| Persist frame pixels | [ScreenFrameArchive.cs](windows/src/Hearly.App/ScreenFrameArchive.cs) |
| OCR and text index | [ScreenOcrPipeline.cs](windows/src/Hearly.App/ScreenOcrPipeline.cs) and [ScreenTextIndex.cs](windows/src/Hearly.App/ScreenTextIndex.cs) |

Outputs include frame identifiers, timestamps, app/session identity, image pixels, and OCR records.
Retrieval uses those identities and records to choose evidence.

## Retrieval engine

| Responsibility | Source |
|---|---|
| Route questions and resolve evidence scope | [QuestionRetrieval.cs](windows/src/Hearly.App/retrival_engine/QuestionRetrieval.cs) |
| Select passages and frames | [Retriever.cs](windows/src/Hearly.App/retrival_engine/Retriever.cs) |
| Local semantic search | [LocalSemanticSearch.cs](windows/src/Hearly.App/retrival_engine/LocalSemanticSearch.cs) |
| Replay and evaluate archived fixtures | [Standalone replay project](retrival_engine/RetrievalReplay.csproj) and [design](retrival_engine/DESIGN.md) |

The runtime code is present and used from App.ScreenQuestions.cs. The replay folder is the testing entry point.
Evidence routes cover question-only, transcript-only, and screenshot-with-transcript questions.
Selection can request clarification when scope is ambiguous. The existing baseline needs continued evaluation on representative questions.

## Explanation and animation engine

| Responsibility | Source |
|---|---|
| Current Windows model request and streamed text parsing | [ScreenQuestionModels.cs](windows/src/Hearly.App/ScreenQuestionModels.cs) |
| Display answer in the app | [App.ScreenQuestions.cs](windows/src/Hearly.App/App.ScreenQuestions.cs) |
| Drawing contract | [types.ts](Animation_engine_build/src/types.ts) |
| Validate lessons | [validate.ts](Animation_engine_build/src/validate.ts) |
| Render timed drawing actions | [engine.ts](Animation_engine_build/src/engine.ts) |
| Draw sketch strokes | [sketch.ts](Animation_engine_build/src/sketch.ts) |
| Standalone preview | [Browser harness](Animation_engine_build/harness/index.html) |
| Native overlay | [Overlay project](Animation_engine_build/windows-overlay/Hearly.AnimationOverlay.csproj) |
| Planner prompt used by development tools | [planner.md](Animation_engine_build/prompts/planner.md) |
| Shared notepad prototype | [notepad-ui](Hearly-Shared/notepad-ui/) |
| Narration and voice synthesis | [AnswerNarrator.cs](windows/src/Hearly.App/AnswerNarrator.cs) and [Hearly.Voice](windows/src/Hearly.Voice/) |

The Windows question provider returns answer text, which is now submitted to AnswerNarrator for local speech playback. Kokoro ONNX is the primary voice and Chatterbox is the fallback. The renderer accepts structured lesson data through its own development flow.
A complete live question-to-lesson-to-renderer connection still needs integration and acceptance evidence.
The shared animation-engine and llm-teacher folders currently contain no implementation files.

## Current data flow

```mermaid
flowchart TD
    Shell["App shell and permissions"] --> Audio["Audio capture and STT"]
    Shell --> Screens["Screenshot capture and OCR"]
    Audio --> Speech["Timestamped transcripts"]
    Audio -->|"Confirmed speech intervals"| Screens
    Screens --> Frames["Frames and OCR history"]
    Speech --> Retrieval["Question retrieval"]
    Frames --> Retrieval
    Shell -->|"User question"| Retrieval
    Retrieval --> Provider["Current explanation request"]
    Provider --> UI["Text response in app"]
    Provider --> Voice["Local narration"]
```

## Teaching integration to complete

```mermaid
flowchart TD
    Evidence["Question and selected evidence"] --> Planner["Structured lesson generation"]
    Planner --> Validate["Lesson validation"]
    Validate --> Renderer["Animation and notepad renderer"]
    Validate --> Voice["Narration and speech timing"]
    Voice --> Timeline["Shared playback timeline"]
    Renderer --> Timeline
    Timeline --> Overlay["Notepad and verified screen marks"]
```

The second diagram describes the integration target. Confirm the current contract and timing behavior before implementing that connection.

## Verify a module change

| Changed area | Existing verification entry point |
|---|---|
| Shell, screenshot integration, and question flow | [Hearly.App.Tests](windows/tests/Hearly.App.Tests/) |
| Audio capture and speech plumbing | [Hearly.Audio.Tests](windows/tests/Hearly.Audio.Tests/) and [Hearly.Listen.Tests](windows/tests/Hearly.Listen.Tests/) |
| Retrieval behavior | [Replay instructions](retrival_engine/README.md) |
| Animation types and drawing code | npm run typecheck in Animation_engine_build, then use the browser harness and overlay |
| Full product experience | Launch the current build, open the capsule, ask against captured evidence, and verify the visible answer and intended teaching playback |

Keep benchmark fixtures and downloaded model dependencies identified when preparing an independent developer checkout or beta package.
