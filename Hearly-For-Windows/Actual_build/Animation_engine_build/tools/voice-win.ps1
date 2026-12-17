# Windows voice (System.Speech): speaks each line to a WAV and records when each word starts.
# usage: powershell -File tools/voice-win.ps1 <lines.json> <outdir>
#   lines.json: [{ "id": "...", "text": "..." }]
#   writes <outdir>/<id>.wav and <outdir>/<id>.json { dur, words: [[word, seconds], ...] }
param([string]$In, [string]$Out)
$ErrorActionPreference = 'Stop'
# C: is full: compile and write temp files on R:
$tmp = Join-Path (Split-Path $PSScriptRoot -Parent) '.tmp\pstmp'
New-Item -ItemType Directory -Force $tmp | Out-Null
$env:TMP = $tmp; $env:TEMP = $tmp
New-Item -ItemType Directory -Force $Out | Out-Null
Add-Type -AssemblyName System.Speech
Add-Type -ReferencedAssemblies System.Speech -TypeDefinition @"
using System; using System.Collections.Generic; using System.Speech.Synthesis; using System.Speech.AudioFormat;
public static class WinVoice {
  public static List<object[]> Speak(SpeechSynthesizer s, string text, string wav) {
    var marks = new List<object[]>();
    EventHandler<SpeakProgressEventArgs> h = (o, e) => marks.Add(new object[] { e.Text, e.AudioPosition.TotalSeconds, e.CharacterPosition });
    s.SpeakProgress += h;
    s.SetOutputToWaveFile(wav, new SpeechAudioFormatInfo(16000, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
    s.Speak(text);
    s.SetOutputToNull();
    s.SpeakProgress -= h;
    return marks;
  }
}
"@
$s = New-Object System.Speech.Synthesis.SpeechSynthesizer
$v = $s.GetInstalledVoices() | Where-Object { $_.Enabled -and $_.VoiceInfo.Culture.Name -like 'en-*' } | Select-Object -First 1
if ($v) { $s.SelectVoice($v.VoiceInfo.Name) }
$s.Rate = 5
$lines = Get-Content -Raw -Encoding UTF8 $In | ConvertFrom-Json
foreach ($l in $lines) {
  $wav = Join-Path $Out ($l.id + '.wav')
  $sw = [Diagnostics.Stopwatch]::StartNew()
  $marks = [WinVoice]::Speak($s, $l.text, $wav)
  $ms = $sw.ElapsedMilliseconds
  $bytes = (Get-Item $wav).Length
  $fmt = $s.Voice
  # 16-bit mono 22050 Hz is the System.Speech default for wave files: read the header to be sure
  $fs = [IO.File]::OpenRead($wav); $br = New-Object IO.BinaryReader($fs); $fs.Seek(28, 'Begin') | Out-Null; $byteRate = $br.ReadInt32(); $fs.Close()
  $dur = ($bytes - 44) / $byteRate
  $words = @($marks | ForEach-Object { , @($_[0], [math]::Round($_[1], 3)) })
  [pscustomobject]@{ dur = [math]::Round($dur, 3); words = $words; voice = $s.Voice.Name; ms = $ms } | ConvertTo-Json -Depth 5 -Compress | Set-Content -Encoding UTF8 (Join-Path $Out ($l.id + '.json'))
}
