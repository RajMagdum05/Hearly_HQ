# R-drive model migration

This is the earlier migration record. Follow [current TTS verification](TTS_CENTRALIZED_VERIFICATION.md) for the subsequent repair and running-app checks.

## Verified work

The English Base and Hindi/Hinglish Swift STT snapshots were copied from the C-drive Hugging Face cache into Actual_build/Models/STT. Every copied model and STT runtime file was checked with SHA-256. The manifest records source, target, byte count, and digest.

Existing Chatterbox weights and Kokoro ONNX files were copied from Local into Actual_build/Models/TTS and hash checked. Retrieval, wake-word, and VAD copies were also hash checked and the project content references were updated.

A portable STT runtime from an existing Release output was copied into Actual_build/Runtimes/STT. A Python 3.11 base interpreter and the existing Chatterbox environment were copied to Runtimes/Python311 and Runtimes/TTS. The new TTS environment references the R-drive interpreter.

The app code discovers the new R-drive runtimes. STT workers discover Models/STT relative to their script location. TTS discovers Models/TTS/huggingface.

## Checks

- Isolated Release build in Actual_build/Builds/ModelMigration passed with zero warnings and errors.
- English and Hindi audio passed through both playback and user-question STT workers with a deliberately empty Hugging Face test cache. Four runs returned transcript segments using the R-drive models.
- Existing Audio, Listen, and App regression suites passed.
- The current desktop process locks the original Release output. The isolated migration build was used for verification.
- TTS runtime import passed. Synthesis results are tracked separately in Actual_build/Runtimes/tts-smoke-results.json.
- The configured PyTorch Kokoro engine is missing its package and model cache. Existing Kokoro ONNX files are a different representation and were preserved. An offline installation could not resolve required packages.

## C-drive cleanup

Only byte-identical model files in the two named STT cache entries were considered for cleanup after R-drive transcription passed. All nine deletion attempts were blocked by filesystem permissions. No C-drive source file was deleted. See Actual_build/Runtimes/c-drive-cleanup-results.json.

This report establishes the migration and component checks above. A live complete desktop question-to-answer-to-speech acceptance exercise is still pending.

## Final verification limits

The final Chatterbox worker returned an explicit Windows error 1455, reporting that the paging file is too small. An earlier synthesis attempt crashed or exceeded the time budget. The interpreter, torch, librosa, and Chatterbox module imports were subsequently verified. Speech generation remains blocked by available committed memory.

The configured Kokoro PyTorch fallback cannot load because its dependencies and model cache are absent. The copied Kokoro ONNX assets were preserved as existing development assets.

The original desktop Hearly process could not be stopped from this session because Windows denied process access. It still locks the normal Release output. The new code compiled successfully in the isolated output and passed the three regression suites, but the current desktop instance has not been replaced or verified against the migrated models.

No source model or runtime was deleted. C-drive duplicate cleanup remains permission-blocked.
