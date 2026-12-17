# Hearly interface sounds: sources and licences

Hearly ships two sound files, the pop and the click (below). Every other interface sound is synthesised at startup by
`windows/src/Hearly.App/HearlySounds.cs`, which is original code written for Hearly. No samples,
recordings or sound packs were copied, downloaded or adapted for those.

| Cue | When it plays | How it is made | Length | Peak |
|---|---|---|---|---|
| Pop (open) | The capsule appears (also on "Hey Hearly"), or the panel opens on hover | The pop file below | 200 ms | -14.9 dBFS |
| Pop (close) | The panel closes, or the capsule hides | The same pop, two semitones lower and 3 dB quieter | 230 ms | -17.9 dBFS |
| Click | A Hearly button, switch or sidebar item is clicked with the mouse (not the keyboard) | The click file below | 165 ms | -18 dBFS |
| ListenStart | Listening starts (hold Alt+X, double tap, or "Hey Hearly listen") | Upward pair, A5 then E6 | 220 ms | -24 dBFS |
| ListenStop | Listening stops | The same pair falling, E6 then A5 | 220 ms | -24 dBFS |
| Answer | An answer arrives after thinking or transcribing | Warm three-note chord, E5, C#6 and G#6, staggered by 30 ms | 550 ms | -24 dBFS |

Each tone is a sine with a little second harmonic, a 4 ms raised-cosine attack (no click) and an
exponential decay, with a 20 ms fade at the end. The sounds are rendered once into memory and
pre-loaded, so playing one needs no disk access.

The sounds can be turned off with **Settings > General > Interface sounds** or **Interface sounds**
in the tray menu. The choice is saved in `%AppData%\Hearly\settings.json` (`PlaySounds`).

## The pop

User-supplied: generated with ElevenLabs by RAjj (Hearly's owner) as a soft UI "pop" and given to the
project for Hearly's own use. The original MP3 (1.0 s, 44.1 kHz stereo) was trimmed to start on the pop,
cut to 200 ms with a 50 ms fade-out and saved as WAV in `windows/src/Hearly.App/Sounds/`:
`hearly-pop-open.wav` (-12 dBFS peak) and `hearly-pop-close.wav` (the same, two semitones lower, -15 dBFS).
Both are embedded in the app. Their playback volume is set in one place, `HearlySounds.PopGainDb`
(-2 dB, then 10% quieter at RAjj's request: about -2.9 dB).
Two pops never play within 250 ms of each other. Use of the generated sound is subject to the terms of
RAjj's ElevenLabs account.

## The click

User-supplied: a mouse click recording (press and release, 95 ms apart) given by RAjj for Hearly's own use
(original file `mouse_clic_just_one__#2`, 0.49 s, 48 kHz stereo). It was trimmed to start on the press, cut to
165 ms with a 30 ms fade-out and saved as `windows/src/Hearly.App/Sounds/hearly-click.wav` (-12 dBFS peak),
embedded in the app. Its playback volume is set in one place, `ClickSounds.ClickGainDb` (-6 dB, so -18 dBFS).
Clicks can overlap each other. A pop due within 150 ms after a click is skipped, so a button that also opens or
closes the panel is heard as one click. Turn it off with **Settings > General > Click sounds** or **Click sounds**
in the tray menu (`PlayClickSounds` in settings.json), separately from Interface sounds.

Licence for the synthesised sounds: the same as the rest of Hearly's own code.
