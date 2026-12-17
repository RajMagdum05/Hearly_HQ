# Hearly application development

Start here when developing the product. Each engine has a separate responsibility and a code entry point.

| Module | Responsibility | Code entry point | Current implementation |
|---|---|---|---|
| Main application | Capsule, tray, settings, hotkeys, source permissions, and coordination | [Hearly.App](windows/src/Hearly.App/) | Windows shell implemented |
| Audio engine | Microphone questions, application playback capture, speech detection, STT, and transcript storage | [Hearly.Audio](windows/src/Hearly.Audio/), [Hearly.Listen](windows/src/Hearly.Listen/), and [transcript pipeline](windows/src/Hearly.App/BackgroundTranscriptPipeline.cs) | Capture and transcription implementation present |
| Screenshot engine | Target window selection, image capture, change detection, OCR, and frame history | [Capture integration](windows/src/Hearly.App/App.ScreenCapture.cs) and [automatic history](windows/src/Hearly.App/AutomaticScreenHistory.cs) | Implementation present inside the app project |
| Retrieval engine | Choose relevant transcript passages and frames for a question | [Runtime retrieval](windows/src/Hearly.App/retrival_engine/) | Baseline implementation connected to the question flow; further evaluation remains |
| Explanation and animation engine | Generate explanations, validate drawing instructions, render lessons, and coordinate voice | [Question provider](windows/src/Hearly.App/ScreenQuestionModels.cs), [animation renderer](Animation_engine_build/src/), and [voice](windows/src/Hearly.Voice/) | Text and voice answer integration and standalone renderer present; full live renderer integration remains unverified |

Read [the module map](MODULE_MAP.md) for the files to change, connections between modules, and verification entry points.

## Development entry points

- Open [Hearly.sln](windows/Hearly.sln) for the Windows app.
- Use [the animation build instructions](Animation_engine_build/README.md) for the standalone renderer and overlay.
- Use [the retrieval replay guide](retrival_engine/README.md) for historical evidence checks.
- Use [the shared notepad guide](Hearly-Shared/notepad-ui/README.md) for the React notepad prototype.

Project-specific README files and specifications live with their projects. Wider engineering references are in [Docs](../Docs/).
The local Python environments, reference scenes, archived builds, and benchmark data are in [Local](../Local/).
The private .env supplies development credentials. Use .env.example when preparing another developer's configuration.

## Verification status

This map describes source responsibilities. Implementation presence does not establish production readiness.
The previous Release build passed after the voice project reference was added. See [current development status](../Docs/DEVELOPMENT_STATUS.md) for subsequent voice verification. Full live animation integration and portable packaging still need acceptance evidence.


## Local models and runtimes

- Models/STT contains the verified English and Hindi/Hinglish model copies.
- Models/TTS contains the Chatterbox Hugging Face cache and the existing Kokoro ONNX files.
- Models/Retrieval, Models/WakeWord, and Models/VAD supply the models copied into Windows build outputs.
- Runtimes/STT contains the portable local STT interpreter and dependencies.
- Runtimes/Kokoro contains the lightweight CPU ONNX speech runtime.
- Runtimes/Python311 and Runtimes/TTS contain the larger Chatterbox fallback environment.
- Builds/ModelMigration contains the isolated migration build.

Environment overrides remain supported. With no override, development workers discover these paths relative to Actual_build.
Model and runtime migration verification records are in Runtimes/migration-manifest.json and the smoke-results files.
