param(
    [Parameter(Mandatory)][string]$TextFile,
    [Parameter(Mandatory)][string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Speech
$lines = Get-Content -LiteralPath $TextFile -Raw -Encoding UTF8 | ConvertFrom-Json
$voice = [System.Speech.Synthesis.SpeechSynthesizer]::new()
try {
    $voice.Rate = 2
    $format = [System.Speech.AudioFormat.SpeechAudioFormatInfo]::new(22050, [System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen, [System.Speech.AudioFormat.AudioChannel]::Mono)
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $voice.SetOutputToWaveFile((Join-Path $OutputDirectory "$i.wav"), $format)
        $voice.Speak($lines[$i])
        $voice.SetOutputToNull()
    }
} finally {
    $voice.Dispose()
}
