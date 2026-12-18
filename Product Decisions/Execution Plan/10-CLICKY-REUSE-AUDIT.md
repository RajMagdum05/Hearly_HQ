# Public Clicky vs Hearly — source audit and reuse plan

Inspected 18 December 2026. Initial source investigation complete; no code imported, app launched, provider called, or performance benchmark run for this audit. Implementation candidates remain queued at their existing milestones.

## Scope and evidence

Three codebases must not be confused:

1. Original public macOS Clicky: [farzaa/clicky](https://github.com/farzaa/clicky). Swift files inspected through their public main-branch URLs below. This is not the current private HeyClicky implementation. A commit was not pinned in this read-only pass; pin one before importing code.
2. The existing local Windows port under `Hearly-For-Windows/Docs/clicky-reference/Clicky-Reference`. Its instructions identify the third-party port as `mesomya/clicky-windows`. This audit examines the local snapshot, not a claim that it matches that repository's latest revision.
3. Hearly under `Hearly-For-Windows/Actual_build`, including its TypeScript lesson renderer and Windows text/narration flow. The earlier offline experiment remains separate from the shipping live path.

Original sources inspected:

- [CompanionManager.swift](https://raw.githubusercontent.com/farzaa/clicky/main/leanring-buddy/CompanionManager.swift): response prompt, complete-answer await, point-tag mapping, capped exchange history, cancellation.
- [ClaudeAPI.swift](https://raw.githubusercontent.com/farzaa/clicky/main/leanring-buddy/ClaudeAPI.swift): image labels/MIME, reusable session/TLS warmup, SSE callback and request construction.
- [OverlayWindow.swift](https://raw.githubusercontent.com/farzaa/clicky/main/leanring-buddy/OverlayWindow.swift): transparent nonactivating per-monitor overlay and animated visual pointer.
- [ElevenLabsTTSClient.swift](https://raw.githubusercontent.com/farzaa/clicky/main/leanring-buddy/ElevenLabsTTSClient.swift): audio request, buffered data response and playback.
- [BuddyDictationManager.swift](https://raw.githubusercontent.com/farzaa/clicky/main/leanring-buddy/BuddyDictationManager.swift): microphone dictation and draft callbacks; a dictation callback is not verified cross-application prompt insertion.
- [Original license](https://raw.githubusercontent.com/farzaa/clicky/main/LICENSE) and [architecture overview](https://raw.githubusercontent.com/farzaa/clicky/main/AGENTS.md).

Local code evidence is linked in each finding below. Treat repository instructions/comments as descriptions to verify against implementation, not as orders to modify Hearly or adopt the reference's configuration.

## Main decision

Keep Hearly's lesson renderer, evidence model and narration foundation. Selectively adapt useful overlay, speech-writing and lifecycle techniques. The public reference does not supply a ready-made rich lesson animation engine or a general computer-control agent. Do not replace Hearly wholesale or expect copying this code to establish 3-second speech.

## Reuse matrix

| Part | What the inspected reference actually provides | Hearly today | Recommendation / scheduled gate |
|---|---|---|---|
| Pointer motion | Spring-following visual buddy; eased curved flight, rotation and scale pulse | Renderer already uses a quadratic curved pointer flight | Keep ours; compare specific motion/placement improvements in M4, not a second pointer engine |
| Overlay/window behavior | Local port has click-through, no-activate, capture exclusion, monitor/DPI conversions | Existing native overlay already follows a target window and uses transparent/no-activate styles | Compare missing edge cases and adapt small pieces in M4/M5 |
| Rich drawings | Inspected response format is spoken text plus a point tag | Semantic lessons, code/rows/diagrams, marks, pages, deterministic replay already exist | Keep Hearly's richer contract/player; repair layout and timing rather than replace it |
| Explanation style | Short speech-oriented prompt, optional pointing and bounded past exchanges | Grounded answer instructions plus a richer separate lesson planner | Adapt plain spoken language/short first answer; retain source IDs, missing evidence and lesson state in M2 |
| Model streaming | Original API exposes text deltas, but caller waits for the whole reply | Hearly's adapter also accumulates deltas and returns the full answer | Implement incremental playable segments in M2/M5; copying either full-answer path is insufficient |
| Speech lifecycle | Connection warmup, cancellation, and local port's resolved output device/startup deadline | Hearly already warms Kokoro, cancels old speech and prefetches next sentence | Study device/error handling at M3; diagnose current inference delay before swapping providers |
| Open named apps | No general installed-app command executor found in inspected response/control paths | Worker/process launch and settings helpers, not a general app-command feature | Build A0/A1; do not label incidental Process.Start calls an agent |
| Insert prompt into Claude | No verified arbitrary external-field typing path in inspected local port; brain tools explicitly disabled | Accessibility code reads playback browser tabs, not an editable-field insertion engine | Build A2/A3; reuse our own Windows primitives where suitable |
| Historical explanations | Original keeps recent user/assistant exchanges, not a retrieved lecture timeline | Timestamped transcript/image/OCR stores and retrieval baseline | Keep/invest in Hearly's M1/M6; chat memory is not evidence of the lecture |

## Finding 1 — pointer animation is useful reference, not a missing engine

The local port's [OverlayWindow.cs](../../Hearly-For-Windows/Docs/clicky-reference/Clicky-Reference/src/Clicky/Ui/OverlayWindow.cs) contains `UpdateBuddyMotion`, `UpdateFlightAnimation`, `BeginBezierFlight`, and pixel-to-DIP conversion. It animates a drawn pointer; it does not move the operating system's mouse to execute a click.

Hearly's [engine.ts](../../Hearly-For-Windows/Actual_build/Animation_engine_build/src/engine.ts) already has the mark action around line 1480 and an eased quadratic pointer path around line 1550. It also handles unavailable targets and maintains a reproducible render(time) path. There is limited value in importing another curved-flight implementation just because it looks smooth.

Candidate: compare distance-aware travel, rotation, endpoint offset, and transition polish against Hearly's existing motion. If adopting a spring, do not break deterministic seeking/replay with uncontrolled wall-clock state. Keep the semantic target-ID contract and verify the current target; clamped model coordinates are not reliable target verification.

M4 proof: same verified target in two viewport sizes; no obscured code/labels; stable end position, deterministic replay, and immediate disappearance/fallback when the source target is stale. Reject the adaptation if it adds a second player or worsens readability/performance.

## Finding 2 — Windows overlay pieces are more directly portable

The port's `HandleSourceInitialized` applies no-activate/click-through/toolwindow styles and capture exclusion. It converts physical display coordinates to WPF DIPs, with monitor offsets. These are concrete C# candidates, subject to comparing what Hearly already does.

Hearly's [native overlay Program.cs](../../Hearly-For-Windows/Actual_build/Animation_engine_build/windows-overlay/Program.cs) already sets nonactivating/transparent styles, follows client bounds and hides when the source is not current or visible. It is a separate overlay development host, not proof of full live app integration.

M0 inventory should identify genuine gaps, including exclusion from capture, multi-monitor scaling, taskbar/work-area behavior, and lifecycle cleanup. M4/M5 should test only selected gaps. Do not swap a target-window overlay for an all-monitor companion without a product reason.

## Finding 3 — use speech-writing principles, preserve grounding

The original prompt favours a short natural response, legible screen specifics, spoken-friendly numbers and descriptions rather than reading code aloud. It attaches a simple point marker. The original response manager limits retained exchanges to ten.

Hearly's [ScreenQuestionModels.cs](../../Hearly-For-Windows/Actual_build/windows/src/Hearly.App/ScreenQuestionModels.cs) already instructs short spoken explanations, treats captured content as quoted evidence and reports missing/unreadable evidence. Its [planner](../../Hearly-For-Windows/Actual_build/Animation_engine_build/prompts/planner.md) adds evidence IDs, structured actions and missing-target fallback.

M2 candidate: improve the first short spoken segment, pronunciation of code/symbols and separation of spoken text from animation metadata. Keep Hearly's evidence/meeting-commitment rules. Do not import the reference's branding/persona, unbounded elaboration rule, or ten full exchanges as a default token budget. Use bounded relevant lesson/conversation state instead.

M2 proof: the C++ example plus a second question; first segment answers the confusion, raw code/backticks are not spoken awkwardly, claims are grounded, and the lesson remains playable. Measure quality and output length; no assumption that an identical prompt produces identical quality.

## Finding 4 — comments overstate streaming in the public speech path

Original `ClaudeAPI.analyzeImageStreaming` supports deltas. However, `CompanionManager.sendTranscriptToClaudeWithScreenshot` awaits the full result, ignores the text callback for display, then invokes speech. The inspected `ElevenLabsTTSClient` comment claims early streaming playback, but implementation awaits `session.data(for:)` and creates the player afterward. Thus the inspected path buffers the response audio before playback. This is source evidence, not a benchmark of today's private app.

The local Windows [brain client](../../Hearly-For-Windows/Docs/clicky-reference/Clicky-Reference/src/Clicky/Brain/ClaudeCodeBrainClient.cs) similarly returns a complete result. Its [EdgeTtsClient.cs](../../Hearly-For-Windows/Docs/clicky-reference/Clicky-Reference/src/Clicky/Tts/EdgeTtsClient.cs) waits for `SynthesizeToMp3Async` before playback. A warm connection or a stream-json flag alone does not establish early audible output.

Hearly's adapter accumulates response deltas; [App.ScreenQuestions.cs](../../Hearly-For-Windows/Actual_build/windows/src/Hearly.App/App.ScreenQuestions.cs) submits the completed answer to narration. [AnswerNarrator.cs](../../Hearly-For-Windows/Actual_build/windows/src/Hearly.App/AnswerNarrator.cs) already warms Kokoro and prefetches subsequent sentence clips. Therefore our tasks are incremental provider-to-narrator delivery and the measured synthesis bottleneck, not merely adding warmup again.

Reuse candidate at M3: resolved audio endpoint handling, bounded playback initialization and visible text when speech fails. Do not adopt an undocumented Edge service protocol as a production dependency without separately evaluating supported access, stability and costs. No narrator change was selected in this audit.

## Finding 5 — visible pointing is not computer control

The local [NativeMethods.cs](../../Hearly-For-Windows/Docs/clicky-reference/Clicky-Reference/src/Clicky/Native/NativeMethods.cs) provides cursor reading, hotkey hooks, styles and window positioning. The inspected port has no general typing/clicking execution loop. The brain launch explicitly passes empty tools and an empty MCP configuration. Its URL-opening helper and Claude-process launch are not a natural-language installed-app executor.

Original dictation supplies draft text through callbacks within its interaction flow; that alone does not demonstrate reliable insertion into an arbitrary Claude field. The original public code inspected here cannot be cited as an implementation of today's private agent feature.

Hearly's [BrowserScreenTabs.cs](../../Hearly-For-Windows/Actual_build/windows/src/Hearly.App/BrowserScreenTabs.cs) already uses Windows accessibility to inspect browser playback-tab identity. This is useful familiarity/infrastructure, not verified editable-field detection. Existing process launchers start workers/settings/the app itself, not arbitrary user-requested applications.

A0–A3 remain necessary: installed-app resolution, explicit action vocabulary, original-focus tracking, editable-target verification, insertion/result checking and cancellation. Screenshot-to-coordinate mapping can support seeing; it must not become unverified clicking/typing. Follow [09-APP-ACTIONS.md](09-APP-ACTIONS.md).

## Adoption backlog — bounded work at existing gates

| ID | Owner/gate | Task | Done when |
|---|---|---|---|
| R0 | Chat 3 / M0 | Add this source inventory to baseline; pin sources and check licenses/dependencies before copying | Keep/adapt/build decision recorded for each selected component; no duplicate architecture |
| R1 | Chat 1 / M2 | Test short spoken-first explanation style with Hearly grounding/chunks | Useful first segment and measured incremental result, using the same evidence |
| R2 | Chat 1 with 3 / M3 | Compare warmup already present and device/cancellation handling | Missing lifecycle behavior identified and measured; inference cause not assumed |
| R3 | Chat 1 / M4 | Compare existing pointer path against reference motion; fix our actual layout defect first | Selected adaptation improves actual playback without breaking seeking/target loss |
| R4 | Chat 3 / M4–M5 | Test genuine overlay gaps: DPI, monitors, focus, capture feedback | Supported cases pass with one existing host/player |
| R5 | Chat 3 / A0–A3 | Use public reference only for applicable UI/focus concepts; implement missing action layer | Open-app and prompt insertion checks pass; no false inference from visual pointing |

This audit closes the initial read-only investigation requested by the founder. R0–R5 are follow-through tasks within existing gates, not new simultaneous builds or evidence that M0 is passed. No REA installation or proprietary-app inspection is required for this public-source audit.

## License, provenance and confidence

The original and local port include MIT notices permitting modification/reuse subject to preserving required notices. Before importing a substantial component, record the exact upstream revision/local file, license, dependency/assets scope, destination and adaptation. Do not automatically import branding, onboarding media, telemetry, example credentials/proxy URLs or assumptions about consumer subscription access.

Local snapshot SHA-256 values recorded during this audit:

| File under local reference | SHA-256 |
|---|---|
| src/Clicky/Ui/OverlayWindow.cs | 3D6FAE7383258A21FB57B2845044B7080A90E9A6E41CA02FE333081F68A561FA |
| src/Clicky/CompanionManager.cs | BA3600978F06BBCD147E9907C59D974B82825C8F605CC41DD5F7B90537700BB8 |
| src/Clicky/Brain/ClaudeCodeBrainClient.cs | E903BEDC5FC8BF78E8A9B881A9938D169398B13306BB8E86D0A2F46DDC999DB5 |
| LICENSE | 8E1E0418EB8B8E7017C8852851ED2E1B4A3CB518919279FE60F436EA88C734E4 |

High confidence: the inspected implementations support the bounded findings above and Hearly already duplicates some infrastructure. Unmeasured: integration effort/savings, pointer accuracy, actual response speed, quality across users and behavior of the latest proprietary HeyClicky. Source inspection alone cannot promise those outcomes.

## R0 disposition at M0

**R0 complete.** The local reference is a nested checkout of `mesomya/clicky-windows` at `d6539242fff5c70496f6bab8fac944ba123ae98b` (`main`, clean at inspection). The four earlier SHA-256 values match the checked-out files. The other reference files below are tied to this same commit. The original Swift links above remain historical research, with no Swift import selected. [M0 source inventory and contracts](../../Hearly-For-Windows/Docs/M0-BASELINE-AND-CONTRACTS.md)

Paths in the source column are relative to `Docs/clicky-reference/Clicky-Reference`; destinations are relative to `Actual_build`. **Adapt** means a bounded candidate at its listed gate, contingent on the verification in the row. **Keep** and **Build** use Hearly as the implementation base.

| Gate / owner | Decision and benefit | Reference file → Hearly destination | Verification at that gate |
|---|---|---|---|
| R1 · M2 · Chat 1 | **Adapt** the short, speakable first answer and code pronunciation guidelines. **Keep** Hearly grounding, meaningfully short segments, evidence IDs and missing-evidence behavior. | `src/Clicky/CompanionManager.cs` (`CompanionVoiceResponseSystemPrompt`) → `Animation_engine_build/prompts/planner.md` | In the same C++ evidence and a second example, the first segment explains the confusion, code remains legible in the drawing, and narration describes the code naturally. Compare first segment timing and length with the existing prompt. |
| M2/M5 · Chats 1/3 | **Build** complete incremental segments on Hearly’s adapter and validator. **Keep** existing HTTP and retrieval foundations. | `src/Clicky/Brain/ClaudeCodeBrainClient.cs`, reference only: complete response and disabled tools. Existing destinations `windows/src/Hearly.App/ScreenQuestionModels.cs`, `App.ScreenQuestions.cs`, `Animation_engine_build/src/validate.ts`. | Measure first validated segment vs. final output. Reject partial/invalid records, cancel stale requests and verify normal app entry. |
| R2 · M3 · Chat 1 with 3 | **Keep** Kokoro, warmup, prefetch and current fallback structure. **Adapt if needed** the active preferred/default endpoint lookup and the bounded playback-init pattern, after reproducing an actual endpoint/startup fault. Keep usable answer text on failure. | `src/Clicky/Tts/EdgeTtsClient.cs` (`ResolveOutputDevice`, startup deadline) → `windows/src/Hearly.App/AnswerNarrator.cs` playback path. WAV input and Hearly’s speech adapters stay local. | Headphones/default and removed device cases, cold/warm playback, live audible timestamp and failure/cancel test. The reference timeout can leave its background startup running; require ownership/cleanup that prevents late speech. No Edge service protocol or NAudio dependency is selected by R0. |
| R3 · M4 · Chat 1 | **Keep** the deterministic curved pointer, semantic drawings and single renderer. **Adapt if useful** distance-based travel or endpoint offset that improves target legibility. **Build** the code-block layout correction in Hearly first. | `src/Clicky/Ui/OverlayWindow.cs` (`BeginBezierFlight`, `UpdateFlightAnimation`) → `Animation_engine_build/src/engine.ts` existing mark/pointer path. | Two viewport sizes, readable code, stable target endpoint, identical seek/replay results, no stale mark after loss. Accept the motion change only if it improves the comparative playback. |
| R4 · M4/M5 · Chat 3 with 1 | **Keep** the target-window host, physical client bounds, click-through and no-activate behavior. **Adapt** a small capture-exclusion helper if actual Hearly capture includes its own overlay. **Adapt if needed** monitor-local pixel-to-DIP/work-area handling at the placement boundary. | `src/Clicky/Native/NativeMethods.cs` (`ApplyCaptureExclusion`) and `src/Clicky/Ui/OverlayWindow.cs` (`HandleSourceInitialized`, conversions) → `Animation_engine_build/windows-overlay/Program.cs`. Keep native target placement and dev probe behavior; no all-monitor companion. | Current source has no host affinity call and no explicit mixed-DPI placement proof. Test actual capture pixels, foreground/click-through, differing DPI and negative origins, target moves/minimize/close, taskbar/work area and cleanup. Keep intentional verification capture working. M4 proves it in the host; M5 proves it with actual capture and cancellation. |
| R5 · A0–A3 · Chat 3 | **Build** the bounded action lifecycle, app resolution, focused-field insertion and verified editable targeting at their gates. **Keep** Hearly’s Windows window/source and accessibility primitives where applicable. | `src/Clicky/Native/NativeMethods.cs`, `src/Clicky/Brain/ClaudeCodeBrainClient.cs`, reference only. Action integration within `windows/src/Hearly.App/` when A0 defines the contract. | Verify original focus, result, cancellation and no unintended submit against the cases in the action plan. Visual pointing establishes neither an editable target nor execution. [Action gates](09-APP-ACTIONS.md) |
| M1/M6 · Chats 2/3 | **Keep** Hearly transcript, screenshot, OCR, permissions and retrieval baseline. **Build** current source/time selection first and improve labeled historical recall at M6. | `src/Clicky/CompanionManager.cs`, reference only for exchange memory. Keep `windows/src/Hearly.App/retrival_engine/` and Hearly capture/storage. | Scoped labeled IDs, explicit unavailable/ambiguous states, real capture evidence and measured payload bounds. Exchange memory cannot substitute for a captured session. |

For **each** Adapt row, record the pinned repo/revision, exact source path and symbols, Hearly destination and copied/modified portions at the gate. For any material copied/adapted from the port, preserve both copyright lines and the MIT permission notice in source/distribution notices. The port license and R1/R3/R4 file hashes are recorded above; R2 `EdgeTtsClient.cs` is `B6DFF73571B9FF1F9D0B73B010D036B3B499A04B2592437A759B6E6443E40828`, and `NativeMethods.cs` is `C1C34A9E6C0D47D25A96C2C65529AE97CEE6F61552E5AA5CB0844DB2E1A05A88`. Check the license and redistribution scope of any added dependency at adoption, especially playback libraries. The port project references NAudio, Whisper.net and System.Speech; none transfers by default. Prefer writing the small prompt/motion changes in Hearly’s existing terms. No branding, media, provider mechanism, or complete reference component was imported during M0.

These source findings support the scheduled candidates only. The current private HeyClicky engine, computer control and live speeds remain outside the inspected evidence. Hearly’s latency will be measured at its own M2–M5 gates.
