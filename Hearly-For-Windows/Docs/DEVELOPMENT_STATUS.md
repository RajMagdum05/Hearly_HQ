# Current development status

This page describes the current source layout and verified work. Earlier architecture documents, staged plans, and dated test reports remain useful history.

## Workspace

| Area | Current location |
|---|---|
| Application code | [Actual_build](../Actual_build/README.md) and [module map](../Actual_build/MODULE_MAP.md) |
| Technical documentation | [Docs index](START_HERE.md) |
| Founder decisions and launch work | [New Hearly index](../../README.md) |
| Experiments and archived evidence | [Local](../Local/) |

Founder folders currently sit beside Hearly-For-Windows under New Hearly.

## Models and runtimes

The current local STT models, Kokoro ONNX files, retrieval embeddings, wake-word support, and VAD model are centralized in Actual_build/Models. Development runtimes are under Actual_build/Runtimes. Environment overrides remain supported.

| Engine | Current behavior |
|---|---|
| Playback STT | Local Faster-Whisper worker with English Base and Hindi/Hinglish Swift models |
| Microphone STT | Configured cloud provider, with local fallback where allowed by the question flow |
| OCR | Windows OCR with the installed user-profile languages |
| Retrieval | Runtime baseline in Hearly.App/retrival_engine, with a separate replay project |
| Explanation | Current provider produces streamed text answers from selected evidence |
| TTS | Kokoro ONNX CPU is the primary narrator, using local English and Hindi voices |
| TTS fallback | Chatterbox remains available on demand; its previous synthesis check hit the Windows paging-file limit |
| Animation | Renderer, validator, harness, and overlay implementation exist; complete live question-to-animation integration still needs acceptance evidence |

The primary speech worker loads the existing INT8 Kokoro graph, reports its interpreter and model paths at startup, and returns 24 kHz mono WAV audio.
This path currently returns no word-level alignment data. Sentence-level audio duration remains available.
Chatterbox is loaded on demand so normal narration does not preload the larger model.

## Verification

- The migration Release build and existing Audio, Listen, and App regression suites passed in the preceding migration check.
- English and Hindi audio passed through both local STT workers using the centralized models.
- English and Hindi Kokoro ONNX synthesis produced valid WAV data from the centralized runtime and models.
- The normal Release build and C# speech adapter checks passed. A live Release instance confirmed the centralized Kokoro model/runtime and started the centralized STT interpreter. The final Release app was restarted with the lighter primary voice, and its live startup log confirms the centralized model/runtime. See [TTS verification](test-reports/TTS_CENTRALIZED_VERIFICATION.md) for the final results.
- The earlier C-drive duplicate cleanup was blocked by filesystem permissions. Original C-drive model files remain intact.

Startup logs include the active primary voice interpreter and model path when its warm-up succeeds.

The final App regression run passed 172 checks with temporary files on R:, and all 160 owned local documentation links passed validation. C: is below the screenshot archive disk-space reserve, so its normal screenshot persistence can pause until space is available.
