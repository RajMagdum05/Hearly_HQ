# Hearly model comparison, first pass

GPT‑OSS‑120B and GPT‑6 Sol received the same planner instructions, three worked examples, four new cases, and two fixed follow-up snapshots. Each model returned all six lessons in a single JSON response. This was a controlled script review with one run per model. The lessons were not played in a renderer, and neither follow-up tested retention of the model's own previous scene. The provider surfaces and reasoning settings differed. Groq used `openai/gpt-oss-120b` at low reasoning, the Hearly Windows app's setting. Codex used `gpt-6-sol` at its default medium reasoning. No enforced JSON schema was used.

| Case | Groq GPT‑OSS‑120B | GPT‑6 Sol |
| --- | --- | --- |
| Spreadsheet, live screen | Correctly explained the inclusive range and chose both marks. Supplied no notepad continuation if the page disappeared and omitted the weekday-only formula. | Drew the days, moved the outline to Monday through Friday, and supplied the corrected formula. If the formula target disappears, the beat has a notepad branch. The branch directly checks only the formula target, so the other mark still needs independent verification. |
| Spreadsheet follow-up | Suggested changing the range to B2:B6. Skipped the question of whether subtracting B7 would work and left the existing outline untouched. | Answered yes, drew the subtraction, highlighted Saturday, and then showed the shorter range using the existing outline. |
| Meeting decision | Correctly distinguished search from exports and said the check had no named owner. Put everything in one long caption and displayed only the owner. | Displayed the two release outcomes and the unassigned owner in separate beats. Used `insufficient` for the whole answer, exposing that the contract needs a rule for partially answered questions. |
| Lamps in series | The narration gave the core causal chain. The three connections referenced display labels that were never created as object IDs, so the circuit plan cannot render as written. | Created three named nodes and connected their IDs into a loop. Described the reduced current and equal voltage split in separate segments. |
| Lamp follow-up | Explained that current is the same in both lamps. Showed a voltage equation without using the existing diagram. | Explicitly corrected the misconception and used the existing lamp IDs. Reconnected lamps that were already linked, so the renderer would need to update the edge or the planner should label the existing connection. |
| Short answer | One sentence, zero actions. Made unsupported general claims about who can edit drafts and who can view published pages. | One sentence, zero actions. Explained publication in terms of availability to the intended readers. |

## Decision from this run

Sol was stronger on visual planning and follow-up continuity in this sample. GPT‑OSS provided mostly sound core explanations, but returning valid JSON did not guarantee that the drawings could play or that the follow-up answered the actual question. Add a check for references to declared objects or existing scene objects. Define how a response represents a partially answered question, and give the player a rule for verifying each live mark independently.

This run is enough to identify those gaps. It does not establish a release threshold, end-to-end latency, or the winner when both models use identical reasoning settings. Judge Claude against the same evidence and rubric. Then test playback and actual interruption and continuation before making a beta model decision.

[Groq raw response](../../../Local/Hearly-Animation-Engine/HEARLY_BENCHMARK_GROQ_RAW.json) · [Sol raw response](../../../Local/Hearly-Animation-Engine/HEARLY_BENCHMARK_SOL_RAW.json)

## GPT‑6.3 Astra follow-on

GPT‑6.3 Astra ran at medium reasoning in a fresh Codex chat with the identical prompt and six-case batch. All six returned lesson objects parsed successfully. Astra did not see the other models' outputs.

| Case | Astra compared with Sol |
| --- | --- |
| Spreadsheet, live screen | Astra separated the two marks into their own spoken cues and gave each a different notepad fallback. Sol showed the stronger moving-range visual in the initial answer. |
| Spreadsheet follow-up | Both answered yes, showed the subtraction, and moved the existing outline. Astra explicitly said the formulas give the same result and used the supplied row to place the formula. |
| Meeting decision | Astra delivered the two release outcomes and unassigned check with `answer` status. It correctly distinguished Rina's release-notes commitment, though that extra line was optional. Sol was more restrained but marked the whole response `insufficient`. |
| Lamps in series | Both built a valid loop using declared objects. Astra added an explicit one-lamp versus two-lamp comparison using six volts and three volts per lamp. It tied the reduced voltage and current to lower power. |
| Lamp follow-up | Astra used the existing lamps and illustrated equal current with the same count of charges per second before, between, and after them. It distinguished charge flow from energy transfer. Sol corrected the misconception concisely but issued another connection between already-connected lamps. Astra's four spoken segments could be shortened while keeping the demonstration. |
| Short answer | Both used one sentence, no drawing, and qualified the audience appropriately. |

Astra is the strongest overall teaching reference from this pass. Keep Sol's moving-range explanation as a separate reference for the initial spreadsheet answer. This is still a one-run script comparison with fixed follow-up snapshots. In particular, Astra's initial spreadsheet answer did not create the `days` and `current_range` objects supplied by the benchmark's follow-up snapshot. Its actual multi-turn continuity has not been demonstrated by this result.

[Astra raw response](../../../Local/Hearly-Animation-Engine/HEARLY_BENCHMARK_ASTRA_RAW.json)
