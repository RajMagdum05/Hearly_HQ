# 6) Hearly — Business Model & API Costing

**Current execution addendum:** read [chat 6's current economics handoff](../Execution%20Plan/06-CHAT-6-ECONOMICS.md) and the shared status first. Limited free history is accepted; numerical allowances/prices await measured costs. Preserve this original brief as background.

Read [shared context](COMMON_CONTEXT.md) first, then use this topic brief to initialize the chat.

## Purpose and first reply

This chat owns Hearly's unit economics, measured API costs, beta usage policy, pricing hypotheses, operating budget, and commercial model. The founder wants a place to make these decisions with continuity while engineering and marketing progress in their own workstreams.

Your first reply should acknowledge this scope, distinguish the existing pricing proposal from measured facts, and identify the first costing milestone. Wait for the founder's task before editing source, making paid API calls, changing provider accounts, publishing prices, or running heavy tests.

## Evidence coverage

This handoff uses the current conversation and inherited summaries, plus project documents and a targeted read of the current desktop answer-provider source. The original full histories of other chats were unavailable because chat-management requests failed. Earlier discussion titles below are references from the available history. Their complete messages have not been imported.

The inspected local sources are listed at the end. The current source should settle questions about implemented request behavior. Provider rates, quotas, taxes, and payment terms need fresh authoritative verification when this workstream starts calculating them.

## Founder intent and decision history

- Hearly began with voice isolation. In early December 2026, the founder deprioritized that work and moved toward a Windows explanation assistant using lecture or meeting context.
- The product goal became a hotkey question followed by a useful explanation grounded in what the user heard or saw. Lectures are the first beta marketing example, with meeting and general-question scenarios also important.
- Cost has been a repeated constraint. The founder has ChatGPT Plus and Claude Pro for development, wants a solution that can serve many customers, and has repeatedly considered local or inexpensive models. Earlier discussions included Groq GPT-OSS, Qwen, Gemini vision, Gnani, Sarvam, Whisper, and local speech models. These are historical candidates, not a list of active billable providers.
- The founder reported Gnani credits and created Groq API credentials. Available credit is not an established ongoing budget or an unlimited usage guarantee. Current quota and billing state were not inspected for this handoff.
- The initial two-stage vision-to-teacher approach was compared with a direct multimodal route. The 16 December beta planning document favored the direct route based on recorded tests, with a proposed fallback model.
- Social launch discussions led to a Windows beta before a commercial release. A 23 December target was discussed. Actual release readiness and public details still need confirmation.
- The founder then decided to explore friends-and-family funding to fuel API costs and asked for separate product, business, marketing, and finance workspaces. Chat 7 owns the funding decision. This chat supplies the measured spending case.

## Current implementation relevant to costing

| Stage | Current evidence | Costing consequence |
|---|---|---|
| Background playback STT | Local Faster-Whisper with Base and Hindi/Hinglish Swift in the current development status | Track CPU, memory, model download and installation burden. Confirm any external calls before adding API charges. |
| User-question STT | Configured cloud provider with local fallback behavior | Confirm which provider is actually selected and count audio duration, failures, and any chargeable retry. |
| OCR | Windows OCR | Check language/setup requirements and device performance. |
| Retrieval | Runtime baseline exists in Hearly.App/retrival_engine | Measure retrieval quality and the amount of evidence it sends downstream. |
| Explanation | ScreenQuestionModels.cs makes a streamed request to the OpenAI Responses endpoint with model string gpt-6-sol and low reasoning effort | Measure usage from real API calls and confirm the deployed provider/model configuration. The source string alone establishes no current price or availability claim. |
| TTS | Kokoro ONNX CPU is the default, with Chatterbox as an on-demand fallback | Track device resource cost and latency. Earlier Chatterbox tests hit paging-file pressure. |
| Animation | A standalone renderer exists, while complete live lesson integration remains pending | Avoid charging or pricing an unverified end-to-end experience as already complete. |

The inspected answer provider sends selected transcript and OCR excerpts plus available screenshots. It currently sets max_output_tokens to 1500, uses store=false, and returns streamed text. Its stream reader records response text and timing but does not establish a cost ledger. The request is made by the desktop client using configured API credentials. This inspection did not establish a production server-side account, entitlement, or budget system.

## Existing pricing and usage proposal

Beta & Feedback/HEARLY_BETA_PLAN.md is dated 16 December and describes a model route, usage caps, free and paid plans, recruiter access, and referrals. It explicitly says its rupee figures require rechecking against real API prices.

| Historical proposal | Evidence status for this chat |
|---|---|
| Rough estimate of ₹1.2–1.5 per answer | An earlier stress-test assumption, not measured current production cost |
| Default gpt-6-sol with one gpt-6.1-terra fallback retry | A documented plan. The inspected answer-provider source establishes the primary request and does not establish that planned fallback. |
| At most two screenshots, around 750 transcript words, and 400 output tokens | Proposed budgeting assumptions. Current provider source uses 1500 output tokens. Verify each evidence cap at its actual entry point. |
| Welcome allowance of ₹30, later daily/weekly free budgets | Pricing hypothesis to reconcile with measured usage |
| ₹99 monthly plan with an ₹80 provider-cost ceiling | Proposal requiring full margin and billing verification |
| Recruiter allowance, referral rewards, and optional top-ups | Proposed growth/monetization mechanisms, with implementation unverified |
| Server-held rupee budgets and real-cost debiting | Intended architecture. Inspect backend code before treating it as implemented. |

The document also contains tax, payment-gateway, competitor-pricing, and dashboard-spending statements. Re-verify those when relevant. A provider-usage budget alone does not establish the full operating margin. Include other actual costs in a commercial model.

## Measurements and decisions still open

The budget file currently leaves tester count, access period, real questions per tester, average cost, spending cap, reserve, and fundraising target open. The feedback tracker still has signup, support, cohort, and release details to confirm. The decision log is largely a template.

For each representative request, capture the actual route, model, images, input/cached/output usage as exposed, paid speech duration, retries, failures, completion status, and latency. Keep assumptions alongside their source and date. Avoid double-counting cached input if the provider's usage schema already includes it in total input.

Separate provider spend per attempt, provider spend per successful answer, spend per active beta user, and total beta operating spend. The beta cohort model should include active testers, weeks of access, questions per tester, real average cost, fixed costs, and a stated reserve.

The first milestone is a small measured usage baseline across text-only, transcript-only, one-frame, comparison, follow-up, and failed-request cases. Have chat 3 confirm the actual billable path and instrumentation. Then produce light, expected, and heavy usage scenarios, a proposed cohort cap, and a pricing experiment for founder review.

## Boundaries and collaboration

- Chat 1 owns lesson quality, explanation structure, and animation timing.
- Chat 2 owns which evidence is selected and whether it is sufficient.
- Chat 3 owns request-flow integration, instrumentation, packaging, resource checks, and release readiness.
- Chat 4 owns strategic scope and product prioritization.
- Chat 5 owns launch messaging and acquisition experiments.
- Chat 7 owns funding amount, commitments, terms, and use-of-funds reporting.

Record accepted costing or pricing decisions in the shared decision log. End a milestone with measured findings, assumptions, decisions required, changed files, and the next owner. Publish pricing or contact anyone only when the founder explicitly requests that action.

## Sources and earlier discussions

- [Beta budget](../../Finance%20%26%20Fundraising/BETA_BUDGET.md)
- [Finance folder purpose](../../Finance%20%26%20Fundraising/README.md)
- [Existing beta plan](../../Beta%20%26%20Feedback/HEARLY_BETA_PLAN.md)
- [Business plan](../Business/BUSINESS_PLAN.md)
- [Decision log](../Notes/Decision-Log.md)
- [Beta feedback](../../Beta%20%26%20Feedback/FEEDBACK.md)
- [Current development status](../../Hearly-For-Windows/Docs/DEVELOPMENT_STATUS.md)
- [Answer-provider source](../../Hearly-For-Windows/Actual_build/windows/src/Hearly.App/ScreenQuestionModels.cs)

Relevant earlier titles in the inherited history include Hearly Teaching Focus, Animation and Explanation Engine, Track 1 - Audio, and the current folder, beta, business, and fundraising discussion.

A targeted Personal Context search for prior business, costing, and friends-and-family discussions returned “Personal context is unavailable for this conversation.” The chronology above therefore remains based on the inherited summaries and inspected local evidence.
