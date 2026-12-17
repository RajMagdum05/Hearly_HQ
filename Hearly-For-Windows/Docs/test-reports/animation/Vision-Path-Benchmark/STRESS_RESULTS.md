# Single-question stress test

Three questions went through the existing Windows retrieval replay three times each on the recorded graph-search QA deck. The replay recovered an older slide and the correct spoken reason, two ordered historical slides for a transition question, and the adjacency-list slide with its supporting narration. It selected the expected frame(s) and passage in all 9 trials. The latest slide and a blind 20-second history window both missed the older target in the separate retrieval regression. This is one labeled capture, not a measure of retrieval accuracy across all meetings or lectures.

## Route results

| Route | Correct and drawable replies | Median time to first speech ready | Median time to the first drawing at its scripted speech cue | Observed drawing range |
| --- | ---: | ---: | ---: | ---: |
| Retrieved screenshots and transcript → Sol 6.2 | 9/9 | 17.5 s | 21.2 s | 17.1–28.2 s |
| Retrieved screenshots → Gemini 3.8 Flash → Sol 6.2 | 0/9 | — | — | — |
| Retrieved screenshots → Gemini 3.5 Flash‑Lite (minimal) → Sol 6.2 | 8/9 | 16.9 s | 18.0 s | 16.2–28.5 s |

The configured 3.8 Flash route returned four HTTP 503 responses and five 35-second timeouts. None reached Sol. Flash‑Lite was an additional route tested on the same evidence, not a silent change to the first route. Its eight successes returned vision facts in 1.65–4.90 seconds (median 3.67 seconds). Its ninth request returned HTTP 503. All seventeen delivered plans replayed with zero invalid references. A content review confirmed the tested claims: enqueue-time marking prevents duplicate scheduling, predecessors allow backward path recovery, and adjacency lists contain a vertex's direct neighbors. On a few transition replies Flash‑Lite and Sol included slide appearance even though the concept was the main answer.

## How the timing was assembled

- Retrieval and screenshot decoding were timed together per real runner query, including `dotnet` process startup. Median was **446 ms**. The existing regression measured the warm selector alone at **0.89 ms median** on this capture and archived frame loading at **11.94 ms median**.
- Each Sol reply was generated in its own question turn in the two existing Codex benchmark chats. The observed wall time includes chat submission, tool reads for raw screenshots, and result collection. Reused chats and the order of the tests may affect timing. Gemini requests were measured at its public API.
- I executed each lesson in the playback reducer, rendered its first drawing in headless Chrome, and synthesized the first spoken cue and any cues before the first drawing into real WAV audio using the installed Windows voice. Chrome confirmed 17 visible drawings. Local first rendering reached the next paint in about **19–35 ms**. In **11 of 17** answers, the first drawing was attached to the second spoken cue. I included the measured PCM duration of earlier speech when estimating the synchronized drawing time.
- The table combines those measured stages. It is a replay estimate rather than a latency trace from the native Windows app. It does not include live microphone transcription for the user's question, prove an audible output start, or establish production Sol API latency. For a live trace, stamp question-final, retrieval-ready, each provider start/end, validated first beat, overlay paint, and TTS start in the same Windows request.

## Usage

- Direct Sol: **9 Codex requests and 12 screenshot reads**. Flash‑Lite: **9 vision requests (8 successes), then 8 Codex requests**. Gemini 3.8 Flash: **9 attempted vision requests, 0 usable replies, 0 Sol calls**. No billable usage metadata was returned for those failures, so they should not be counted as zero consumed tokens.
- Flash‑Lite reported **14,695 input tokens**, including **11,803 image tokens**, and **1,701 output tokens including thinking** across its eight successful calls. That is about **1,837 input and 213 output tokens per success**. Eligible free-tier usage has no token charge and remains constrained by the project's quota. The response's `standard` service tier does not identify whether the project was billed. Check the project in [AI Studio usage and rate limits](https://ai.google.dev/gemini-api/docs/rate-limits) before relying on the free tier.
- Codex did not expose Sol API token usage. A future API budget can be modeled separately. Assuming 2,500 shared input tokens and 750 billed output tokens per call, 1,500 extra input tokens per raw screenshot, and 150 extra input tokens for the facts-only prompt, these fixtures average roughly **₹1.52 per direct answer** or **₹1.18 per facts-only answer if vision is free**. Those Sol volumes are assumptions, not measured charges. Separate live transcription and TTS are excluded. [Sol rates](https://developers.openai.com/api/docs/models/gpt-6.2-sol) · [Gemini rates](https://ai.google.dev/gemini-api/docs/pricing)

## Beta recommendation

Make direct Sol the default for one or two relevant screens, and use text only for transcript questions. Keep Flash‑Lite as optional preprocessing for larger evidence sets or facts that are already cached. If Flash‑Lite is on the live path, give it a short deadline and fall back to direct Sol on 503, quota exhaustion, timeout, or missing key facts. Do not automatically retry vision in line while the user waits. The one-or-two-screen choice is supported by this small fixture and should be checked on other meeting and lecture recordings before a broad rollout.

The highest-impact pacing change seen here is to attach the first useful visual to the first short spoken cue whenever it can help. The next measurement should use the actual Sol API and the Windows player's speech and overlay events with one question at a time.

[Retrieval replay](../../../../Local/Hearly-Animation-Engine/Vision-Path-Benchmark/stress-retrieval-results.json) · [3.8 Flash attempts](../../../../Local/Hearly-Animation-Engine/Vision-Path-Benchmark/stress-gemini-results.json) · [Flash‑Lite first round](../../../../Local/Hearly-Animation-Engine/Vision-Path-Benchmark/stress-gemini-variant-results.json) · [Flash‑Lite repetitions](../../../../Local/Hearly-Animation-Engine/Vision-Path-Benchmark/stress-gemini-variant-repeat-results.json) · [Direct lessons](../../../../Local/Hearly-Animation-Engine/Vision-Path-Benchmark/stress-direct-sol.json) · [Flash‑Lite lessons](../../../../Local/Hearly-Animation-Engine/Vision-Path-Benchmark/stress-lite-sol.json) · [Timing summary](../../../../Local/Hearly-Animation-Engine/Vision-Path-Benchmark/stress-summary.json)
