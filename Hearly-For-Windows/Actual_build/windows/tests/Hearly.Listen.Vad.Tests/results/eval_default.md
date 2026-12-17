# Silero VAD results (2026-12-11 13:09)
CPU: 12 logical cores; ONNX Runtime CPU, 1 intra-op thread; model 1221 KB

## threshold 0.50, neg 0.35, minSilence 400 ms, minSpeech 200 ms, pads 0
| file | category | lang | speech s | recall | prec | FA s | segs det/miss | false spans | onset lat ms (mean/max) | end lat ms | spans |
|---|---|---|---|---|---|---|---|---|---|---|---|
| silence_digital.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| silence_roomtone.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| silence_noise_-40dB.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| music_instrumental_7.wav | music | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| music_instrumental_11.wav | music | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| speech_tts_en_0.wav | speech | en | 3.4 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 256/256 | 458 | 1 |
| speech_tts_en_1.wav | speech | en | 3.2 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 224/224 | 458 | 1 |
| speech_tts_en_4.wav | speech | en | 3.5 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 234/234 | 496 | 1 |
| speech_real_reference.wav | speech | unknown | 15.8 | 100.0% | 99.9% | 0.01 | 7/0 | 0 | 203/246 | 855 | 6 |
| speech_real_target.wav | speech | unknown | 20.0 | 97.3% | 99.7% | 0.06 | 3/0 | 0 | 153/234 | 1370 | 3 |
| speech_real_interferer.wav | speech | unknown | 19.0 | 82.6% | 100.0% | 0.00 | 5/0 | 0 | 317/748 | 416 | 7 |
| pauses_300ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 229/276 | 460 | 4 |
| pauses_600ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 243/276 | 466 | 4 |
| pauses_1500ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 237/276 | 460 | 4 |
| speech_long_continuous.wav | long | en | 43.9 | 100.0% | 100.0% | 0.00 | 12/0 | 0 | 239/276 | 453 | 12 |
| speech_over_music_snr10dB.wav | speech_over_music | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 247/300 | 462 | 4 |
| speech_over_music_snr5dB.wav | speech_over_music | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 247/300 | 454 | 4 |
| speech_over_music_snr0dB.wav | speech_over_music | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 263/300 | 462 | 4 |
| speech_over_music_snr-5dB.wav | speech_over_music | en | 14.5 | 100.0% | 96.2% | 0.51 | 4/0 | 1 | 287/364 | 550 | 5 |
| speech_extra_hi_1.wav | speech | hi | 4.1 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 242/242 | 474 | 1 |
| speech_extra_hi_2.wav | speech | hi | 6.3 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 218/218 | 468 | 1 |
| speech_extra_hinglish_1.wav | speech | hinglish | 7.5 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 242/242 | 484 | 1 |
| speech_extra_hinglish_2.wav | speech | hinglish | 6.5 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 228/228 | 468 | 1 |
| speech_extra_mr_1.wav | speech | mr | 4.8 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 248/248 | 472 | 1 |
| speech_extra_mr_2.wav | speech | mr | 5.1 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 238/238 | 474 | 1 |

Overall recall 98.4%; false-alarm 0.6 s in speech files; non-speech false alarm 0.00 s of 120 s (0.00%).
Per-32ms-window cost: p50 0.224 ms, p95 0.572 ms, max 14.15 ms. CPU time 4.1 s for 491 s audio = RTF 0.0083 (~0.83% of one core at real time).

Peak working set 76 MB, managed heap 7.3 MB (whole harness incl. fixtures).
