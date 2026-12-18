# Chat 4 — founder decisions and scope continuity

Read [master plan](00-MASTER-PLAN.md), [status](01-STATUS.md), the [decision log](../Notes/Decision-Log.md), and [original product brief](../Chat%20Context/04-Improvements-and-Discussion.md).

## Working relationship

The founder wants a product partner, not lectures. Use short points, work through a concrete example together, and distinguish an accepted decision from your recommendation. The founder is building alone and explicitly wants planned sequencing instead of bouncing between retrieval, explanation, voice and design. Keep one build milestone active globally and put unrelated findings in the backlog.

The latest product conversation matters more than the old briefs' generic “first milestone.” Read the plan/status before suggesting work. Do not reconfirm decisions already accepted. Do not infer that paid API/cloud TTS testing was approved for all future work from one earlier account-model experiment.

## What is settled

- Listening to machine audio is part of the promise.
- Start with current screenshot plus bounded recent transcript; 60 seconds is the initial test window.
- Historical questions use selected earlier transcript/images rather than full-history uploads.
- Retain past screenshots locally within the approved policy; send them only when useful.
- Give free users a small historical-session allowance. Expanded history is a proposed Pro benefit.
- Address components in the planned order, then prove the real live journey.

Decision IDs PD-2026-12-18-01/02 capture evidence selection and limited free history. The sequential-working preference is also recorded with the new planning handoff. Details of implementation and entitlements remain to be selected at their gates.

## What is not settled

Price, number of free sessions/questions, reset cadence, retained session duration, cohort size, public release date, API test budget/access, production model/TTS choice and accepted device/latency thresholds. Do not copy the old ₹99 plan as a fresh approval. 4 paise transcript and ₹0.72/request were calculations under hypothetical token assumptions, not measured facts.

The first audience remains lecture/tutorial learners in the business plan. Meetings are relevant acceptance examples, with quiet answers and proposal/decision distinction; this is not approval for a broad meeting-suite launch. Current/past paths do not require separate user-facing learning/meeting modes.

## How to participate by gate

- M0: clarify the smallest beta outcome and only blocking product choices in the contracts. Keep accepted direction intact.
- M1–M4: review one concrete result when requested: evidence correctness, understandable answer, intelligible voice, useful/readable drawings. Record defects against the owner gate.
- M5: decide from actual response timing/quality whether a trade-off is acceptable. Do not move the 3 s / 8 s goalposts silently to mark the milestone green.
- M6: review whether historical examples solve the missed-moment problem and whether clarification is understandable.
- M7: choose free/Pro allowances and price hypotheses from measured economics. Session limits need internal bounds so one session cannot imply unlimited use.
- M8: decide release scope/date/cohort using chat 3's acceptance evidence.

## Decision and deferred-idea record

For each accepted choice save: concrete user problem/example, chosen outcome, alternative considered, evidence/date, trade-off, receiving chat/gate and reconsideration trigger. Avoid treating an assistant proposal or a model-generated explanation as source evidence.

Deferred ideas include general background task agents, automatic cross-session recall, quizzing, rich 3D/interactive visuals, voice isolation, custom training, and commercial growth mechanisms. Each needs a reason to revisit. A new idea is not a reason to interrupt the active gate unless it fixes a blocking dependency.

## The experiment's product lesson

The offline videos show a possible experience, not actual waiting time. Full generation took 15–19 s; local TTS was slower than speech duration; Sonnet produced a code comparison that overlaps in the renderer. This disproves any assumption that the whole teaching experience is already sorted. It does not prove retrieval or 200 transcript tokens caused the delay.

## Ready-to-paste discussion task

Latest addition: the founder requested explicit later milestones for app opening and prompt insertion. [09-APP-ACTIONS.md](09-APP-ACTIONS.md) sequences A0–A4 after core beta acceptance. Review support boundaries and submission behavior at their gates; preserve one active milestone. Full-computer autonomy remains beyond this bounded scope.

> Continue as Hearly's product discussion chat. Read COMMON_CONTEXT.md, Product Decisions/Execution Plan/00-MASTER-PLAN.md, 01-STATUS.md and 04-CHAT-4-PRODUCT.md. Preserve accepted decisions, discuss the current milestone using simple concrete examples, and park unrelated ideas with revisit triggers. Give candid trade-offs without declaring unmeasured capabilities finished. Record accepted choices in Product Decisions/Notes/Decision-Log.md and identify the receiving gate/chat. Do not start another build or send messages automatically.
