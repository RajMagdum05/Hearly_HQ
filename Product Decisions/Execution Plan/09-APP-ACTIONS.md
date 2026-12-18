# Hearly — app actions expansion

Added 18 December 2026 at the founder's request. Build these capabilities one by one after the core beta flow passes M8. M9 launch/funding is not an engineering prerequisite. These are planned features, not capabilities established in the current build. The next active task remains M0 in chat 3.

Read [master plan](00-MASTER-PLAN.md) and [status](01-STATUS.md) first. Chat 3 owns action execution and target verification; chat 1 owns prompt composition and action-result explanations; chat 2 supplies relevant source context; chat 4 owns scope and priorities. Chats 5–7 receive evidence and cost implications when available.

## Product outcome

The [public Clicky source audit](10-CLICKY-REUSE-AUDIT.md) found no ready-made general control loop in the inspected response path/local port. R5 therefore remains an A0–A3 build task, not a port of an existing agent. Existing visual pointer code can inform UI but is not mouse/keyboard action execution.

The founder wants Hearly to help explain a task and also carry out bounded instructions such as “Open Spotify” or “Write a prompt for me here in Claude.” Combine these with Hearly's listening context where useful. Sharing a screen/voice interface with HeyClicky is not proof of a unique advantage; usefulness and reliability must be demonstrated.

Start with explicit actions, not unrestricted control of the whole computer. Distinguish generating text, selecting its destination, inserting it, and submitting it. Default prompt-writing behavior is to leave a draft for review. The founder has requested prompt insertion; automatic submission behavior is not yet selected.

## Does an action need a screenshot?

| Request | Context / target information |
|---|---|
| Open Spotify | Installed application identity and launch result; a screenshot is not inherently necessary |
| Write a generic prompt in the field I clicked | User instruction plus verified original focused field; no screenshot is inherently needed |
| Write a prompt about the visible error | Readable error/context, from structured app text or current screenshot, plus a verified destination field |
| Write a prompt about the lecture | Relevant transcript and, if useful, screen evidence from M1/M6; plus the destination field |
| Find Claude's input box and insert the draft | Structured accessibility/app/browser information when available; fresh screenshot/vision as a possible fallback; verify the editable target before inserting |

A screenshot can explain what the user is seeing or help locate a control. It does not, alone, guarantee that the coordinates still identify the correct editable field. Historical screenshots may inform the prompt's content but cannot identify a live typing destination.

## Sequence

| Gate | Outcome | Lead | Dependency |
|---|---|---|---|
| A0 | Small action contract and verified target/result lifecycle | Chat 3 | M8, then expansion task started |
| A1 | Open a named installed application | Chat 3 | A0 |
| A2 | Generate and insert a prompt into the field the user focused | Chat 3, prompt work in 1 | A1; M2 teaching/model path; M1/M6 context when relevant |
| A3 | Find the intended input field automatically | Chat 3 | A2 |
| A4 | Execute one bounded multi-step app workflow | Chat 3 | A3 |

Each gate has its own completion record. Do not begin A3 because screenshots already exist, or A4 because opening one app works. No new agent-model stack, new platform/browser integration, or cloud budget is selected by this plan.

### A0 — action foundation

Inspect Windows/hotkey/focus and any existing automation code before introducing a new module. Keep evidence selection separate from action execution. Define a small explicit action vocabulary, request ID, intended destination, bounded parameters, state/result, cancellation and error behavior. Use complete validated actions rather than execute arbitrary generated shell commands.

Distinguish “tell me how to open Spotify” from “open Spotify.” A cheap deterministic path may handle simple explicit commands; add model interpretation only for cases that need it. Define a short clarification for genuinely ambiguous app/target requests. Capture the original focused application/field before Hearly's own overlay takes focus, and invalidate stale targets when the user switches destinations.

Deliver: a documented action/result contract, existing-code inventory, source-versus-destination context rules and a small manual action fixture. Pass when explanation and action intents stay distinct, cancellation produces no further input, and invalid actions fail visibly without an execution loop.

### A1 — open an application

Example: “Open Spotify.” Resolve a real installed app identity using a supported Windows launch path, invoke it, and verify the observed result. If it is already open, bring it forward where supported; do not create repeated instances unnecessarily. If it is absent or the name is ambiguous, report that or clarify. Installing software, signing in, or choosing an account is not implied by opening an app.

Check: Spotify when installed; one other installed app; already running; missing/ambiguous name; launch failure; cancellation. Record success verification and request-to-open timing. A screenshot-only guess or a successful launch API return is not proof the expected app is visible/ready.

Pass: intended installed app opens/is brought forward in the tested cases, failures are accurate, and the action layer neither searches unrelated folders nor runs arbitrary model-written commands. Record exact supported launch routes and limits.

### A2 — write into a user-focused field

Example: user clicks Claude's prompt box and asks “Write a prompt asking Claude to explain this lecture example.” Preserve the original field identity across the hotkey/overlay interaction. Generate a draft from the instruction and only the relevant permitted context. General prompt requests do not automatically need transcripts or screenshots.

Insert into that verified editable field using the chosen supported input route. Avoid silently replacing an existing draft/selection; define append/replace behavior explicitly and clarify if the request cannot resolve it. If the user moved focus, the field is no longer editable, or the wrong app is active, stop or ask for the destination rather than type elsewhere. If a clipboard route is used, preserve and restore the user's clipboard where supported and document its limits.

Leave the prompt unsent by default. Distinguish “draft inserted” from “prompt sent.” Do not repeatedly paste after uncertain success. Cancellation must release held keys and prevent further text input.

Check: empty Claude field, existing draft, user switching apps, Hearly taking focus, noneditable target, multiline/code text, cancellation, and one other ordinary text field. Observe the exact resulting text and destination. Verify the draft reflects supplied evidence without copying irrelevant session history.

Pass: correct text reaches the originally selected field, existing work is handled as agreed, nothing is submitted by default, and changed/uncertain focus cannot redirect typing unnoticed. Measure generation time and insertion time separately.

### A3 — find the field automatically

Example: “Write this prompt in Claude” when the user has not clicked its box. Choose one supported environment first, such as one browser-hosted Claude page or the installed desktop app; do not claim both without testing.

Inspect available accessibility/browser structure before relying on image coordinates. Where a screenshot is necessary, use a fresh permitted frame, find a candidate, then verify that the candidate is the intended editable field in the current application. Recheck after navigation, scrolling, resizing or focus changes. Avoid duplicate Claude windows/threads by clarifying which destination when necessary.

Check: window resize, scroll, two matching windows, page still loading, missing/disabled input, a moved target, and a misleading historical screenshot. An unreliable target should yield a short clarification or the A2 fallback: ask the user to click the field.

Pass: the chosen supported environment reliably identifies the correct live input in the agreed cases, checks editability, and inserts the A2 draft. No click/typing based solely on stale coordinates. Record vision/tool calls, latency and failure rate before expanding support.

### A4 — one bounded multi-step workflow

First workflow: “Open the chosen Claude destination, write a prompt about the lecture step, and leave it ready for me.” Reuse A1–A3; plan a small list of allowed steps, execute one, observe its result, then continue. Stop on an unexpected screen, account dialog, unavailable app, failed insertion or cancellation. Do not create an unbounded retry/replanning loop.

Define submission separately if later requested. Opening an app does not authorize unrelated messaging, account changes or other actions. Expand the action vocabulary only for a concrete selected user workflow and test its result verification.

Pass: one complete workflow succeeds through normal Hearly input with observable step results and clear completion text. Partial failure reports what actually happened and leaves no hidden action running. Cancellation works between steps. General full-computer autonomy remains a future product decision, not a claim established by this milestone.

## Cost, UX and release handoffs

- Chat 1: compose useful prompts from selected evidence; distinguish drafting, insertion and sending in concise responses. Do not change the explanation planner's contract mid-beta merely for future actions.
- Chat 2: reuse M1/M6 for prompt content. Live destination verification belongs to chat 3; retrieving an old image is not target detection.
- Chat 3: implement action lifecycle, original focus capture, supported app routes, verification, stop/error behavior and integration. Reserve shared files on the board.
- Chat 4: review one concrete action at a time and record support boundaries, submission choices and whether to expand beyond the first workflow.
- Chat 5: publish only verified supported actions. Opening Spotify is not a claim that Hearly can control every app.
- Chat 6: measure extra model/vision/tool calls per successful action, failed attempts and multi-step retries. Revisit allowances rather than assume ordinary answer cost covers all actions.
- Chat 7: include actions in a funding milestone only after scope and measured cost exist; no new funding amount is implied.

Use [08-MILESTONE-TEMPLATE.md](08-MILESTONE-TEMPLATE.md). Keep cold/warm timing, destination correctness, context correctness, tool/model usage and cancellation results separate. Update the status board after each action gate. No agent implementation was started by adding this plan.

## Ready-to-paste task when expansion starts

> Start A0 only after the core beta gate has passed and this expansion is the active task. Read COMMON_CONTEXT.md, Product Decisions/Execution Plan/00-MASTER-PLAN.md, 01-STATUS.md, 03-CHAT-3-INTEGRATION.md and 09-APP-ACTIONS.md. Inspect existing app/focus/automation code and define the smallest validated action/result and target lifecycle for opening installed apps and later drafting into a focused field. Keep A1–A4 queued until their dependencies pass. Preserve the existing learning flow and finish with a written A1 handoff and measurable pass conditions.
