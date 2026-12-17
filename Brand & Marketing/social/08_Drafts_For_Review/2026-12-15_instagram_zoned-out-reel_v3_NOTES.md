# Hearly Reel v3: "I zoned out" (28 s, 9:16, 60 fps, -14 LUFS)

Draft for review. Not posted.

## What changed from v2
- Smoother opening: fades in from black over ~1 s. Lines rise in gently one by one ("Lecture 16." at 0.9 s, "Minute 41." at 2.0 s, the message at 3.4 s, "You look back…" at 5.0 s). Soft ticks instead of slams, muffled music fading in. The hard cut to "Wait." now comes at 6 s.
- The Alt + X moment now shows the real Hearly capsule, rebuilt from Hearly-For-Windows (MainWindow.xaml / .cs):
  - 10.3 s: the capsule appears (scale .85 -> 1, back-ease), green "wake" bloom, the five bars do their intro dance, plus the app's own pop-open sound.
  - 10.5 s: listening. Blue-indigo glow breathing on 2.2 s, the bars move with your voice, and the app's ListenStart tone (A5 -> E6). The question types in as you speak ("Hold and ask.").
  - 12.4 s: you let go. ListenStop tone, the glow turns violet-rose and drifts, the spinner shows (transcribing badge), and the bars ripple.
  - 13.25 s: the Answer chord (E5, C#6, G#6) plays and the notepad slides in.
- Glow colours, ring sizes, timings and tones are taken from the app code. The pop is your own pop-open file from the app's Sounds folder.
- Everything after this is the same as v2, just 4 s later. "Hearly" is still the HEAR-ly splice.
