# Planner model and vision route test: GPT‑6.2 Sol vs GPT‑6 Sol vs GPT‑6.1 Terra (Codex, 16 Dec 2026)

**Recommendation for the beta now: GPT‑6 Sol (`gpt-6-sol`) at low reasoning effort, using route A (send the retrieved screenshot and transcript directly).** It was the fastest model in this test. It answered every question correctly, and it put a drawing on the first spoken line most often. GPT‑6.1 Terra is a close second and a good fallback. GPT‑6.2 Sol was the slowest and wordiest, but it was still correct. Don't put Gemini Flash‑Lite in the live path. It added about 5.5 s per question, failed 6 of 39 times, and caused 1 wrong answer. It barely shortened the planner call.

> **Codex timings are not API timings.** Each call went through `codex exec` on the ChatGPT Plus plan. That adds about 1.9 s of CLI startup per call. Codex's own agent instructions add about 10–13k cached input tokens per call. Codex also sends the answer only when it is complete, so time to first token, time to first valid beat and total time are all within about 1 s of each other. These numbers compare the models against each other. They do not predict production latency. Measure the real API with streaming before setting a latency target.

## What was run

- **Models.** The Codex model list on this plan has `gpt-6.2-sol` (default effort low), `gpt-6-sol` (default effort **medium**) and `gpt-6.1-terra` (default effort low). That is the only Terra listed; `gpt-5.6-terra` is hidden. All runs used **low** effort. For GPT‑6 Sol, low is one step below its default.
- **Inputs reused from the earlier stress test.**
  - The same 3 lecture questions on the graph-search deck, with the screenshots and transcript excerpts that Hearly's Windows retrieval engine selected (`stress-retrieval-results.json`).
  - The planner prompt (`HEARLY_MODEL_COMPARISON_PROMPT.md`).
  - The playback reducer, used to check that every action references something that exists (`Playback-Benchmark/player.mjs`).
- **Extra set from RAjj.** Four Sliding Window Maximum screenshots from a YouTube lecture, screenshot only with no transcript. I wrote one student-style question for each.
- **Route A (direct).** Screenshots are attached to the Codex call as images, along with the transcript excerpts.
- **Route B (vision first).** `gemini-3.5-flash-lite`, with thinking set to minimal, runs the existing evidence-facts prompt under an 8 s deadline. The planner then receives only text. If Gemini returns a 503, times out or returns no facts, the run falls back to route A.
- **Trials.** 3 trials per lecture question and 1 per screenshot, for each model and route. Each call was a fresh session.
- **Scale.** About 112 Codex calls in total. That is over the 60–80 target because of the added screenshot set and a follow-up rerun (see "What failed"). There were 40 Gemini calls, all on the free-tier key. Nothing was bought.

## Results: lecture questions and screenshots combined (13 questions per model and route)

| Model / route | Valid runs | Correct | Playable | Drawing on first line | Total time median / p90 | Gemini step median | Fell back to A | Output tokens (median) |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| **GPT‑6 Sol · A** | 12 | **12/12** | 12/12 | **11/12** | **9.4 s / 10.4 s** | — | — | 199 |
| GPT‑6 Sol · B | 13 | 13/13 | 13/13 | 13/13 | 15.0 s / 17.8 s | 5.8 s | 2 | 220 |
| GPT‑6.1 Terra · A | 13 | 13/13 | 13/13 | 7/13 | 10.6 s / 11.4 s | — | — | 254 |
| GPT‑6.1 Terra · B | 13 | 12/13 | 13/13 | 4/13 | 14.0 s / 15.5 s | 4.4 s | 3 | 199 |
| GPT‑6.2 Sol · A | 12 | 12/12 | 12/12 | 6/12 | 13.0 s / 14.9 s | — | — | 352 |
| GPT‑6.2 Sol · B | 13 | 12/13 | 13/13 | 6/13 | 18.2 s / 20.6 s | 5.5 s | 1 | 358 |

How to read the columns:

- **First valid beat** came about 1.0–1.1 s before the total in every group, because Codex delivers the whole answer at once. GPT‑6 Sol · A reached its first valid beat at 8.4 s median and 9.3 s p90.
- **Playable** means the reducer found no invalid action and no dangling layout, every evidence ID was one that was supplied, and no answer marked a live target. None was available.
- **Time inside the model**, measured as total time minus the time to `turn.started`: GPT‑6 Sol 7.6 s, Terra 8.8 s and GPT‑6.2 Sol 11.1 s (route A medians).
- **Input tokens** were 15.7k–19k per call, mostly Codex's own instructions. The screenshots added only about 1.5–2.5k. For both Sols, the planner call took about **the same time** in route B as in route A: 10.6 s vs 11.1 s for GPT‑6.2 Sol and 7.5 s vs 7.6 s for GPT‑6 Sol. Terra's planner call was 1.8 s faster with text only, but that saving was smaller than the Gemini step it needed.

Lecture questions only (9 per group), total time median: GPT‑6 Sol A 9.4 s, Terra A 10.6 s, GPT‑6.2 Sol A 12.7 s. For B: 15.6 s, 14.0 s and 17.6 s. The earlier stress test measured GPT‑6.2 Sol at medium effort inside reused Codex chats at about 17.5 s to speech ready. Low effort with fresh `codex exec` calls is faster.

## What failed and why

1. **Gemini Flash‑Lite was unreliable on the live path.** 6 of 39 calls failed: three HTTP 503 `UNAVAILABLE` and three hit the 8 s deadline. Successful calls took 5.5 s median, 7.0 s p90 and 7.5 s max, slower than the 3.7 s seen in the earlier test. Each fallback also cost the wasted Gemini wait (up to 8 s) on top of route A.
2. **Vision facts caused 1 wrong answer.** On the deque dry-run screenshot (s3), Flash‑Lite read the `ind` and `val` columns as "the deque contains 4 and 5." Terra then returned `insufficient`. Every model answered correctly from the raw screenshot.
3. **GPT‑6.2 Sol · B made one incorrect teaching claim** on the "why not a plain monotonic stack" screenshot. It said that two slides after the first window, −1 becomes the maximum. That window is [−1, −3, 5], so the maximum is 5. The rest of its explanation was right.
4. **Two Codex CLI crashes**, one for GPT‑6.2 Sol · A and one for GPT‑6 Sol · A. Each time the process exited after about 2 s with no output. These are harness failures, not model answers, and they are left out of the timings. The API would not have this step.
5. **Harness bug, fixed.** The first follow-up turns failed because `codex exec resume` does not accept `-s`. I fixed the harness and reran cases A and C, both turns, for all three models.
6. **Smaller issues.**
   - GPT‑6.2 Sol · B once added irrelevant slide-colour detail ("brown Walnut to purple Willow").
   - Terra · B once said "without the transcript I can't confirm his exact reasoning" while still answering.
   - GPT‑6.2 Sol often held its first drawing until the second line. GPT‑6 Sol drew on the first line 11 of 12 times.

## Comparison cases (one run per model, scored with the rubric in `HEARLY_MODEL_COMPARISON_CASES.md`, 0–2 per dimension)

| Case | GPT‑6 Sol | GPT‑6.1 Terra | GPT‑6.2 Sol |
| --- | --- | --- | --- |
| A spreadsheet | Answer 2 · Evidence 2 · Visual 2 · Speech 2 · **Follow-up 2** (says subtracting B7 works and that B2:B6 is simpler; moves `current_range` to [0,4]) | 2 · 2 · 2 · 2 · **Follow-up 1** (says subtracting works but moves the outline to B2:B6 while speaking about subtraction; doesn't say B6 is more direct) | 2 · 2 · 2 · 2 · **Follow-up 1** (says subtracting works but doesn't mention that ending at B6 is more direct) |
| B meeting | 2 · 2 · 2 · 2 (search Thursday, exports wait for the check, no owner) | 2 · 2 · 2 · **Speech 1** (first caption packs three facts into one long sentence) | 2 · 2 · 2 · 2 |
| C series lamps | 2 · 2 · 2 · 2 · **Follow-up 2** | 2 · 2 · 2 · 2 · **Follow-up 2** | 2 · 2 · 2 · 2 · **Follow-up 2** (richest 6 V → 3 V + 3 V picture) |
| D one sentence | 2 (one sentence) | 2 | 2 |
| Time (first turn / follow-up) | 6.5–11.0 s / 7.5–8.9 s | 6.6–11.7 s / 7.9–8.4 s | 6.6–16.1 s / 9.6–11.1 s |

There were no hard failures: no wrong reasoning, no invented source claims, and no live marks without a fallback. All case A first turns attached an `if_target_missing` notepad fallback to the live mark that needed one. Replayed on the supplied snapshot state, all six follow-ups had zero invalid references.

## Recommendation

- **Use GPT‑6 Sol at low effort with route A for the beta.**
  - Send the one or two retrieved screenshots directly with the transcript excerpts.
  - Send text only when the question needs only the transcript.
  - Keep the 8 s deadline idea for the planner call itself, and retry once on a second model.
- **Use GPT‑6.1 Terra at low effort as the fallback model.** It was about 1 s slower per answer but just as accurate, with slightly less consistent first-line drawing.
- **Keep GPT‑6.2 Sol out of the live path for now.** It adds about 3.5 s per answer for slightly richer examples and was the only model to state a wrong value.
- **Keep Gemini Flash‑Lite off the live path.**
  - Use it only for background work: precomputing slide facts while the lecture plays, or summarizing large screenshot sets when the planner input would otherwise be too big.
  - In this test it was slower, failed 15% of the time, misread one board, and saved far less planner time than it added.

Limits of this test:

- It covers one recorded lecture plus four YouTube screenshots, with 1–3 trials each.
- Correctness and rubric scores are my own judgments against the expected answers.
- Nothing here measures the real OpenAI API, streaming time to first token, TTS, or the Windows overlay.
- Before launch, repeat the lecture questions against the real API for GPT‑6 Sol and Terra with streaming on, and stamp first token, first valid beat and first audible speech in the Windows app.

## Files

- Harness: `codex-model-test/run.mjs` and `codex-model-test/summarize.mjs`
- Raw runs: `codex-model-test/results/routes-*.jsonl` (lecture), `screens-*.jsonl` (your screenshots), `cases-*.jsonl` (comparison cases; turn-2 rows under 500 ms are the failed resume attempts)
- Screenshots tested: `codex-model-test/screens/`

## Addendum: compared with the 8 Hearly reference scenes (`Hearly-Scenes/`)

I turned each scene's situation into a planner input (`codex-model-test/refs/scenes.json`): the question, what is on screen, the transcript, and the live targets. Each model then answered the scene's first question and the scene's own follow-up. I compared the output with the Hearly lines scripted in each scene's `play.html` (`refs/turns.txt`).

**Coverage.** The Plus limit was hit again partway through, during GPT‑6.2 Sol's scene 6 follow-up. The limit resets at 9:56 PM IST.
- Scenes 1–6: complete for GPT‑6 Sol and Terra, and for GPT‑6.2 Sol except its scene 6 follow-up.
- Scenes 7 (quiz me) and 8 (meeting recap): not run for any model.

| Scene | Reference Hearly says | Do the models match it? |
| --- | --- | --- |
| 1 Why did that number leave? | Window held 1, 3, −1 → moved right → 1 out, −3 in → same size. Follow-up: k = 3 is fixed, four numbers would be too many, so 1 steps out. | **Yes, all three.** All three draw the row and window and move the box. In the follow-up, all three draw the "four numbers" wrong window and remove it, which is the same idea as the reference's crossed-out version. **Missing:** none rings the numbers on the real slide or points at the `k = 3` / `ans.add` line, as the reference does. |
| 2 Missed the reasoning (Hinglish) | 4 and 3 are in both boxes, 9 already counts them, only 2 is owed back, 9 − 2 + 5 = 12. Follow-up: you can re-add, but a window of 1000 means 1000 adds vs 2. | **Yes, all three replied in Hinglish** with the same reasoning and the 9 − 2 + 5 = 12 equation. GPT‑6.2 Sol is closest: it shows both windows and links the shared 4 and 3. GPT‑6 Sol is the only one that marked the 2 on the paused slide. **Follow-up is weaker than the reference:** GPT‑6 Sol and Terra say re-adding takes more steps for big windows; GPT‑6.2 Sol says both are two calculations here. None used the 1000-size example. |
| 3 Silent editor (prints 4 times) | 0 is the first turn, then 1 and 2, `<=` lets 3 in, so four prints. Follow-up: starting at 1 prints 1, 2, 3; for 0, 1, 2 drop the `=`; which did you mean? | **Yes.** All three blame the 0 start and `<=`. GPT‑6 Sol and GPT‑6.2 Sol mark the 0 and `=` in the editor, as the reference does. Their follow-ups give both options, almost word for word like the reference, though neither asks "which did you mean?". Terra's follow-up gives only the start-at-1 option. |
| 4 Forgotten moment (recursion stairs) | The check lets the last call finish; steps 3, 2, 1; at 0 stop; then return back up. Follow-up: call first → −1, −2, never stops, RecursionError. | **Yes, all three** draw stairs 3‑2‑1‑0, stop at 0 and return back up. In the follow-ups all three show 0 → −1 → −2. **Missing:** none says the 18:42 timestamp or "RecursionError". |
| 5 Missed decision (quiet) | Friday was agreed for invitations; export waits for QA. Follow-up: Leo proposed both at 14:06, and at 14:09 Asha settled it. | **Yes, all three**, and they separate the proposal from the decision correctly. None quotes the times in the caption. |
| 6 Picture it (recursion) | Boxes inside boxes with a key in the smallest; the key is the stopping rule. Follow-up: each box hands the key back, which is the return. | **Yes, all three chose nested boxes on their own**, the same picture as the reference. Their stopping point is "empty box" or "no box inside" instead of a key. GPT‑6 Sol and Terra's follow-ups (each box hands the answer back out) match the reference. |

**Overall:** yes, they give the same explanation as the references. In 6 of 6 scenes, the key reasoning, the order of ideas and the main notepad picture match. Every output replayed with zero invalid actions. Answers were shorter than the references (2 lines median vs about 3–5). The repeated differences:
1. **Fewer marks on the real screen.** The reference rings, boxes or underlines the lecture or editor in every on-screen scene. The models used a live mark in only 3 (GPT‑6 Sol), 1 (Terra) and 1 (GPT‑6.2 Sol) of their answers, even when targets were supplied. A prompt rule such as "when a live target exists for the thing you name, mark it on that line" should close this.
2. **No "predict first" or quiz turns, and no timestamps.** The reference ends several scenes with "your turn" questions and quotes times like 18:42 or 14:09. The current planner contract has no ask/predict action, so this needs a contract change, not a different model.
3. **Scaling arguments are thinner** (scene 2 follow-up).

Speed on these scenes (median first turn / follow-up): GPT‑6 Sol **8.8 s / 8.8 s**, Terra 9.3 s / 8.6 s, GPT‑6.2 Sol 11.9 s / 11.1 s. This does not change the recommendation: GPT‑6 Sol, direct route. Raw outputs: `codex-model-test/results/refscenes.jsonl`.
