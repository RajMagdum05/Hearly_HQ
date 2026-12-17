# Hearly notepad (interface lifecycle, simulated)

Standalone React + TypeScript + Motion surface for Hearly's question and lesson
lifecycle, per `Architecture and Context/APP_FOUNDATION_CONTRACT.md` and
`docs/design/HEARLY_DESIGN_SPEC.md`.

**Everything is simulated.** No AI model, transcription, TTS, microphone,
network call or system-wide hotkey. Lessons come from local fixtures and are
labelled "Simulated" in the UI.

## Run

```powershell
cd notepad
npm install
npm run dev        # http://localhost:5173 preview
npm test           # unit + component tests (Vitest, jsdom)
npm run build      # typecheck + production build into dist/
```

## Lifecycle

`Ready/Typing -> Listening (voice only) -> Processing -> Responding -> Follow-up`,
with a truthful, recoverable `Error`. Labels: Ready, Typing, Listening…,
Processing, Responding, Follow-up, Error.

| Input (preview) | Result |
| --- | --- |
| Alt+X short tap (page-local) | Typing, composer focused after the 300 ms double-tap window |
| Alt+X hold ≥ 200 ms | Listening (simulated meter), release submits |
| Alt+X double tap | Hands-free Listening; next Alt+X or "Stop and send" submits |
| 60 s of voice | Stops and submits automatically |
| Esc / Cancel | Discards the active request; last lesson stays |
| Esc when idle / close button | Dismiss; conversation kept for reopen |

Alt+X here is a page-level stand-in only. The real shortcut, microphone and
foreground-window capture belong to the WPF shell in `windows/`.

## Layout

- `src/lifecycle/machine.ts` pure reducer (all transitions, request building, 60 s cap, stale-answer guard)
- `src/lifecycle/useLifecycle.ts` wires the reducer to a host, timers, simulated mic level and step playback
- `src/lifecycle/simulatedHost.ts` fixture-backed stand-in for the native host and lesson pipeline
- `src/contract/types.ts` DRAFT request/response shapes from the contract's proposed boundary (not a wired API)
- `src/lesson/schema.ts`, `validate.ts` lesson v1 types and validator (drops unsupported actions with warnings)
- `src/lesson/fixtures/` simulated lessons (sliding window, follow-up)
- `src/components/` Notepad frame, Composer, Conversation
- `src/preview/` preview-only harness and Alt+X gesture simulator
