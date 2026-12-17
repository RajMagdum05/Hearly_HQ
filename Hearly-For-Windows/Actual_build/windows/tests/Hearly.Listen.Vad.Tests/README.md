# Hearly.Listen.Vad.Tests

Repeatable harness for the Silero VAD component (`src/Hearly.Listen/Vad`). All audio stays local.

    python tools/make_fixtures.py fixtures "R:/New Hearly/Recordings/Audio"   # rebuild fixtures (SAPI + synthetic music + repo WAVs)
    dotnet build -c Release
    dotnet bin/Release/net10.0-windows/Hearly.Listen.Vad.Tests.dll --checks   # 14 behaviour checks, exit 1 on failure
    dotnet bin/Release/net10.0-windows/Hearly.Listen.Vad.Tests.dll --eval --out results/eval_default.md
    dotnet bin/Release/net10.0-windows/Hearly.Listen.Vad.Tests.dll --sweep --out results/sweep.md
    dotnet bin/Release/net10.0-windows/Hearly.Listen.Vad.Tests.dll --media <file.mp4> [minutes]   # unlabeled real recording
    dotnet bin/Release/net10.0-windows/Hearly.Listen.Vad.Tests.dll --probs in.wav out.csv && python tools/parity.py <model> in.wav out.csv

Extra speech (Hindi `hi_*.wav`, Marathi `mr_*.wav`, Hinglish `hinglish_*.wav`, any rate, mono or stereo) can be dropped into
`fixtures/speech_extra/` and `make_fixtures.py` will compose and label them automatically.

Ground truth is a proxy: an independent energy labeller run on the clean clip, so "recall"/"false alarm" measure agreement
with energy-based speech regions, not human labels. Frames within 200 ms of a label boundary are excluded from scoring.
