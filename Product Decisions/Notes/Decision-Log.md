# Decision Log

Keep the existing architecture documents authoritative. Record new decisions and proposed changes here.

## New decision
- Date:
- Decision ID:
- Related task:
- Problem:
- Options:
- Chosen direction:
- Evidence:
- Trade-offs:
- What would trigger reconsideration:
- Status: Proposed / Accepted / Revisit
- Architecture files to update, if accepted:

## Open experiments
- Fixed three-second uploads versus speech-pause batching and early flush on demand (G3.2).
- Teaching prompt examples versus baseline; fine-tuning depends on observed results (G8.5–8.7).

## 2026-12-18 — Question-grounded beta answers
- Decision ID: PD-2026-12-18-01
- Related task: Product discussion / beta evidence selection.
- Problem: Give grounded answers without sending the entire captured history for every question.
- Chosen direction: For the beta, use the user's question with a screenshot and the required retrieved transcript to generate an answer. Select relevant evidence rather than attach the entire session.
- Evidence: Founder accepted this flow in the product discussion. Existing UI screenshots show timestamped transcript fragments; retrieval accuracy, request cost, and latency remain unverified.
- Trade-offs: Evidence selection can miss or mismatch context. The approximately four-paise transcript increment discussed is an illustrative calculation, not a measured cost or cap.
- What would trigger reconsideration: Retrieval errors, excessive response delay, or measured costs exceeding the beta budget.
- Status: Accepted
- Workstream handoff: Chat 2 owns evidence selection; Chat 3 owns integration and usage/latency instrumentation; Chat 1 consumes selected evidence for explanations; Chat 6 evaluates measured costs. Handoff recorded here; no messages sent to other chats.
- Open choices: Transcript window, retrieval method, image inclusion rules, and meeting catch-up behavior remain to be agreed and tested.
- Architecture files to update, if accepted: Owner workstreams should reconcile their authoritative contracts before implementation; no architecture change made in this discussion.

## 2026-12-18 — Limited free access to past-context questions
- Decision ID: PD-2026-12-18-02
- Related task: Beta business model.
- Problem: Users need to experience historical-context answers before deciding whether expanded access is valuable.
- Chosen direction: Include a small free allowance of sessions with past-context questions. Expanded historical access is the proposed Pro upgrade direction.
- Evidence: Founder explicitly requested some free sessions for past asking, with limited access.
- Trade-offs: Free historical access incurs processing and retention costs; session limits alone may not bound usage within a session.
- What would trigger reconsideration: Measured free usage costs, poor historical retrieval quality, or low repeat use / upgrade interest.
- Status: Accepted for limited free access; Pro pricing and exact entitlements remain provisional.
- Open choices: Number of free sessions, historical-question allowance within each session, session duration, retention, reset cadence, and Pro price.
- Workstream handoff: Chat 6 owns allowance economics and pricing proposals; Chat 3 owns eventual metering/enforcement; Chat 5 should use confirmed entitlements only. Handoff recorded here; no messages sent to other chats.
- Architecture files to update, if accepted: None yet; implementation limits await agreed entitlements.

## 2026-12-18 — Sequential founder workflow and seven-chat planning
- Decision ID: PD-2026-12-18-03
- Related task: Detailed execution plan for existing chats 1–7.
- Problem: Switching between retrieval, explanation, TTS and animation makes solo development hard to finish and verify.
- Chosen direction: Work through one build milestone at a time, verify it, record the handoff and address other findings at their scheduled step. Use chat 3 as the shared engineering checkpoint and retain the existing seven workstream roles.
- Evidence: Founder explicitly requested plan-wise work, deferred TTS fixes until their turn, and asked for a detailed plan with context for chats 1–7.
- Trade-offs: Some known downstream issues remain intentionally queued while prerequisites are completed.
- What would trigger reconsideration: A blocking dependency, regression or explicitly accepted scope change.
- Status: Accepted working method. Detailed gates, numerical targets, provider choices, budgets and allowances in the execution plan remain proposals or open choices unless separately accepted.
- Workstream handoff: Product Decisions/Execution Plan/README.md links the master plan, shared status and seven current handoffs. Start with M0 in chat 3 when the founder starts that task. No messages sent to other chats.
- Architecture files to update, if accepted: None in this planning task. M0 should reconcile current contracts before implementation.

## 2026-12-18 — Future prompt writing in the active app
- Decision ID: PD-2026-12-18-04
- Related task: Agentic expansion discussion.
- Problem: Founder wants to ask Hearly to write a prompt into an active application such as Claude, using relevant context when needed.
- Chosen direction: Record this as a desired future bounded action capability. It does not change the current beta milestone sequence or establish full computer control as implemented.
- Evidence: Founder explicitly requested prompt writing in Claude while discussing HeyClicky-like interaction and Hearly differentiation.
- Trade-offs: Generating text, identifying the correct editable field, inserting it and submitting it are separate operations. A screenshot can help contextual understanding but is not itself a reliable typing target.
- What would trigger reconsideration: Core beta acceptance, repeated user demand, and a demonstrably reliable action/targeting path.
- Status: Accepted future product intent; implementation route, priority and submission behavior remain to be designed.
- Workstream handoff: Deferred list in the execution plan; chat 4 owns prioritization and chat 3 would own app-action integration. No messages sent.
- Architecture files to update, if accepted: None now.

## 2026-12-18 — Add sequential app-action milestones
- Decision ID: PD-2026-12-18-05
- Related task: Founder request to update the plan with app opening and prompt insertion.
- Problem: Preserve the desired agentic expansion as concrete steps without switching away from the core beta build.
- Chosen direction: Add A0 action foundation, A1 opening installed apps, A2 drafting into a user-focused field, A3 automatically finding the field, and A4 one bounded multi-step workflow. Keep core beta milestones first and one build gate active at a time.
- Evidence: Founder explicitly asked to add these capabilities to the plan and review/build each one in sequence.
- Trade-offs: Automatic target finding requires more verification than writing into a field selected by the user. Screenshots are conditional inputs, not universally required. Full-computer autonomy remains outside the established bounded workflow.
- What would trigger reconsideration: Core beta acceptance, action reliability/cost evidence, or an explicit priority change.
- Status: Accepted addition to planned scope; implementation route, supported environments, submission behavior and future budget remain open.
- Workstream handoff: Product Decisions/Execution Plan/09-APP-ACTIONS.md; chat 3 leads execution, chat 1 prompt composition, chat 2 evidence, chat 4 scope, chats 5–7 verified claims/economics/funding. Current next task remains M0. No messages sent.
- Architecture files to update, if accepted: A0 will inspect and propose the smallest action contract; no app code changed now.

## 2026-12-18 — Inspect public Clicky before adopting components
- Decision ID: PD-2026-12-18-06
- Related task: Founder requested public-source inspection, comparison with Hearly and inclusion in the plan.
- Chosen direction: Complete a read-only source audit now; route bounded reuse proofs through existing M0/M2/M3/M4/M5/A0–A3 gates, preserving one active build milestone.
- Evidence: Original public Swift response/overlay/API/TTS code, the local MIT Windows reference port and Hearly's current provider/narrator/renderer/overlay source inspected. Report: Product Decisions/Execution Plan/10-CLICKY-REUSE-AUDIT.md.
- Findings: Useful overlay/motion and speech-writing patterns; Hearly already has curved pointer motion, richer semantic lessons and warm/prefetched narration. Inspected public response paths still wait for complete output; the local port disables model tools and does not supply a general computer-control engine.
- Status: Accepted investigation request completed. Component adoption choices are recommendations pending their gate's measured proof, not accepted production replacements.
- Trade-offs: Selective reuse can reduce duplication; integration/licensing/dependency checks and unmeasured performance remain. Public code is not the modern proprietary HeyClicky implementation.
- What would trigger reconsideration: Demonstrated quality/performance improvement, source changes, licensing/dependency incompatibility or a new verified implementation.
- Workstream handoff: Chat 3 owns R0/R4/R5; chat 1 owns R1/R2/R3 with integration support. No messages sent and no reference code copied into app source.
