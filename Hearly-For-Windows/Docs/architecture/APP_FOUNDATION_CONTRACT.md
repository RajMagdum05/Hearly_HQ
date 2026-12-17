# Hearly interaction foundation — shared implementation contract

Current implementation and verification are tracked in [development status](../DEVELOPMENT_STATUS.md). This document retains its original design and planning context.


Approved 2026-12-10. This supersedes older single-tap / hold-only interaction descriptions. Follow the visual tokens in docs/design/HEARLY_DESIGN_SPEC.md. Preserve Hearly's original Signal H and graphite/lime identity.

## User interaction (both tracks)
- Rest: horizontal top-center capsule; hover expands downward; no taskbar entry. Dismiss collapses without losing the last conversation context.
- Alt+X short tap opens a focused text composer after a 300 ms double-tap window. A hold of 200 ms starts voice capture, release submits. Double short tap starts hands-free microphone capture; the next Alt+X press or Stop and send submits. Esc or Cancel discards an active request. A long second press is push-to-talk, not double tap.
- Typing opens the question composer; hold and hands-free voice capture use a compact listening capsule that returns to the composer after submission. The seven-bar meter uses measured peak/RMS from 40 ms PCM frames, expires stale data after 120 ms, and resets on stop/cancel. This indicates volume, not speech recognition. Background capture is automatic after one-time consent (2026-12-11) and is never required for questions.
- Lifecycle: Ready/Typing -> Listening (voice only) -> Thinking -> Responding -> Follow-up. Until AI is connected the capsule explicitly says Demo thinking and Demo response. Thinking collapses the panel without losing the composer, the response reopens it, and Esc cancels a submitted demo request. Error is truthful and recoverable. Follow-up stays open until dismissed.
- Capture current foreground app before changing focus, retaining it for follow-ups if Hearly itself has focus. Screen pixels, OCR and automatic relevant history retrieval are later work.
- Local question microphone data is bounded to 60 seconds (existing buffer limit), then stopped/submitted. No upload or persistent audio in foundation.
- Demo responses must be labeled simulated; don't present them as real AI. Actual transcript/LLM/TTS not connected at this stage. Do not add new services or dependencies without review.

## Capture and privacy (decided 2026-12-11)
- Zero setup: auto-start with Windows after one-time consent; no manual session start or app picking. VAD over the Windows audio sessions finds the speaking app and auto-captures its audio and window; Hearly sleeps when nothing speaks. Amber tray indicator while capturing, default plus user blocklist, one-click pause.
- All captured data stays on the user's laptop. Only on Alt+X are the question, relevant transcript and 1–3 screenshots sent to the AI provider, with zero-retention settings. Speech is transcribed on-device. See HEARLY_CONTEXT.md for retention.

## Ownership / integration
Codex owns windows/ (WPF shell, global shortcuts, local microphone, session and foreground metadata). Claude Code must NOT edit those files concurrently. Claude owns the standalone notepad/ React + TypeScript teaching experience, as in DEVELOPMENT_PLAN.md.

Approved 2026-12-10 independent foundation work: Codex owns the top-center capsule in windows/src/Hearly.App and its existing tests. Claude owns only new windows/src/Hearly.SettingsUi and windows/tests/Hearly.SettingsUi.Tests directories for a separately buildable WPF settings interface. No shared solution edits or app integration until both are verified. The host retains existing settings persistence. This replaces the immediate notepad assignment during the foundation milestone.

Later teaching deliverable: implement a standalone original Hearly UI preview / teaching surface in notepad/ (if repo has a preexisting notepad, extend it). Match the exact lifecycle labels and design tokens, support mock processing/responding/follow-up, reading and sketchbook views with sample lesson JSON. Keep the native shell's actual Alt+X, recording, tray and window management in WPF; a browser prototype may simulate shortcut interactions but should never capture real microphone or register system-wide hotkeys. No real AI calls yet.

Proposed integration boundary (not yet a wired API): question request = requestId, inputType (text or voice), text or ephemeral audio reference, foreground application/window context, optional prior conversation reference. Lesson response = requestId, status, lesson payload or error. Native host owns activation/cancellation; notepad consumes validated lesson events and returns follow-up text or stop/cancel intent. Use sample fixtures until the schema is agreed; do not independently invent a second native event system.

Verify all states, keyboard accessibility, no manual app picker in question composer, reduced motion, and dismissal/reopen. Explicitly report test results and remaining integration gaps. Keep changes isolated; do not commit/push without coordinating with the owner.
