# Chat 6 — measured costs, free history and Pro hypothesis

Read [master plan](00-MASTER-PLAN.md), [status](01-STATUS.md), [decision log](../Notes/Decision-Log.md), and [original costing brief](../Chat%20Context/06-Business-Model-and-Costing.md).

## Latest business direction

Current-context help is the core experience. Free users should also receive a small allowance of sessions with historical questions so they can experience memory/catch-up value. Expanded historical questions, saved sessions and retention are the proposed Pro benefit. Price and exact entitlements remain open. Quality/correctness is not a premium-only feature.

One session must not mean unlimited questions, unlimited duration or permanent storage. Define the session and limits clearly enough for the user to understand and chat 3 to enforce. An internal cost budget may support user-facing simple allowances without displaying tokens or technical detail.

## Evidence to avoid misusing

- Earlier discussion estimated 200 transcript tokens adding $0.0004, roughly 4 paise at the then-used exchange rate, and roughly ₹0.72 for a hypothetical whole request. This is not measured Hearly cost or a fixed maximum.
- Older beta documents proposed ₹99 pricing and other rupee caps. Treat these as historical assumptions needing reconciliation, not a currently approved margin.
- The 18 December model comparison used CLIs with planner/runtime overhead, cached input and different account reporting. It is not a clean direct-API benchmark. Subscription usage estimates are not necessarily charged invoices.
- Local STT/TTS/OCR avoid some provider charges but consume laptop resources, setup space and maintenance. Cloud speech changes the variable-cost calculation.
- Continuous transcription may have a cost even when no question is asked. Counting only answers can miss session costs.

## M7 task, after traces exist

1. Ask chat 3 for versioned M5/M6 request/usage traces, not another speculative token estimate. Include current, transcript-only, historical visual, meeting recap, follow-up and failed/retried cases.
2. Verify dated rates from the actual provider/model/processing tier and billing account. Separate input, cached read/write, image accounting, billed reasoning/output, any speech duration/tool charges and taxes/payment/FX fees actually applicable. Do not double-count caches.
3. Compute cost per attempt, useful answer, session and active tester. Keep setup/fixed/storage costs and device costs visible. Separate prototype developer-account access from beta service access.
4. Build small/expected/heavy cohort scenarios using explicit activity and session-length assumptions. Include retry/failure overhead and reserve. Show sensitivity to long explanations/animation output, not just extra transcript tokens.
5. Propose a small free historical allowance bounded by sessions and internal use per session. Specify duration, question limit, retention, reset cadence and what happens at expiry.
6. Compare expanded-history Pro options and willingness-to-pay evidence. Do not treat a calculated provider margin as net profit or proof users will pay.
7. Present the founder with a concrete policy and spend cap. Hand the selected policy to chat 3 for metering/enforcement and chat 5 for truthful wording. Do not implement full commercial checkout by default.

## Pass conditions

The budget is reproducible from actual usage and dated rates, with assumptions separated. Free historical access is useful but bounded; long/concurrent sessions, retries and reset behavior are covered. Cohort size, spend review date and reserve are chosen. Instrumentation can reconcile estimates with provider bills. Exact price/allowance decisions are recorded; no public pricing changes without instruction.

If trace instrumentation is missing, return one bounded instrumentation request to chat 3. Do not redesign retrieval to make a spreadsheet fit or trigger new paid tests without authorization. Budget work can identify gaps before M7, but it must not interrupt the active engineering gate with speculative optimization.

## Deliverables

Update the existing finance/beta budget with source dates and scenarios. Produce one free/Pro allowance sheet, a spend review rule, a measurement ledger and a decision handoff. Chat 7 receives the measured funding basis; chat 4 receives the strategic trade-off; chat 3 receives exact enforcement semantics.

## Ready-to-paste task when M7 starts

Later expansion: [09-APP-ACTIONS.md](09-APP-ACTIONS.md) adds A0–A4. Measure extra planning/vision/tool calls, failed actions and bounded retries per successful workflow before extending free/Pro allowances to these actions. Do not assume one workflow costs the same as one explanation or alter M7's beta scope automatically.

> Work on M7. Read COMMON_CONTEXT.md, Product Decisions/Execution Plan/00-MASTER-PLAN.md, 01-STATUS.md and 06-CHAT-6-ECONOMICS.md. Use M5/M6 actual traces and verify the actual provider rates. Prepare a measured cohort budget and a small free historical-session allowance with clear internal bounds, then compare Pro options. Keep old ₹99/₹0.72/4-paise figures labeled historical or illustrative. Return concrete proposed limits and assumptions for founder selection; do not publish prices, change billing or send messages.
