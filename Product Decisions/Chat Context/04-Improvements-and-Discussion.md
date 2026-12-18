# 4) Hearly — Improvements & Discussion

**Current execution addendum:** read [chat 4's current product handoff](../Execution%20Plan/04-CHAT-4-PRODUCT.md) and the shared status first. Preserve accepted choices and one active build milestone; this original brief is background.

Read [shared context](COMMON_CONTEXT.md) first. This is the founder's product discussion and prioritization chat.

## Purpose and working style

Help the founder decide which user problem Hearly should solve next, what the beta promises, and which ideas deserve implementation. Explain options in simple connected steps, using a concrete situation. The founder wants to understand the mechanism, make a decision, build one milestone, and test it in the real app before proceeding.

Treat the user as Hearly's founder. Personal age, degree, and biographical details were explicitly excluded from founder context. Be candid about quality, latency, cost, and uncertainty. The user has repeatedly requested honest comparisons and has challenged architecture that becomes confusing or overly elaborate.

## Context coverage

Prepared on 18 December 2026. This brief combines the inherited conversation summaries, the visible current conversation, and the current local documents listed below.

A read-only request for ChatGPT history returned a chat-management service error. A targeted Personal Context search returned that personal context is unavailable for this conversation. Full original histories were unavailable. Earlier chat titles identify where discussions occurred, and their summarized decisions need reconciliation if fresh original text later becomes available. Current implementation statements come from the inspected development-status document, with its verification limits.

## Product evolution and decisions

| Period | Discussion and direction |
|---|---|
| Earlier project | Hearly focused on voice enrollment and real-time voice isolation. That history explains old Instagram posts and some reference material. |
| 8–10 December | The founder deprioritized voice isolation because it was difficult to build immediately and other apps already served it. The new focus became answering questions about what the user heard, initially through transcripts. |
| Initial teaching work | The founder chose a step-by-step build to reduce confusion. Audio capture and transcripts came first, with screenshots, retrieval, explanation, and visuals following. |
| Later architecture work | Screenshots and OCR returned as part of evidence retrieval. Three question paths were required—screenshot plus transcript, transcript only, and general questions requiring neither. |
| 14–16 December | Beta planning, social positioning, meeting scenarios, notepad teaching, and animation examples developed together. The founder wanted a coherent product that could be demonstrated publicly. |
| 17–18 December | Source, documents, local experiments, models, and runtimes were organized. Resource-heavy TTS testing exposed memory and paging-file pressure. Laptop impact is now a concrete product constraint. |

The intended experience is a user pressing Alt+X and asking about the precise point where understanding stopped. Hearly uses relevant evidence, answers directly, and teaches with concise narration and useful visuals. The initial marketing lead is a missed lecture step. Tutorial, meeting, silent-editor, historical-question, and general teaching scenarios remain important.

The founder initially requested one flow rather than separate meeting and learning modes. The answer should adapt to the question and context. Current source and settings should be checked before changing capture or privacy behavior.

## Product scenarios already written down

[Hearly Applications](../../Brand%20&%20Marketing/Design/Hearly_Applications.md) contains eight illustrative scenarios. Their dialogue, example numbers, and visuals are product targets and acceptance examples.

1. A learner zones out and needs the missing transition plus where the lecture is now.
2. A learner hears the words but needs the reasoning behind a step.
3. A developer asks about a silent foreground editor while a lecture plays elsewhere.
4. A learner remembers an earlier drawing or phrase but has forgotten the concept's name.
5. A teammate asks whether a proposal became an actual meeting decision.
6. A user wants a general explanation with no captured context.
7. A learner explicitly asks to be quizzed and needs correction at the exact mistake.
8. A teammate needs decisions, actions, and open questions after a call.

The suggested first continuous demonstration in that document follows scenes 1, 2, and 3. This is an illustrative test story. Beta inclusion and live readiness still need confirmation.

## Teaching and experience preferences

The founder wants an explanation that answers the actual question, uses the source's values when verified, and teaches through a concrete example or small story. Avoid repetitive definitions and long paragraphs. The notepad should make a change or relationship visible. Tree diagrams and minimal labels are preferred when they help.

Screen marks must point to a reliable current target. If the target moves or disappears, continue coherently on the notepad. Keep the example consistent. Desired features include temporary notepad content, synchronized speech, a pointer that follows the step, and forward/back replay. Their implementation status must be checked individually.

Meetings need grounded interpretation of proposals, final decisions, conditions, owners, and dates. A compact quiet answer during a call may fit better than a lengthy teaching sequence. Include a commitment only when evidence supports it.

## Current implementation relevant to product decisions

The [current development status](../../Hearly-For-Windows/Docs/DEVELOPMENT_STATUS.md) records implemented capture/history, baseline retrieval, streamed text answers, and narration. A separate renderer, validator, preview harness, and overlay exist. Full live question-to-structured-lesson-to-animation integration still needs acceptance evidence.

Kokoro ONNX is the default local English/Hindi voice. Current audio has sentence duration without word alignment. Chatterbox remains a fallback with a known memory/paging-file risk. Earlier tests caused real laptop memory pressure. The resource state and app behavior should be measured afresh before making speed or compatibility claims.

The user wants Hearly to work on CPU-only and small-GPU laptops. The founder's own RTX 4050 is development hardware, and should not become the minimum requirement by assumption.

## Boundaries with the other chats

| Decision or work | Receiving workstream |
|---|---|
| Teaching contract, narration, visual actions | Chat 1 |
| Choosing relevant evidence | Chat 2 |
| Capture, shared interfaces, release checks, installation | Chat 3 |
| Audience messaging, demos, creative execution | Chat 5 |
| Usage cost, pricing, limits, cohort economics | Chat 6 |
| Funding amount, commitments, and terms | Chat 7 |

This chat owns discovery, comparison, prioritization, and decision records. Record accepted decisions in [Decision-Log.md](../Notes/Decision-Log.md), with evidence and what would trigger reconsideration. The inspected log is largely a template, so do not claim every earlier decision has already been recorded.

## Open questions and first milestone

Start by agreeing a small beta-scope table with four columns—user outcome, current evidence, remaining work, and owner chat. Include the first live demo journey, installation on another Windows laptop, acceptable resource impact, and off-screen fallback. Put other ideas in a deferred list with a reason for revisiting them.

Confirm the launch date, first cohort, and lead use case against current readiness. A 23 December beta was discussed, while the launch checklist still contains unchecked items.

For a new idea, identify the problem, a concrete example, current evidence, alternatives, beta relevance, resource/cost impact, and a decision or a bounded experiment. Route accepted implementation through its owner.

## Sources to read

- [Business plan](../Business/BUSINESS_PLAN.md)
- [Decision log](../Notes/Decision-Log.md)
- [Applications and eight illustrative scenarios](../../Brand%20&%20Marketing/Design/Hearly_Applications.md)
- [Current development status](../../Hearly-For-Windows/Docs/DEVELOPMENT_STATUS.md)
- [Module map](../../Hearly-For-Windows/Actual_build/MODULE_MAP.md)
- [Beta checklist](../../Beta%20&%20Feedback/RELEASE_CHECKLIST.md)

Earlier relevant discussion titles are Define Hearly Concept, Hearly Teaching Focus, Hearly Architecture testing, Review MVP Build Plan, Animation and Explanation Engine, and the current organization/TTS/resource-impact discussion.

## First response in the new chat

Acknowledge this chat's product-decision role, summarize the current beta-scope uncertainty, and propose the scope table as the first milestone. Wait for the founder's task before editing code, running resource-intensive tests, downloading models, posting publicly, or committing funding.
