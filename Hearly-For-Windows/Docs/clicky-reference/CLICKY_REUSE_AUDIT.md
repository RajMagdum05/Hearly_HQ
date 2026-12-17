# Clicky reuse-first audit (2026-12-10)

Owner direction: reuse compatible open-source Clicky components for initial native application, settings, listening and animations; do not rebuild equivalent functionality independently. Retain Hearly's own visual tokens and approved Alt+X modes. Keep current source safe and do not overwrite Claude's notepad files.

## Source choices

- https://github.com/farzaa/clicky — original MIT macOS project; latest official HeyClicky features are private according to the maintainer's README. Swift/AppKit is not a direct Windows build.
- https://github.com/mesomya/clicky-windows — MIT .NET 8 WPF community port; primary candidate for setup, settings, tray and full companion panel. Its README lists Program.cs, CompanionManager.cs, ClickySettings.cs, DesignSystem.cs, Native/NativeMethods.cs, Ui/TrayIconManager.cs, Ui/CompanionPanelWindow.cs, Ui/OverlayWindow.cs, Hotkey/GlobalPushToTalkShortcutMonitor.cs, and Audio/BuddyDictationManager.cs.
- https://github.com/emreyilmaz46/clicky_windows — MIT .NET 8 WPF community port; actual App.xaml.cs and OverlayWindow.xaml.cs were readable. The overlay contains Win32 setup, spring physics, target flight, meter animation, processing spinner, and state-driven transitions. The README also lists MainWindow.xaml.cs, Services/CompanionManager.cs, Services/AudioCaptureService.cs, Helpers/Win32.cs, Helpers/CoordinateHelper.cs, Models/AppState.cs, and Settings/AppSettings.cs.

## Migration order (not a rewrite)

1. Get a pinned complete source checkout of both Windows ports outside the Hearly repo. Inspect license, dependencies, startup behavior and tests; build before selecting the base. Keep source provenance.
2. Port the setup/tray/settings lifecycle from mesomya, including explicit first-run status and second-launch activation. Preserve the existing Hearly app and data until the replacement passes interactive tests. Do not require unrelated Claude/ElevenLabs credentials.
3. Reuse the WPF animation and state pieces from the selected port. Keep original Hearly graphite/lime Signal H, right-edge dock, accessible input, reduced motion and user-approved three Alt+X modes. Do not reproduce the proprietary current HeyClicky UI.
4. Use native capture/hotkey code only after comparing it with the existing local bounded microphone and hotkey implementation. No general keyboard logging, third-party API calls, or background captures enabled by default.
5. Test app launch, tray, setup/preferences persistence, microphone, single/hold/double tap, cancellation, animations, multi-monitor/DPI and focus; only then integrate the agreed AI engines.

## Actual progress

Git clone/ls-remote attempted for both ports, blocked by network access. In-app browser route unavailable. GitHub web cache exposed the README architecture and the WPF port's app entry and overlay source but not the mesomya source files or entire repository. No full upstream checkout acquired. Do not claim the settings/panel has been ported.

Reused the WPF port's nonlinear waveform response and phased pulse, adapted for seven Hearly bars with silence staying flat and reduced-motion support. Reused the processing spinner's 0.8-second rotation and explicit stop, rendered in Hearly's own header. See ClickyMotion.cs and MainWindow.xaml/.cs, with attribution and MIT notice in THIRD_PARTY_NOTICES.md. No other upstream implementation has been imported yet.

Verification: alternate build output bin/clicky-reuse succeeded with zero errors and warnings. 28 app + 7 audio + 11 session + 18 pure hotkey checks passed. Native registration test was blocked by an already registered Alt+X hotkey (old Hearly process 5032 also locked the normal apphost executable). Interactive animation/window test pending.

## Local-source migration: 2026-12-10
Both repositories provided by the owner are now readable locally. Pinned source revisions: mesomya/clicky-windows d6539242fff5c70496f6bab8fac944ba123ae98b and emreyilmaz46/clicky_windows 74dbbbe50c3786b5337ebdf27f9c4c6509a9cd07. Read both settings implementations, the mesomya startup/instance code, tray manager, companion settings panel, project dependencies and licenses. Neither standalone port was built or run: both depend on .NET 8/external packages and include unrelated model providers. The adapted Hearly build uses the existing .NET 10 project and no new package dependency.

Ported the upstream JSON preference persistence (HearlySettings.cs) with atomic replacement and truthful error reporting, and Program.cs named-event second-launch activation (ShowPanelSignal.cs) with cleanup on exit. Reused the tray launch-delay pattern. Integrated preferences in Hearly's existing original dock: expand on hover, open panel on launch, enable animations. Badge click still works when hover is disabled; shortcut and current AI placeholders are unchanged. No upstream provider, credential, startup registry, telemetry, asset, or automatic background capture imported. Upstream license copied into THIRD_PARTY_NOTICES.md.

Build in bin/clicky-reuse succeeded with zero warnings/errors. 35 app checks passed, including 7 new preference/UI/signal checks. Older interactive Hearly process 5032 still owns the old executable and may hold Alt+X; full repeat launch and physical desktop testing pending. Next reuse candidate: native overlay coordinate and window implementation, then user-visible testing before more migrations.
