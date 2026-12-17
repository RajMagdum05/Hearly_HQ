# Natural follow-up playback benchmark

GPT‑6.2 Sol ran at medium reasoning in a fresh Codex chat. It returned the three first turns as a batch. The playback harness executed each plan and sent Sol the surviving notepad objects, links, and delivered lines for each follow-up. It supplied no hand-authored notepad state. The source targets in this test are simulated. The Windows app's production overlay and audio path are outside this harness.

| Case | Result with GPT‑6.2 Sol |
| --- | --- |
| Checkout queue, slide disappears mid-answer | The replay cleared the live mark during the first spoken segment and kept the arrival and service rates on the notepad. On a follow-up about eighteen arrivals per minute, Sol kept that context and added a correct two-shoppers-per-minute decline and a time-to-clear formula. The explanation implies a gradual decline. An explicit “No, it won't disappear right away” would answer the learner's wording sooner. |
| Weighted average from the screen | Sol illustrated why the ninety fast tickets dominate the overall average. When asked about equal ticket counts, it reused the actual team rows and added the correct ten-minute result under the original weighted average. |
| Quiet meeting decision | Sol showed that Monday signup was invite-only and support was unassigned. When challenged about Lee, it accentuated the existing support and error-rate-report items, keeping the two responsibilities distinct. Both turns remained in quiet mode. |

The state replay executed all six lesson scripts with zero invalid action references. It checked the mid-segment mark clear and verified the final queue calculation, equal-ticket average, and support ownership highlight. Headless Chrome independently rendered the checkout answer and follow-up with audio muted and confirmed that the source marks cleared and the two-per-minute calculation appeared. The [browser preview](../../../../Local/Hearly-Animation-Engine/Playback-Benchmark/sol-6.2-preview.html) can play the captured Sol lessons with browser speech where available, or display them as captions. Audible delivery was not verified. The [replay trace](../../../../Local/Hearly-Animation-Engine/Playback-Benchmark/sol-6.2-replay.json) records the state delivered to the follow-up and the final state.

## Opus 5.5 comparison

Claude Code authenticated through the Claude Pro subscription. The installed Claude Code 2.1.170 rejected Opus 5.5, so the test used a temporary copy of 2.1.280. Claude Code reports `claude-opus-5-5` for both calls, with medium effort requested. Opus and Sol received the same synthetic cases. Opus's second call received the original evidence and the state produced by replaying its own first answer. Sol's follow-ups ran in its original Codex chat. The provider environments differed.

| Case | What Opus did compared with Sol |
| --- | --- |
| Checkout queue | Opus used separate live marks for arrivals and capacity. After the simulated slide switch it kept the notepad and used the capacity fallback. Its follow-up was more direct about the wait: “No, the line starts shrinking, but it doesn't disappear right away.” Sol explained the same rate and backlog in two short segments; Opus used four. |
| Weighted average | Both correctly calculated 3.6 minutes first and 10 minutes for equal ticket counts. Opus drew links and added a 50-tickets-each illustration. Sol reached the follow-up answer in one segment and reused the two team values. |
| Quiet meeting | Both correctly kept support unassigned and distinguished Lee's report from support ownership. Opus drew a richer Monday-to-Wednesday timeline. Sol was more compact and prompted attention to the existing owner labels in one segment. |

Both models completed all six lesson scripts with zero invalid action references. Sol used **12 speech or caption segments** across the six replies and Opus used **23**. Opus repeatedly applied the `wrong` role to correct facts or calculations, including an accurate queue-growth calculation and an accurate unassigned-support label. The commands execute, but the error styling can mislead. Define a separate role for a valid unfavorable outcome or use a neutral emphasis.

**Beta decision for this pilot:** Sol 6.2 is the front-runner. It answered the three cases correctly, continued from its own drawings, and delivered these explanations in fewer segments. Opus's explicit answer about the queue is a useful reference for making Sol's first spoken line more direct. Both the [Sol preview](../../../../Local/Hearly-Animation-Engine/Playback-Benchmark/sol-6.2-preview.html) and [Opus preview](../../../../Local/Hearly-Animation-Engine/Playback-Benchmark/opus-5.5-preview.html) use a simulated source and the same browser replay harness. This is one sample per model and does not verify native Windows targeting or audible TTS timing.

[Opus first-turn output](../../../../Local/Hearly-Animation-Engine/Playback-Benchmark/opus-5.5-first.json) · [Opus follow-up output](../../../../Local/Hearly-Animation-Engine/Playback-Benchmark/opus-5.5-followups.json) · [Opus replay trace](../../../../Local/Hearly-Animation-Engine/Playback-Benchmark/opus-5.5-replay.json)
