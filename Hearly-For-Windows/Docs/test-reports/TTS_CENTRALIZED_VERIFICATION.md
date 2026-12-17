# Centralized TTS verification

## Changes

Kokoro ONNX CPU is the default local voice. It uses the existing INT8 model and voice bank under Actual_build/Models/TTS/kokoro-onnx, with its Python runtime under Actual_build/Runtimes/Kokoro.
English uses af_heart. Hindi uses hf_alpha and Hindi phonemization.

Chatterbox remains an on-demand fallback. The primary startup path does not preload its larger model. The primary timeout is 90 seconds to accommodate slow CPU inference.

Completed model answers now enter AnswerNarrator. Starting a new question stops the previous narration. App shutdown disposes the speech workers.

## Passed checks

- Standalone Python worker returned 24 kHz mono WAV audio for English and Hindi using the centralized runtime and INT8 model.
- The C# LocalTtsWorker adapter returned valid RIFF WAV clips for English and Hindi. It reported the R-drive interpreter and model paths.
- Normal Release app compiled with zero warnings and errors.
- The final Release process was responsive with a nonzero window handle. Its live startup log confirmed the centralized Kokoro model/runtime and a 3.7-second warm-up. The process list showed Runtimes/Kokoro and Runtimes/STT workers, with no eager Chatterbox worker.
- The app spawned the centralized Runtimes/STT interpreter during startup.

- The final App regression suite passed all 172 checks with temporary files on R:.
- The owned documentation link scan passed all 160 local links.

## Observed limits

Initial worker loading took about 21 seconds in the standalone run and about 9 seconds in the first running-app check. Standalone short-clip synthesis took about 14-21 seconds under the observed machine load. This is functional synthesis evidence, not a low-latency guarantee.

The ONNX worker currently returns sentence duration and no word-level alignment. Word-synchronized animation remains a separate integration task.
Chatterbox's previous memory/paging-file failure remains relevant if the fallback is needed.
Audible output and voice quality were not assessed in this automated check.

## Evidence

- Actual_build/Runtimes/kokoro-fix-results.json
- Actual_build/Runtimes/VoiceProbe, used for the C# adapter checks
- Actual_build/Runtimes/LiveVerification/wake.log

The first regression run on C: stopped at the archive-write check because available disk space was below the existing 512 MiB reserve. The rerun on R: passed. C: had approximately 160 MB available at observation time. Normal screenshot persistence on that drive will remain paused while the reserve is unavailable.

The app remains running from the normal Release output. Diagnostic logs for this verification launch are written to Actual_build/Runtimes/LiveVerification via HEARLY_LOG_DIRECTORY.
