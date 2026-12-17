# Process loopback prototype

Current implementation and verification are tracked in [development status](../DEVELOPMENT_STATUS.md). This document retains its original design and planning context.


This is the first independent background-audio component, in windows/src/Hearly.Listen.
It uses Windows WASAPI process loopback (Windows build 20348 or later) to include
one explicitly selected process tree. No microphone, file recording, cloud service,
or all-system fallback. The test probe accepts 1–60 seconds and discards samples
after each synchronous callback. Native input is 44.1 kHz stereo 16-bit PCM;
16 kHz mono resampling and Silero VAD are deliberately deferred.

## Verification

From the repository root after building:
  
    & 'windows/tests/Hearly.Listen.Tests/bin/Debug/net10.0-windows/Hearly.Listen.Tests.exe' --native

The native test plays a quiet synthetic tone and captures only its own process.
It also selects a separate silent child process while playing the same tone in the
parent to check process exclusion. It prints counts and sample peaks, not content.
Run without arguments for input validation only.

To consent to a short source-specific smoke test, identify the source process-tree
root PID in Task Manager, start suitable test audio, then use:

    & 'windows/tests/Hearly.Listen.Tests/bin/Debug/net10.0-windows/Hearly.Listen.Tests.exe' --pid PID 10

Replace PID with the numeric process ID. Repeat using the same audio with speakers,
headphones, Windows volume zero, and app-level mute separately. A browser tree can
contain several tabs; this is process-tree selection, not tab-level separation.
Peak near zero means no meaningful signal. Record results; do not assume volume
or mute independence until measured. Test only audio you have permission to capture.

## Baseline result

On 2026-12-09, nine checks passed, including active cancellation, native tone capture,
and unrelated-process exclusion. Latest run: 130977 selected-process PCM frames,
peak 1048, zero reported discontinuities; unrelated source 175959 frames, peak 1.
Signal-duration completeness and latency were not benchmarked. Zero-volume,
headphones, real-browser/meeting sources, long-running capture, and source selection
in the desktop session UI are pending. Do not label this as production integration.

## Desktop integration (2026-12-09)
The dock explicitly lists accessible window-owning application processes. Nothing
is selected automatically. Selecting a source pins its PID and start time.
Start opens one cancellable capture worker; Pause closes it before changing state;
Resume opens a new worker for the same pinned source; Stop closes it and returns
to idle. The source cannot change while the session is active or paused.
A closed/restarted source fails closed and must be selected again. The worker
keeps only frame counts, short-window peak amplitude and discontinuity counts;
each raw PCM packet is cleared after processing. No STT or recording file.

The dock follows docs/design/HEARLY_DESIGN_SPEC.md for current states: fixed
transparent host, 30x58/74 DIP Signal H badge, smoked graphite, lime listening,
amber recording, 250x48 listening pill, actual microphone amplitude, tray icons.
The source list is presented inline in the session card. Hover dwell is 120 ms,
leave delay 300 ms, with a basic opacity transition (full spring choreography,
per-band mic spectrum and future teaching/thinking surfaces are deferred).

Native harness: 18 checks passed, including stable source identity, two capture
worker lifecycles, and idempotent stop. WPF offscreen layout/state harness:
11 checks passed, including selected source, recording/paused indicators,
listening pill, inline picker fit and tray icon generation.

Interactive user-desktop, real application speech, headphone and zero-volume
checks remain pending. Browser selection is at process-tree granularity, not
individual tab. The narrow prototype does not yet capture screens.
