# Raw screenshots into Sol vs Gemini facts into Sol

Both paths started from the same three preselected retrieval fixtures, the same planner prompt, and GPT‑6.2 Sol at medium effort in separate fresh Codex chats. The direct run opened the two original screenshot files in Codex and used the images as context. The second run received only the transcript excerpts and facts produced by live Gemini 3.8 Flash requests using the Windows app's evidence extraction prompt. It also tested how Sol responds if Gemini returns no facts. Both runs used frame-level target IDs. Neither evaluated pixel targeting against a live Windows window.

## Teaching quality and replay

| Case | Raw screenshots into Sol | Gemini facts into Sol |
| --- | --- | --- |
| First stack pop, screenshot only | Used the exact bracket example, showed the matching opener, what remains, and why the function returns true. | Gemini timed out at 35 seconds. Sol gave the generic matching rule and stated that the sequence was missing. There was no drawing. |
| Sliding-window maxima, one screen and transcript | Showed the first three numbers inside an outline, moved it right, and correctly explained the change from maximum 4 to maximum 7. | Gemini preserved the values and window size. Sol correctly drew and moved an outline to show the same maxima. |
| Stack versus earlier window, two screens and three transcript excerpts | Used the original arrays and brackets, showed the exact items leaving each, and kept marks off the historical frame. | Gemini extracted both rules, but omitted the concrete inputs. Sol gave a correct generic comparison using an illustrative A/B/C row. Removing the illustrated stack item left one layout object anchored below the removed item. |

The [replay checks](../../../../Local/Hearly-Animation-Engine/Vision-Path-Benchmark/replay-results.json) executed the supported actions and checked evidence IDs. Direct Sol gave a visual in all three first beats. Gemini-facts Sol gave visuals for the two successful evidence cases. The time-out case was tested with an explicit missing-facts input. The current Windows route catches a timeout and exits before the teacher call, so this illustrative response is more graceful than the existing path.

## Timing

- Direct Sol: **42.204 s for all three lesson scripts in one Codex turn**, including two file-image reads and generation.
- Gemini: **19.793 s** for the sliding-window frame, **6.854 s** for the two-image comparison, and **35.021 s before timeout** for the stack frame.
- Sol receiving facts: **28.483 s for the three-case Codex batch** after the Gemini outcomes were available.

These are measured stage timings. The Codex turns are batched and have different tool overhead. There is no defensible per-question latency comparison or measured time to user-audible animation. The common retrieval stage was preselected, and the benchmark did not use a live Sol API key or time audio. In the Windows app, record question completion, retrieval completion, vision completion if used, first validated beat, first visible action, and first audible speech for each individual request.

## Cost

At the December 2026 Gemini Developer API standard paid rates of $0.75 per million input tokens and $3.75 per million output tokens including thinking, the two successful vision stages would cost approximately **₹0.34 for one image** and **₹0.30 for the two-image case**. They used 1,213 input / 734 billed output tokens and 2,392 input / 398 billed output tokens respectively. These are list-price estimates from measured Gemini token counts, independent of whether the key actually used free quota. The timed-out request supplied no billable usage data. [Gemini pricing](https://ai.google.dev/gemini-api/docs/pricing#gemini-3.8-flash)

Sol costs $2 per million input tokens and $10 per million output tokens at standard uncached rates. The Codex benchmark does not expose the billable Sol API token counts, so the following is an example under equal billed Sol output lengths. Assume 2,500 common Sol input tokens and 750 Sol output tokens, 1,500 Sol input tokens per image, and 250 / 100 Sol input tokens for one-image / two-image Gemini fact sets. At roughly ₹92 per dollar, before storage, taxes, caching, and TTS:

| Scenario | Direct Sol | Gemini plus Sol |
| --- | ---: | ---: |
| One screenshot | ₹1.43 | ₹1.53 |
| Two screenshots | ₹1.70 | ₹1.47 |

The Sol image token counts and output lengths in this table are assumptions, not measurements. Using the observed Gemini stage charges, and assuming equal Sol output lengths, the direct path breaks even when the raw screenshots add roughly **1,831** or **1,643** net Sol input tokens over the corresponding facts-only prompt. [Sol pricing](https://developers.openai.com/api/docs/models/gpt-6.2-sol)

## Beta decision

Use direct Sol as the first route to validate live for questions whose answer depends on one or two relevant screenshots. Keep transcript-only requests as text and choose the relevant frame or crop before calling Sol. Use the Gemini facts route when facts are already cached or when there is a larger screenshot set and the extractor can preserve exact examples and target evidence. Avoid a fresh mandatory Gemini call on every screen question until per-question playback timings and costs establish a benefit.

[Cases](../../../../Local/Hearly-Animation-Engine/Vision-Path-Benchmark/cases.json) · [Direct Sol output](../../../../Local/Hearly-Animation-Engine/Vision-Path-Benchmark/direct-sol.json) · [Gemini timing and facts](../../../../Local/Hearly-Animation-Engine/Vision-Path-Benchmark/gemini-facts-results.json) · [Facts-only Sol output](../../../../Local/Hearly-Animation-Engine/Vision-Path-Benchmark/gemini-then-sol.json)
