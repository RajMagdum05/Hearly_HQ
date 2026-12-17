# Silero VAD results (2026-12-11 12:59)
CPU: 12 logical cores; ONNX Runtime CPU, 1 intra-op thread; model 1221 KB

## threshold 0.30, neg 0.15, minSilence 300 ms, minSpeech 200 ms, pads 0
| file | category | lang | speech s | recall | prec | FA s | segs det/miss | false spans | onset lat ms (mean/max) | end lat ms | spans |
|---|---|---|---|---|---|---|---|---|---|---|---|
| silence_digital.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| silence_roomtone.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| silence_noise_-40dB.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| music_instrumental_7.wav | music | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| music_instrumental_11.wav | music | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| speech_tts_en_0.wav | speech | en | 3.4 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 224/224 | 362 | 1 |
| speech_tts_en_1.wav | speech | en | 3.2 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 224/224 | 362 | 1 |
| speech_tts_en_4.wav | speech | en | 3.5 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 234/234 | 400 | 1 |
| speech_real_reference.wav | speech | unknown | 15.8 | 100.0% | 100.0% | 0.00 | 7/0 | 0 | 229/246 | 398 | 7 |
| speech_real_target.wav | speech | unknown | 18.3 | 100.0% | 100.0% | 0.00 | 5/3 | 0 | 224/234 | 1981 | 5 |
| speech_real_interferer.wav | speech | unknown | 18.7 | 86.5% | 100.0% | 0.00 | 5/1 | 0 | 391/748 | 331 | 7 |
| pauses_300ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 229/276 | 380 | 4 |
| pauses_600ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 235/276 | 378 | 4 |
| pauses_1500ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 237/276 | 372 | 4 |
| speech_long_continuous.wav | long | en | 43.9 | 100.0% | 100.0% | 0.00 | 12/0 | 0 | 236/276 | 365 | 12 |
| speech_over_music_snr10dB.wav | speech_over_music | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 247/300 | 390 | 4 |
| speech_over_music_snr5dB.wav | speech_over_music | en | 14.5 | 100.0% | 98.6% | 0.19 | 4/0 | 0 | 247/300 | 486 | 4 |
| speech_over_music_snr0dB.wav | speech_over_music | en | 14.5 | 100.0% | 95.7% | 0.58 | 4/0 | 1 | 247/300 | 494 | 5 |
| speech_over_music_snr-5dB.wav | speech_over_music | en | 14.5 | 100.0% | 92.4% | 1.06 | 4/0 | 2 | 255/332 | 518 | 6 |

Overall recall 98.8%; false-alarm 1.8 s in speech files; non-speech false alarm 0.00 s of 120 s (0.00%).
Per-32ms-window cost: p50 0.175 ms, p95 0.477 ms, max 15.82 ms. CPU time 3.0 s for 438 s audio = RTF 0.0067 (~0.67% of one core at real time).

## threshold 0.30, neg 0.15, minSilence 500 ms, minSpeech 200 ms, pads 0
| file | category | lang | speech s | recall | prec | FA s | segs det/miss | false spans | onset lat ms (mean/max) | end lat ms | spans |
|---|---|---|---|---|---|---|---|---|---|---|---|
| silence_digital.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| silence_roomtone.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| silence_noise_-40dB.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| music_instrumental_7.wav | music | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| music_instrumental_11.wav | music | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| speech_tts_en_0.wav | speech | en | 3.4 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 224/224 | 554 | 1 |
| speech_tts_en_1.wav | speech | en | 3.2 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 224/224 | 554 | 1 |
| speech_tts_en_4.wav | speech | en | 3.5 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 234/234 | 592 | 1 |
| speech_real_reference.wav | speech | unknown | 17.2 | 100.0% | 99.1% | 0.14 | 3/1 | 0 | 232/246 | 1129 | 3 |
| speech_real_target.wav | speech | unknown | 20.9 | 97.6% | 100.0% | 0.00 | 1/0 | 0 | 234/234 | 582 | 2 |
| speech_real_interferer.wav | speech | unknown | 19.0 | 85.7% | 100.0% | 0.00 | 4/1 | 0 | 396/748 | 523 | 6 |
| pauses_300ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 229/276 | 572 | 4 |
| pauses_600ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 235/276 | 570 | 4 |
| pauses_1500ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 237/276 | 564 | 4 |
| speech_long_continuous.wav | long | en | 43.9 | 100.0% | 100.0% | 0.00 | 12/0 | 0 | 236/276 | 557 | 12 |
| speech_over_music_snr10dB.wav | speech_over_music | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 247/300 | 582 | 4 |
| speech_over_music_snr5dB.wav | speech_over_music | en | 14.5 | 100.0% | 98.6% | 0.19 | 4/0 | 0 | 247/300 | 678 | 4 |
| speech_over_music_snr0dB.wav | speech_over_music | en | 14.5 | 100.0% | 95.7% | 0.58 | 4/0 | 1 | 247/300 | 686 | 5 |
| speech_over_music_snr-5dB.wav | speech_over_music | en | 14.5 | 100.0% | 84.0% | 2.46 | 3/1 | 1 | 284/332 | 2406 | 4 |

Overall recall 98.5%; false-alarm 3.4 s in speech files; non-speech false alarm 0.00 s of 120 s (0.00%).
Per-32ms-window cost: p50 0.237 ms, p95 0.728 ms, max 4.54 ms. CPU time 4.1 s for 438 s audio = RTF 0.0093 (~0.93% of one core at real time).

## threshold 0.40, neg 0.25, minSilence 300 ms, minSpeech 200 ms, pads 0
| file | category | lang | speech s | recall | prec | FA s | segs det/miss | false spans | onset lat ms (mean/max) | end lat ms | spans |
|---|---|---|---|---|---|---|---|---|---|---|---|
| silence_digital.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| silence_roomtone.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| silence_noise_-40dB.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| music_instrumental_7.wav | music | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| music_instrumental_11.wav | music | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| speech_tts_en_0.wav | speech | en | 3.4 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 256/256 | 362 | 1 |
| speech_tts_en_1.wav | speech | en | 3.2 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 224/224 | 362 | 1 |
| speech_tts_en_4.wav | speech | en | 3.5 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 234/234 | 400 | 1 |
| speech_real_reference.wav | speech | unknown | 15.8 | 100.0% | 100.0% | 0.00 | 7/0 | 0 | 234/246 | 389 | 7 |
| speech_real_target.wav | speech | unknown | 18.3 | 100.0% | 100.0% | 0.00 | 6/2 | 0 | 224/234 | 981 | 6 |
| speech_real_interferer.wav | speech | unknown | 18.7 | 86.3% | 100.0% | 0.00 | 5/1 | 0 | 391/748 | 320 | 7 |
| pauses_300ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 229/276 | 372 | 4 |
| pauses_600ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 235/276 | 378 | 4 |
| pauses_1500ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 237/276 | 372 | 4 |
| speech_long_continuous.wav | long | en | 43.9 | 100.0% | 100.0% | 0.00 | 12/0 | 0 | 236/276 | 360 | 12 |
| speech_over_music_snr10dB.wav | speech_over_music | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 247/300 | 374 | 4 |
| speech_over_music_snr5dB.wav | speech_over_music | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 247/300 | 374 | 4 |
| speech_over_music_snr0dB.wav | speech_over_music | en | 14.5 | 100.0% | 98.8% | 0.16 | 4/0 | 0 | 247/300 | 454 | 4 |
| speech_over_music_snr-5dB.wav | speech_over_music | en | 14.5 | 100.0% | 95.7% | 0.58 | 4/0 | 1 | 287/364 | 486 | 5 |

Overall recall 98.8%; false-alarm 0.7 s in speech files; non-speech false alarm 0.00 s of 120 s (0.00%).
Per-32ms-window cost: p50 0.275 ms, p95 0.848 ms, max 5.90 ms. CPU time 4.4 s for 438 s audio = RTF 0.0100 (~1.00% of one core at real time).

## threshold 0.40, neg 0.25, minSilence 500 ms, minSpeech 200 ms, pads 0
| file | category | lang | speech s | recall | prec | FA s | segs det/miss | false spans | onset lat ms (mean/max) | end lat ms | spans |
|---|---|---|---|---|---|---|---|---|---|---|---|
| silence_digital.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| silence_roomtone.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| silence_noise_-40dB.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| music_instrumental_7.wav | music | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| music_instrumental_11.wav | music | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| speech_tts_en_0.wav | speech | en | 3.4 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 256/256 | 554 | 1 |
| speech_tts_en_1.wav | speech | en | 3.2 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 224/224 | 554 | 1 |
| speech_tts_en_4.wav | speech | en | 3.5 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 234/234 | 592 | 1 |
| speech_real_reference.wav | speech | unknown | 17.2 | 100.0% | 99.1% | 0.14 | 3/1 | 0 | 243/246 | 1113 | 3 |
| speech_real_target.wav | speech | unknown | 20.9 | 97.6% | 100.0% | 0.00 | 1/0 | 0 | 234/234 | 550 | 2 |
| speech_real_interferer.wav | speech | unknown | 19.0 | 85.6% | 100.0% | 0.00 | 4/1 | 0 | 396/748 | 512 | 6 |
| pauses_300ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 229/276 | 564 | 4 |
| pauses_600ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 235/276 | 570 | 4 |
| pauses_1500ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 237/276 | 564 | 4 |
| speech_long_continuous.wav | long | en | 43.9 | 100.0% | 100.0% | 0.00 | 12/0 | 0 | 236/276 | 552 | 12 |
| speech_over_music_snr10dB.wav | speech_over_music | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 247/300 | 566 | 4 |
| speech_over_music_snr5dB.wav | speech_over_music | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 247/300 | 566 | 4 |
| speech_over_music_snr0dB.wav | speech_over_music | en | 14.5 | 100.0% | 98.8% | 0.16 | 4/0 | 0 | 247/300 | 646 | 4 |
| speech_over_music_snr-5dB.wav | speech_over_music | en | 14.5 | 100.0% | 95.7% | 0.58 | 4/0 | 1 | 287/364 | 678 | 5 |

Overall recall 98.5%; false-alarm 0.9 s in speech files; non-speech false alarm 0.00 s of 120 s (0.00%).
Per-32ms-window cost: p50 0.284 ms, p95 0.741 ms, max 2.54 ms. CPU time 4.4 s for 438 s audio = RTF 0.0100 (~1.00% of one core at real time).

## threshold 0.50, neg 0.35, minSilence 300 ms, minSpeech 200 ms, pads 0
| file | category | lang | speech s | recall | prec | FA s | segs det/miss | false spans | onset lat ms (mean/max) | end lat ms | spans |
|---|---|---|---|---|---|---|---|---|---|---|---|
| silence_digital.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| silence_roomtone.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| silence_noise_-40dB.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| music_instrumental_7.wav | music | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| music_instrumental_11.wav | music | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| speech_tts_en_0.wav | speech | en | 3.4 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 256/256 | 362 | 1 |
| speech_tts_en_1.wav | speech | en | 3.2 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 224/224 | 362 | 1 |
| speech_tts_en_4.wav | speech | en | 3.5 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 234/234 | 400 | 1 |
| speech_real_reference.wav | speech | unknown | 15.8 | 100.0% | 100.0% | 0.00 | 7/0 | 0 | 234/246 | 384 | 7 |
| speech_real_target.wav | speech | unknown | 18.3 | 97.5% | 100.0% | 0.00 | 7/1 | 0 | 506/2164 | 809 | 7 |
| speech_real_interferer.wav | speech | unknown | 18.7 | 86.1% | 100.0% | 0.00 | 5/1 | 0 | 391/748 | 320 | 7 |
| pauses_300ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 229/276 | 364 | 4 |
| pauses_600ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 243/276 | 370 | 4 |
| pauses_1500ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 237/276 | 364 | 4 |
| speech_long_continuous.wav | long | en | 43.9 | 100.0% | 100.0% | 0.00 | 12/0 | 0 | 239/276 | 357 | 12 |
| speech_over_music_snr10dB.wav | speech_over_music | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 247/300 | 366 | 4 |
| speech_over_music_snr5dB.wav | speech_over_music | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 247/300 | 358 | 4 |
| speech_over_music_snr0dB.wav | speech_over_music | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 263/300 | 366 | 4 |
| speech_over_music_snr-5dB.wav | speech_over_music | en | 14.5 | 100.0% | 96.2% | 0.51 | 4/0 | 1 | 287/364 | 454 | 5 |

Overall recall 98.5%; false-alarm 0.5 s in speech files; non-speech false alarm 0.00 s of 120 s (0.00%).
Per-32ms-window cost: p50 0.284 ms, p95 0.752 ms, max 8.14 ms. CPU time 4.4 s for 438 s audio = RTF 0.0101 (~1.01% of one core at real time).

## threshold 0.50, neg 0.35, minSilence 500 ms, minSpeech 200 ms, pads 0
| file | category | lang | speech s | recall | prec | FA s | segs det/miss | false spans | onset lat ms (mean/max) | end lat ms | spans |
|---|---|---|---|---|---|---|---|---|---|---|---|
| silence_digital.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| silence_roomtone.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| silence_noise_-40dB.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| music_instrumental_7.wav | music | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| music_instrumental_11.wav | music | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| speech_tts_en_0.wav | speech | en | 3.4 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 256/256 | 554 | 1 |
| speech_tts_en_1.wav | speech | en | 3.2 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 224/224 | 554 | 1 |
| speech_tts_en_4.wav | speech | en | 3.5 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 234/234 | 592 | 1 |
| speech_real_reference.wav | speech | unknown | 17.2 | 100.0% | 99.1% | 0.14 | 3/1 | 0 | 243/246 | 1113 | 3 |
| speech_real_target.wav | speech | unknown | 20.9 | 97.6% | 100.0% | 0.00 | 1/0 | 0 | 234/234 | 550 | 2 |
| speech_real_interferer.wav | speech | unknown | 19.0 | 85.4% | 100.0% | 0.00 | 4/1 | 0 | 396/748 | 512 | 6 |
| pauses_300ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 229/276 | 556 | 4 |
| pauses_600ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 243/276 | 562 | 4 |
| pauses_1500ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 237/276 | 556 | 4 |
| speech_long_continuous.wav | long | en | 43.9 | 100.0% | 100.0% | 0.00 | 12/0 | 0 | 239/276 | 549 | 12 |
| speech_over_music_snr10dB.wav | speech_over_music | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 247/300 | 558 | 4 |
| speech_over_music_snr5dB.wav | speech_over_music | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 247/300 | 550 | 4 |
| speech_over_music_snr0dB.wav | speech_over_music | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 263/300 | 558 | 4 |
| speech_over_music_snr-5dB.wav | speech_over_music | en | 14.5 | 100.0% | 96.2% | 0.51 | 4/0 | 1 | 287/364 | 646 | 5 |

Overall recall 98.5%; false-alarm 0.7 s in speech files; non-speech false alarm 0.00 s of 120 s (0.00%).
Per-32ms-window cost: p50 0.274 ms, p95 0.750 ms, max 10.56 ms. CPU time 4.3 s for 438 s audio = RTF 0.0099 (~0.99% of one core at real time).

## threshold 0.60, neg 0.45, minSilence 300 ms, minSpeech 200 ms, pads 0
| file | category | lang | speech s | recall | prec | FA s | segs det/miss | false spans | onset lat ms (mean/max) | end lat ms | spans |
|---|---|---|---|---|---|---|---|---|---|---|---|
| silence_digital.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| silence_roomtone.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| silence_noise_-40dB.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| music_instrumental_7.wav | music | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| music_instrumental_11.wav | music | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| speech_tts_en_0.wav | speech | en | 3.4 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 256/256 | 362 | 1 |
| speech_tts_en_1.wav | speech | en | 3.2 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 224/224 | 362 | 1 |
| speech_tts_en_4.wav | speech | en | 3.5 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 234/234 | 368 | 1 |
| speech_real_reference.wav | speech | unknown | 15.8 | 100.0% | 100.0% | 0.00 | 7/0 | 0 | 234/246 | 371 | 7 |
| speech_real_target.wav | speech | unknown | 18.3 | 97.3% | 100.0% | 0.00 | 7/1 | 0 | 506/2164 | 793 | 7 |
| speech_real_interferer.wav | speech | unknown | 18.7 | 85.9% | 100.0% | 0.00 | 5/1 | 0 | 391/748 | 299 | 7 |
| pauses_300ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 229/276 | 356 | 4 |
| pauses_600ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 243/276 | 370 | 4 |
| pauses_1500ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 237/276 | 364 | 4 |
| speech_long_continuous.wav | long | en | 43.9 | 100.0% | 100.0% | 0.00 | 12/0 | 0 | 244/294 | 352 | 12 |
| speech_over_music_snr10dB.wav | speech_over_music | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 247/300 | 358 | 4 |
| speech_over_music_snr5dB.wav | speech_over_music | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 247/300 | 358 | 4 |
| speech_over_music_snr0dB.wav | speech_over_music | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 271/300 | 350 | 4 |
| speech_over_music_snr-5dB.wav | speech_over_music | en | 14.5 | 100.0% | 98.9% | 0.15 | 4/0 | 0 | 287/364 | 430 | 4 |

Overall recall 98.5%; false-alarm 0.2 s in speech files; non-speech false alarm 0.00 s of 120 s (0.00%).
Per-32ms-window cost: p50 0.254 ms, p95 0.712 ms, max 2.39 ms. CPU time 4.0 s for 438 s audio = RTF 0.0091 (~0.91% of one core at real time).

## threshold 0.60, neg 0.45, minSilence 500 ms, minSpeech 200 ms, pads 0
| file | category | lang | speech s | recall | prec | FA s | segs det/miss | false spans | onset lat ms (mean/max) | end lat ms | spans |
|---|---|---|---|---|---|---|---|---|---|---|---|
| silence_digital.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| silence_roomtone.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| silence_noise_-40dB.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| music_instrumental_7.wav | music | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| music_instrumental_11.wav | music | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| speech_tts_en_0.wav | speech | en | 3.4 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 256/256 | 554 | 1 |
| speech_tts_en_1.wav | speech | en | 3.2 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 224/224 | 554 | 1 |
| speech_tts_en_4.wav | speech | en | 3.5 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 234/234 | 560 | 1 |
| speech_real_reference.wav | speech | unknown | 17.2 | 100.0% | 99.1% | 0.14 | 3/1 | 0 | 243/246 | 1105 | 3 |
| speech_real_target.wav | speech | unknown | 20.9 | 97.4% | 100.0% | 0.00 | 1/0 | 0 | 234/234 | 550 | 2 |
| speech_real_interferer.wav | speech | unknown | 19.0 | 85.2% | 100.0% | 0.00 | 4/1 | 0 | 396/748 | 491 | 6 |
| pauses_300ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 229/276 | 548 | 4 |
| pauses_600ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 243/276 | 562 | 4 |
| pauses_1500ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 237/276 | 556 | 4 |
| speech_long_continuous.wav | long | en | 43.9 | 100.0% | 100.0% | 0.00 | 12/0 | 0 | 244/294 | 544 | 12 |
| speech_over_music_snr10dB.wav | speech_over_music | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 247/300 | 550 | 4 |
| speech_over_music_snr5dB.wav | speech_over_music | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 247/300 | 550 | 4 |
| speech_over_music_snr0dB.wav | speech_over_music | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 271/300 | 542 | 4 |
| speech_over_music_snr-5dB.wav | speech_over_music | en | 14.5 | 100.0% | 98.9% | 0.15 | 4/0 | 0 | 287/364 | 622 | 4 |

Overall recall 98.4%; false-alarm 0.3 s in speech files; non-speech false alarm 0.00 s of 120 s (0.00%).
Per-32ms-window cost: p50 0.294 ms, p95 0.795 ms, max 2.27 ms. CPU time 4.4 s for 438 s audio = RTF 0.0100 (~1.00% of one core at real time).

## threshold 0.70, neg 0.55, minSilence 300 ms, minSpeech 200 ms, pads 0
| file | category | lang | speech s | recall | prec | FA s | segs det/miss | false spans | onset lat ms (mean/max) | end lat ms | spans |
|---|---|---|---|---|---|---|---|---|---|---|---|
| silence_digital.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| silence_roomtone.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| silence_noise_-40dB.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| music_instrumental_7.wav | music | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| music_instrumental_11.wav | music | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| speech_tts_en_0.wav | speech | en | 3.4 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 256/256 | 362 | 1 |
| speech_tts_en_1.wav | speech | en | 3.2 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 224/224 | 362 | 1 |
| speech_tts_en_4.wav | speech | en | 3.5 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 234/234 | 368 | 1 |
| speech_real_reference.wav | speech | unknown | 15.8 | 100.0% | 100.0% | 0.00 | 7/0 | 0 | 234/246 | 371 | 7 |
| speech_real_target.wav | speech | unknown | 18.3 | 97.3% | 100.0% | 0.00 | 7/1 | 0 | 506/2164 | 741 | 7 |
| speech_real_interferer.wav | speech | unknown | 18.7 | 85.7% | 100.0% | 0.00 | 5/1 | 0 | 391/748 | 299 | 7 |
| pauses_300ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 237/276 | 356 | 4 |
| pauses_600ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 243/276 | 354 | 4 |
| pauses_1500ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 237/276 | 356 | 4 |
| speech_long_continuous.wav | long | en | 43.9 | 100.0% | 100.0% | 0.00 | 12/0 | 0 | 247/294 | 349 | 12 |
| speech_over_music_snr10dB.wav | speech_over_music | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 247/300 | 358 | 4 |
| speech_over_music_snr5dB.wav | speech_over_music | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 263/300 | 342 | 4 |
| speech_over_music_snr0dB.wav | speech_over_music | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 271/300 | 342 | 4 |
| speech_over_music_snr-5dB.wav | speech_over_music | en | 14.5 | 97.3% | 100.0% | 0.00 | 4/0 | 0 | 303/364 | 350 | 5 |

Overall recall 98.3%; false-alarm 0.0 s in speech files; non-speech false alarm 0.00 s of 120 s (0.00%).
Per-32ms-window cost: p50 0.235 ms, p95 0.695 ms, max 2.67 ms. CPU time 3.9 s for 438 s audio = RTF 0.0090 (~0.90% of one core at real time).

## threshold 0.70, neg 0.55, minSilence 500 ms, minSpeech 200 ms, pads 0
| file | category | lang | speech s | recall | prec | FA s | segs det/miss | false spans | onset lat ms (mean/max) | end lat ms | spans |
|---|---|---|---|---|---|---|---|---|---|---|---|
| silence_digital.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| silence_roomtone.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| silence_noise_-40dB.wav | silence | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| music_instrumental_7.wav | music | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| music_instrumental_11.wav | music | en | 0.0 | n/a | n/a | 0.00 | 0/0 | 0 | NaN/NaN | NaN | 0 |
| speech_tts_en_0.wav | speech | en | 3.4 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 256/256 | 554 | 1 |
| speech_tts_en_1.wav | speech | en | 3.2 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 224/224 | 554 | 1 |
| speech_tts_en_4.wav | speech | en | 3.5 | 100.0% | 100.0% | 0.00 | 1/0 | 0 | 234/234 | 560 | 1 |
| speech_real_reference.wav | speech | unknown | 17.2 | 100.0% | 99.1% | 0.14 | 3/1 | 0 | 243/246 | 1105 | 3 |
| speech_real_target.wav | speech | unknown | 20.9 | 94.7% | 100.0% | 0.00 | 1/0 | 0 | 234/234 | 550 | 3 |
| speech_real_interferer.wav | speech | unknown | 19.0 | 82.3% | 100.0% | 0.00 | 4/1 | 0 | 396/748 | 491 | 7 |
| pauses_300ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 237/276 | 548 | 4 |
| pauses_600ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 243/276 | 546 | 4 |
| pauses_1500ms.wav | pauses | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 237/276 | 548 | 4 |
| speech_long_continuous.wav | long | en | 43.9 | 100.0% | 100.0% | 0.00 | 12/0 | 0 | 247/294 | 541 | 12 |
| speech_over_music_snr10dB.wav | speech_over_music | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 247/300 | 550 | 4 |
| speech_over_music_snr5dB.wav | speech_over_music | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 263/300 | 534 | 4 |
| speech_over_music_snr0dB.wav | speech_over_music | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 271/300 | 534 | 4 |
| speech_over_music_snr-5dB.wav | speech_over_music | en | 14.5 | 100.0% | 100.0% | 0.00 | 4/0 | 0 | 303/364 | 542 | 4 |

Overall recall 97.9%; false-alarm 0.1 s in speech files; non-speech false alarm 0.00 s of 120 s (0.00%).
Per-32ms-window cost: p50 0.241 ms, p95 0.748 ms, max 17.99 ms. CPU time 3.8 s for 438 s audio = RTF 0.0087 (~0.87% of one core at real time).

Peak working set 78 MB, managed heap 3.2 MB (whole harness incl. fixtures).
