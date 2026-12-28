# EasyCutter tests. Run after build.ps1:  powershell -ExecutionPolicy Bypass -File tests\test.ps1
# 1) Timeline, MiniSlider & timecode parser unit tests.
# 2) Real trims, volume, fade, waveform, audio-only, mute-video, silent-video, format conversion & Save As tests (needs ffmpeg on PATH).
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$exe = "$root\dist\EasyCutter.exe"
$fail = 0
function Check($name, $ok) { if ($ok) { Write-Output "PASS $name" } else { Write-Output "FAIL $name"; $script:fail++ } }

# ---- 0. Source UTF-8 hygiene (no double-encoded mojibake) ----
$srcRaw = [IO.File]::ReadAllText("$root\src\EasyCutter.cs", [Text.Encoding]::UTF8)
$docRaw = [IO.File]::ReadAllText("$root\docs\index.html", [Text.Encoding]::UTF8)
Check 'no UTF-8 mojibake in EasyCutter.cs' ($srcRaw -notmatch 'â€|â†|â–|Ã—|Â·')
Check 'no UTF-8 mojibake in docs/index.html' ($docRaw -notmatch 'â€|â†|â–|Ã—|Â·')

Add-Type -AssemblyName PresentationFramework
$asm = [Reflection.Assembly]::LoadFile($exe)
$bf = [Reflection.BindingFlags]'Instance,NonPublic,Public'
$sbf = [Reflection.BindingFlags]'Static,NonPublic,Public'

# ---- 1. Timeline (drag, zoom, pan, slide, snap) ----
$tl = [Activator]::CreateInstance($asm.GetType('EasyCutter.Timeline'))
$f = { param($n) $tl.GetType().GetField($n) }
& $f 'Duration' | ForEach-Object { $_.SetValue($tl, 10.0) }
& $f 'End' | ForEach-Object { $_.SetValue($tl, 10.0) }
$tl.Measure([Windows.Size]::new(524, 76)); $tl.Arrange([Windows.Rect]::new(0, 0, 524, 76))   # track = 500px for 10s => 50px/s, x = 12 + 50*t
$call = { param($m, $a)
    $types = @()
    if ($null -ne $a) { foreach ($x in $a) { $types += $x.GetType() } }
    $tl.GetType().GetMethod($m, $bf, $null, [Type[]]$types, $null).Invoke($tl, $a)
}
$get = { param($n) [double](& $f $n).GetValue($tl) }
$prop = { param($n) [double]$tl.GetType().GetProperty($n, $bf).GetValue($tl) }

& $call 'Press' @([double]12); & $call 'Move' @([double]112); & $call 'Release' $null
Check 'drag start handle to 2s' ([Math]::Abs((& $get 'Start') - 2) -lt 0.001)
& $call 'Press' @([double]512); & $call 'Move' @([double]312); & $call 'Release' $null
Check 'drag end handle to 6s' ([Math]::Abs((& $get 'End') - 6) -lt 0.001)
& $call 'Press' @([double]212); & $call 'Release' $null
Check 'click track seeks to 4s, keeps handles' ([Math]::Abs((& $get 'Pos') - 4) -lt 0.001 -and (& $get 'Start') -eq 2 -and (& $get 'End') -eq 6)

# Slide selection window (Alt+drag inside [2s, 6s] by +100px = +2s -> [4s, 8s])
& $call 'Press' @([double]212, [double]38, [bool]$true); & $call 'Move' @([double]312, [bool]$false); & $call 'Release' $null
Check 'slide selection window to 4s-8s' ([Math]::Abs((& $get 'Start') - 4) -lt 0.001 -and [Math]::Abs((& $get 'End') - 8) -lt 0.001)

# Snap-to-playhead: set Pos=5.0, drag Start handle near x=262 (within 5px -> x=265) with snap=$true
& $f 'Pos' | ForEach-Object { $_.SetValue($tl, 5.0) }
& $call 'Press' @([double]212); & $call 'Move' @([double]265, [bool]$true); & $call 'Release' $null
Check 'start handle snaps to playhead at 5s' ([Math]::Abs((& $get 'Start') - 5.0) -lt 0.001)

# Clamping limits
& $call 'Press' @([double]262); & $call 'Move' @([double]900); & $call 'Release' $null
Check 'start handle cannot pass end' ((& $get 'Start') -lt (& $get 'End'))
& $call 'Press' @([double]412); & $call 'Move' @([double]-50); & $call 'Release' $null
Check 'end handle stays after start' ((& $get 'End') -gt (& $get 'Start'))

# Zoom, pan & natural scrollbar drag
& $call 'ZoomAt' @([double]2.0, [double]262)   # center at t=5s -> ViewSpan=5s, ViewStart=2.5s
Check 'zoom 2x centers around cursor' ([Math]::Abs((& $prop 'Zoom') - 2.0) -lt 0.001 -and [Math]::Abs((& $prop 'ViewStart') - 2.5) -lt 0.01)
& $call 'PanBySeconds' @([double]1.0)
Check 'pan shifts viewStart by +1s' ([Math]::Abs((& $prop 'ViewStart') - 3.5) -lt 0.01)
# Drag bottom scrollbar right by +50px (= +1s of 10s duration) -> ViewStart should increase naturally to 4.5s
& $call 'Press' @([double]200, [double]78, [bool]$false); & $call 'Move' @([double]250, [bool]$false); & $call 'Release' $null
Check 'scrollbar drags in natural direction' ((& $prop 'ViewStart') -gt 4.0)
& $call 'ResetZoom' $null
Check 'reset zoom restores 1x' ([Math]::Abs((& $prop 'Zoom') - 1.0) -lt 0.001 -and [Math]::Abs((& $prop 'ViewStart')) -lt 0.001)

# Right-click quick snap moves closer handle
& $f 'Start' | ForEach-Object { $_.SetValue($tl, 4.0) }
& $f 'End' | ForEach-Object { $_.SetValue($tl, 8.0) }
& $call 'RightSnap' @([double]112)
Check 'right-click track snaps closer Start handle to 2s' ([Math]::Abs((& $get 'Start') - 2.0) -lt 0.001 -and [Math]::Abs((& $get 'End') - 8.0) -lt 0.001)
& $call 'RightSnap' @([double]462)
Check 'right-click track snaps closer End handle to 9s' ([Math]::Abs((& $get 'End') - 9.0) -lt 0.001 -and [Math]::Abs((& $get 'Start') - 2.0) -lt 0.001)

# Split markers: smart midpoint bisect, drag split marker, slide selection moves splits, remove & clear
$sp1 = [double](& $call 'AddSplit' @([double]0.0))  # outside [2..9] -> bisects to 5.5s
Check 'AddSplit outside range bisects to midpoint 5.5s' ([Math]::Abs($sp1 - 5.5) -lt 0.001)
$sp2 = [double](& $call 'AddSplit' @([double]3.5))
$segs = & $call 'GetSegments' $null
Check 'two split markers create 3 segments' ($segs.Count -eq 3 -and [Math]::Abs($sp2 - 3.5) -lt 0.001)
# Drag split marker at 3.5s (x=187) to 4.0s (x=212)
& $call 'Press' @([double]187); & $call 'Move' @([double]212); & $call 'Release' $null
$splitsList = $tl.GetType().GetField('Splits').GetValue($tl)
Check 'drag split marker moves cleanly to 4.0s' ([Math]::Abs($splitsList[0] - 4.0) -lt 0.01)
# Slide [2..9] right by +0.5s (+25px) -> splits slide together to [4.5s, 6.0s]
& $call 'Press' @([double]362, [double]40, [bool]$true); & $call 'Move' @([double]387, [bool]$false); & $call 'Release' $null
Check 'sliding selection moves split markers together' ([Math]::Abs($splitsList[0] - 4.5) -lt 0.01 -and [Math]::Abs($splitsList[1] - 6.0) -lt 0.01)
& $call 'RemoveSplitAt' @([int]0)
Check 'RemoveSplitAt leaves 1 split (2 segments)' ($splitsList.Count -eq 1 -and (& $call 'GetSegments' $null).Count -eq 2)
& $call 'ClearSplits' $null
Check 'ClearSplits empties markers' ($splitsList.Count -eq 0)

# ---- 1b. CropOverlay (aspect presets + drag move + clamping) ----
$co = [Activator]::CreateInstance($asm.GetType('EasyCutter.CropOverlay'))
$co.GetType().GetField('VideoW').SetValue($co, 640)
$co.GetType().GetField('VideoH').SetValue($co, 360)
$co.Measure([Windows.Size]::new(640, 360)); $co.Arrange([Windows.Rect]::new(0, 0, 640, 360))
$co.GetType().GetMethod('ApplyAspect', $bf).Invoke($co, @([double]1.0))
$outArgs = [object[]]@([int]0, [int]0)
$co.GetType().GetMethod('GetOutputPixels', $bf).Invoke($co, $outArgs)
Check ("CropOverlay 1:1 on 640x360 -> {0}x{1}" -f $outArgs[0], $outArgs[1]) ($outArgs[0] -eq 360 -and $outArgs[1] -eq 360)
$co.GetType().GetMethod('Press', $bf).Invoke($co, @([double]320, [double]180))
$co.GetType().GetMethod('Move', $bf).Invoke($co, @([double]900, [double]180))
$co.GetType().GetMethod('Release', $bf).Invoke($co, $null)
$cxVal = [double]$co.GetType().GetField('CropX').GetValue($co)
$cwVal = [double]$co.GetType().GetField('CropW').GetValue($co)
Check 'CropOverlay drag clamps cleanly inside frame' ([Math]::Abs(($cxVal + $cwVal) - 1.0) -lt 0.001)

# ---- 2. MiniSlider (snap, bounds, DragEnded) ----
$sl = [Activator]::CreateInstance($asm.GetType('EasyCutter.MiniSlider'), @([double]114))
$sl.GetType().GetField('Min').SetValue($sl, 0.0)
$sl.GetType().GetField('Max').SetValue($sl, 2.0)
$sl.GetType().GetField('SnapValue').SetValue($sl, 1.0)
$sl.GetType().GetField('SnapThreshold').SetValue($sl, 0.08)
$script:slEnded = 0
$sl.add_DragEnded([Action]{ $script:slEnded++ })
$sl.Measure([Windows.Size]::new(114, 26)); $sl.Arrange([Windows.Rect]::new(0, 0, 114, 26)) # track = 100px => x = 7 + 50*v
$sl.GetType().GetMethod('Press', $bf).Invoke($sl, @([double]59)) # raw v = 1.04 -> snaps to 1.0
$sl.GetType().GetMethod('Release', $bf).Invoke($sl, $null)
Check 'MiniSlider snaps to 1.0' ([Math]::Abs([double]$sl.GetType().GetField('Value').GetValue($sl) - 1.0) -lt 0.001)
Check 'MiniSlider fires DragEnded on release' ($script:slEnded -eq 1)
$sl.GetType().GetMethod('Press', $bf).Invoke($sl, @([double]999))
$sl.GetType().GetMethod('Release', $bf).Invoke($sl, $null)
Check 'MiniSlider clamps at Max (2.0)' ([Math]::Abs([double]$sl.GetType().GetField('Value').GetValue($sl) - 2.0) -lt 0.001)

# ---- 3. Timecode parser ----
$appType = $asm.GetType('EasyCutter.App')
$tryParse = $appType.GetMethod('TryParseTime', $sbf)
function ParseT($s) {
    $args = @([string]$s, [double]0)
    $ok = $tryParse.Invoke($null, $args)
    return ,@($ok, [double]$args[1])
}
$r1 = ParseT '45.5'; Check 'parse seconds 45.5' ($r1[0] -and [Math]::Abs($r1[1] - 45.5) -lt 0.001)
$r2 = ParseT '1:23.5'; Check 'parse mm:ss.cc 1:23.5' ($r2[0] -and [Math]::Abs($r2[1] - 83.5) -lt 0.001)
$r3 = ParseT '1:02:03.25'; Check 'parse hh:mm:ss.cc' ($r3[0] -and [Math]::Abs($r3[1] - 3723.25) -lt 0.001)
$r4 = ParseT '12.5s'; Check 'parse trailing s' ($r4[0] -and [Math]::Abs($r4[1] - 12.5) -lt 0.001)
$r5 = ParseT 'bad'; Check 'reject invalid time' (-not $r5[0])
$r6 = ParseT '1:02,5'; Check 'parse comma decimal 1:02,5' ($r6[0] -and [Math]::Abs($r6[1] - 62.5) -lt 0.001)

# ---- 4. Real trims, volume, fades, waveform, modes ----
if (-not (Get-Command ffmpeg -ErrorAction SilentlyContinue)) { Write-Output "SKIP trims (ffmpeg not on PATH)"; exit $fail }
$tmp = Join-Path $env:TEMP "easycutter-test"
if (Test-Path $tmp) { Remove-Item $tmp -Recurse -Force }
New-Item -ItemType Directory $tmp | Out-Null

function GetAudioMetrics($path) {
    $pcm = Join-Path $tmp 'check.raw'
    if (Test-Path $pcm) { Remove-Item $pcm -Force }
    $p = Start-Process ffmpeg -ArgumentList "-v error -y -i `"$path`" -map 0:a -f s16le -ac 1 -ar 8000 `"$pcm`"" -NoNewWindow -Wait -PassThru
    if ($p.ExitCode -ne 0 -or -not (Test-Path $pcm)) { return @{ Dur = 0; Rms = 0; HeadRms = 0; MidRms = 0; HasAudio = $false } }
    $bytes = [IO.File]::ReadAllBytes($pcm)
    $n = [int]($bytes.Length / 2)
    if ($n -le 0) { return @{ Dur = 0; Rms = 0; HeadRms = 0; MidRms = 0; HasAudio = $false } }
    $sum = 0.0; $headSum = 0.0; $headN = [Math]::Min($n, 1200) # first 0.15s
    $midStart = [int]($n * 0.35); $midEnd = [int]($n * 0.65); $midSum = 0.0; $midN = [Math]::Max(1, $midEnd - $midStart)
    for ($i = 0; $i -lt $n; $i++) {
        $s = [BitConverter]::ToInt16($bytes, $i * 2) / 32768.0
        $sq = $s * $s
        $sum += $sq
        if ($i -lt $headN) { $headSum += $sq }
        if ($i -ge $midStart -and $i -lt $midEnd) { $midSum += $sq }
    }
    return @{ Dur = $n / 8000.0; Rms = [Math]::Sqrt($sum / $n); HeadRms = [Math]::Sqrt($headSum / [Math]::Max(1, $headN)); MidRms = [Math]::Sqrt($midSum / $midN); HasAudio = $true }
}

$mk = @{
    'a.mp3'      = '-f lavfi -i sine=frequency=440:duration=10 -af volume=0.5 -c:a libmp3lame'
    'quiet.mp3'  = '-f lavfi -i sine=frequency=440:duration=6 -af volume=0.08 -c:a libmp3lame'
    'quiet.wav'  = '-f lavfi -i sine=frequency=440:duration=6 -af volume=0.08'
    'a.wav'      = '-f lavfi -i sine=frequency=440:duration=10 -af volume=0.5'
    'a.m4a'      = '-f lavfi -i sine=frequency=440:duration=10 -af volume=0.5 -c:a aac'
    'a.ogg'      = '-f lavfi -i sine=frequency=440:duration=10 -af volume=0.5 -c:a libvorbis'
    'v.mp4'      = '-f lavfi -i testsrc=duration=10:size=640x360:rate=30 -f lavfi -i sine=duration=10 -af volume=0.5 -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest'
    'v.mkv'      = '-f lavfi -i testsrc=duration=10:size=640x360:rate=30 -f lavfi -i sine=duration=10 -af volume=0.5 -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest'
    'silent.mp4' = '-f lavfi -i testsrc=duration=6:size=320x240:rate=25 -c:v libx264 -pix_fmt yuv420p -an'
    'a24.wav'    = '-f lavfi -i sine=frequency=440:duration=10 -af volume=0.5 -ac 2 -c:a pcm_s24le'
}
foreach ($k in $mk.Keys) {
    $p = Start-Process ffmpeg -ArgumentList ("-loglevel error -y " + $mk[$k] + " `"$tmp\$k`"") -NoNewWindow -Wait -PassThru
    if ($p.ExitCode -ne 0) { Check "make $k" $false }
}

# Waveform extraction tests (native WAV + ffmpeg MP3)
$wfType = $asm.GetType('EasyCutter.Waveform')
$wfExt = $wfType.GetMethod('Extract', $sbf)
$wavPeaks = $wfExt.Invoke($null, @("$tmp\a.wav", [Threading.CancellationToken]::None))
Check 'waveform native WAV extracts 240 bins' ($wavPeaks -ne $null -and $wavPeaks.Length -eq 240 -and $wavPeaks[100] -gt 0.5)
$mp3Peaks = $wfExt.Invoke($null, @("$tmp\a.mp3", [Threading.CancellationToken]::None))
Check 'waveform ffmpeg MP3 extracts 240 bins' ($mp3Peaks -ne $null -and $mp3Peaks.Length -eq 240 -and $mp3Peaks[100] -gt 0.5)
# 24-bit stereo (blockAlign 6): a steady sine must give a flat waveform; misaligned reads give noise.
$p24 = $wfType.GetMethod('ExtractWav', $sbf).Invoke($null, @("$tmp\a24.wav", [Threading.CancellationToken]::None))
$minP = 1.0; foreach ($v in $p24[5..234]) { if ($v -lt $minP) { $minP = $v } }
Check ("waveform 24-bit stereo WAV is flat (min {0:0.00})" -f $minP) ($p24 -ne $null -and $minP -gt 0.9)

# Auto-trim silence bounds detection
$findBounds = $wfType.GetMethod('FindTrimBounds', $sbf)
[single[]]$synth = New-Object 'single[]' 100
for ($i = 20; $i -lt 70; $i++) { $synth[$i] = 0.8 }
$bArgs = [object[]]@($synth, [double]10.0, [double]0.0, [double]0.0)
$bOk = $findBounds.Invoke($null, $bArgs)
Check ("auto-trim silence finds 2s-7s ({0:0.00}s-{1:0.00}s)" -f $bArgs[2], $bArgs[3]) ($bOk -and $bArgs[2] -gt 1.7 -and $bArgs[2] -lt 2.1 -and $bArgs[3] -gt 6.9 -and $bArgs[3] -lt 7.3)
[single[]]$allSilent = New-Object 'single[]' 100
$sArgs = [object[]]@($allSilent, [double]10.0, [double]0.0, [double]0.0)
Check 'auto-trim returns false on all-silent waveform' (-not $findBounds.Invoke($null, $sArgs))

# Pure C# native WAV trim with volume + fade
$trimmerType = $asm.GetType('EasyCutter.Trimmer')
$optObj = [Activator]::CreateInstance($asm.GetType('EasyCutter.TrimOptions'))
$optObj.GetType().GetField('Volume').SetValue($optObj, 0.5)
$optObj.GetType().GetField('Fade').SetValue($optObj, 0.6)
$optObj.GetType().GetField('CustomOut').SetValue($optObj, "$tmp\native_wav.wav")
$nativeOut = $trimmerType.GetMethod('TrimWavNative', $sbf).Invoke($null, @("$tmp\a.wav", 1.0, 4.0, $optObj, $null, [Threading.CancellationToken]::None)).GetAwaiter().GetResult()
Check ('native WAV header is 44 bytes') ((Get-Item $nativeOut).Length -eq 44 + 3 * 44100 * 2)
$natM = GetAudioMetrics $nativeOut
$origWavM = GetAudioMetrics "$tmp\a.wav"
Check ("native WAV trim+vol+fade -> {0:0.00}s" -f $natM.Dur) ([Math]::Abs($natM.Dur - 3) -lt 0.05 -and $natM.MidRms -lt $origWavM.Rms * 0.65 -and $natM.HeadRms -lt $natM.MidRms * 0.4)

# Standard trims across formats
foreach ($k in @('a.mp3', 'a.wav', 'a.m4a', 'a.ogg', 'v.mp4', 'v.mkv')) {
    $out = (& $exe --trim "$tmp\$k" 1 4 | Select-Object -Last 1)
    $m = if ($out -and (Test-Path $out)) { GetAudioMetrics $out } else { @{ Dur = 0 } }
    Check ("trim $k 1s-4s -> {0:0.00}s" -f $m.Dur) ([Math]::Abs($m.Dur - 3) -lt 0.12)
}

# Volume tests (quiet 0.25x, boost 1.8x, mute 0x)
$origMp3M = GetAudioMetrics "$tmp\a.mp3"
$vQuiet = (& $exe --trim "$tmp\a.mp3" 1 4 --vol 0.25 --out "$tmp\vol_quiet.mp3" | Select-Object -Last 1)
$mQ = GetAudioMetrics $vQuiet
Check ("vol 25% RMS {0:0.000} vs {1:0.000}" -f $mQ.Rms, $origMp3M.Rms) ([Math]::Abs($mQ.Dur - 3) -lt 0.12 -and $mQ.Rms -lt $origMp3M.Rms * 0.35 -and $mQ.Rms -gt $origMp3M.Rms * 0.15)

$vBoost = (& $exe --trim "$tmp\a.mp3" 1 4 --vol 1.8 --out "$tmp\vol_boost.mp3" | Select-Object -Last 1)
$mB = GetAudioMetrics $vBoost
Check ("vol 180% RMS {0:0.000} vs {1:0.000}" -f $mB.Rms, $origMp3M.Rms) ([Math]::Abs($mB.Dur - 3) -lt 0.12 -and $mB.Rms -gt $origMp3M.Rms * 1.5)

$vMute = (& $exe --trim "$tmp\a.mp3" 1 4 --vol 0 --out "$tmp\vol_mute.mp3" | Select-Object -Last 1)
$mM = GetAudioMetrics $vMute
Check ("vol 0% mute RMS {0:0.0000}" -f $mM.Rms) ([Math]::Abs($mM.Dur - 3) -lt 0.12 -and $mM.Rms -lt 0.005)

# Fade test + long fade clamped on short clip
$vFade = (& $exe --trim "$tmp\a.mp3" 1 4 --fade 0.8 --out "$tmp\fade.mp3" | Select-Object -Last 1)
$mF = GetAudioMetrics $vFade
Check ("fade 0.8s head {0:0.000} < mid {1:0.000}" -f $mF.HeadRms, $mF.MidRms) ([Math]::Abs($mF.Dur - 3) -lt 0.12 -and $mF.HeadRms -lt $mF.MidRms * 0.35)

$vLongFade = (& $exe --trim "$tmp\v.mp4" 1 3 --fade 5 --out "$tmp\longfade.mp4" | Select-Object -Last 1)
$mLF = GetAudioMetrics $vLongFade
Check ("fade 5s clamped on 2s video -> {0:0.00}s" -f $mLF.Dur) ([Math]::Abs($mLF.Dur - 2) -lt 0.15)

# Audio-only extract from video
$vAud = (& $exe --trim "$tmp\v.mp4" 1 4 --audio-only | Select-Object -Last 1)
$mA = if ($vAud -and (Test-Path $vAud)) { GetAudioMetrics $vAud } else { @{ Dur = 0 } }
Check ("video --audio-only -> $([IO.Path]::GetExtension($vAud)) {0:0.00}s" -f $mA.Dur) ($vAud -and $vAud.EndsWith('.mp3') -and [Math]::Abs($mA.Dur - 3) -lt 0.15)

# Mute video (--no-audio)
$vNoA = (& $exe --trim "$tmp\v.mp4" 1 4 --no-audio | Select-Object -Last 1)
$mNA = if ($vNoA -and (Test-Path $vNoA)) { GetAudioMetrics $vNoA } else { @{ HasAudio = $true } }
Check 'video --no-audio strips audio stream' ($vNoA -and (Test-Path $vNoA) -and (Get-Item $vNoA).Length -gt 5000 -and (-not $mNA.HasAudio))

# Silent video with --fade and --vol must succeed without crashing on missing audio
$vSil = (& $exe --trim "$tmp\silent.mp4" 1 3 --vol 1.5 --fade 0.5 --out "$tmp\silent_out.mp4" | Select-Object -Last 1)
Check 'silent video with --vol & --fade succeeds' ($vSil -and (Test-Path $vSil) -and (Get-Item $vSil).Length -gt 3000)

# Format conversion (mp3 -> wav)
$vFmt = (& $exe --trim "$tmp\a.mp3" 1 4 --format .wav | Select-Object -Last 1)
$mFmt = if ($vFmt -and (Test-Path $vFmt)) { GetAudioMetrics $vFmt } else { @{ Dur = 0 } }
Check ("convert mp3 -> wav {0:0.00}s" -f $mFmt.Dur) ($vFmt -and $vFmt.EndsWith('.wav') -and [Math]::Abs($mFmt.Dur - 3) -lt 0.15)

# Video to GIF export (with fade) + audio-to-GIF rejection
$vGif = (& $exe --trim "$tmp\v.mp4" 1 3 --format .gif --fade 0.5 | Select-Object -Last 1)
$gifOk = $false
if ($vGif -and (Test-Path $vGif) -and (Get-Item $vGif).Length -gt 2000) {
    $hdr = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($vGif)[0..5])
    $gifOk = $hdr -eq 'GIF89a'
}
Check 'video --format .gif with fade exports valid GIF89a' ($vGif -and $vGif.EndsWith('.gif') -and $gifOk)
$gifErr = Join-Path $tmp 'giferr.txt'
$gifBad = Start-Process $exe -ArgumentList "--trim `"$tmp\a.mp3`" 1 3 --format .gif" -NoNewWindow -Wait -PassThru -RedirectStandardError $gifErr
Check 'audio --format .gif reports video track needed' ($gifBad.ExitCode -ne 0 -and (Get-Content $gifErr -Raw) -match 'video track')

# Audio loudness normalize (--normalize via ffmpeg)
$qMp3M = GetAudioMetrics "$tmp\quiet.mp3"
$normMp3 = (& $exe --trim "$tmp\quiet.mp3" 0.5 4.5 --normalize --out "$tmp\norm.mp3" | Select-Object -Last 1)
$nMp3M = GetAudioMetrics $normMp3
Check ("--normalize boosts quiet mp3 RMS {0:0.000} > {1:0.000}" -f $nMp3M.Rms, $qMp3M.Rms) ([Math]::Abs($nMp3M.Dur - 4) -lt 0.15 -and $nMp3M.Rms -gt $qMp3M.Rms * 2.0)

# Video size limit (--max-mb)
$vCap = (& $exe --trim "$tmp\v.mp4" 0 5 --max-mb 0.5 --out "$tmp\capped.mp4" | Select-Object -Last 1)
$capBytes = if ($vCap -and (Test-Path $vCap)) { (Get-Item $vCap).Length } else { 0 }
Check ("video --max-mb 0.5 fits under cap ({0} KB)" -f [int]($capBytes / 1024)) ($capBytes -gt 5000 -and $capBytes -lt 600000)

# Video frame grab (--frame -> valid PNG) + rotated frame + audio rejection
$frOut = (& $exe --frame "$tmp\v.mp4" 1.5 --out "$tmp\grab.png" | Select-Object -Last 1)
$pngOk = $false
if ($frOut -and (Test-Path $frOut) -and (Get-Item $frOut).Length -gt 1000) {
    $b4 = [IO.File]::ReadAllBytes($frOut)[0..3]
    $pngOk = ($b4[0] -eq 0x89 -and $b4[1] -eq 0x50 -and $b4[2] -eq 0x4E -and $b4[3] -eq 0x47)
}
Check 'video --frame exports valid PNG' ($frOut -and $pngOk)
$frRot = (& $exe --frame "$tmp\v.mp4" 1.5 --rotate 90 --out "$tmp\grab90.png" | Select-Object -Last 1)
$rotPngOk = $false
if ($frRot -and (Test-Path $frRot)) {
    $pb = [IO.File]::ReadAllBytes($frRot)
    $pw = ([int]$pb[16] -shl 24) -bor ([int]$pb[17] -shl 16) -bor ([int]$pb[18] -shl 8) -bor [int]$pb[19]
    $ph = ([int]$pb[20] -shl 24) -bor ([int]$pb[21] -shl 16) -bor ([int]$pb[22] -shl 8) -bor [int]$pb[23]
    $rotPngOk = ($pw -eq 360 -and $ph -eq 640)
}
Check 'video --frame --rotate 90 swaps 640x360 -> 360x640' $rotPngOk
$frErr = Join-Path $tmp 'frerr.txt'
$frBad = Start-Process $exe -ArgumentList "--frame `"$tmp\a.mp3`" 1.0" -NoNewWindow -Wait -PassThru -RedirectStandardError $frErr
Check 'audio --frame reports no video track' ($frBad.ExitCode -ne 0 -and (Get-Content $frErr -Raw) -match 'no video track')

# Cut-out middle mode (--cut-out on audio, video, and full-range guard)
$coMp3 = (& $exe --trim "$tmp\a.mp3" 3 7 --cut-out --out "$tmp\cutout.mp3" | Select-Object -Last 1)
$mCoA = if ($coMp3 -and (Test-Path $coMp3)) { GetAudioMetrics $coMp3 } else { @{ Dur = 0 } }
Check ("--cut-out mp3 3s-7s of 10s -> {0:0.00}s" -f $mCoA.Dur) ([Math]::Abs($mCoA.Dur - 6) -lt 0.2)

$coVid = (& $exe --trim "$tmp\v.mp4" 3 7 --cut-out --out "$tmp\cutout.mp4" | Select-Object -Last 1)
$mCoV = if ($coVid -and (Test-Path $coVid)) { GetAudioMetrics $coVid } else { @{ Dur = 0 } }
Check ("--cut-out mp4 3s-7s of 10s -> {0:0.00}s" -f $mCoV.Dur) ($coVid -and (Get-Item $coVid).Length -gt 10000 -and [Math]::Abs($mCoV.Dur - 6) -lt 0.25)

$coErr = Join-Path $tmp 'coerr.txt'
$coBad = Start-Process $exe -ArgumentList "--trim `"$tmp\a.mp3`" 0 10 --cut-out" -NoNewWindow -Wait -PassThru -RedirectStandardError $coErr
Check '--cut-out full range reports nothing left to keep' ($coBad.ExitCode -ne 0 -and (Get-Content $coErr -Raw) -match 'Nothing left')

# Video rotate (--rotate 90 swaps 640x360 -> 360x640)
$rotVid = (& $exe --trim "$tmp\v.mp4" 1 3 --rotate 90 --out "$tmp\rot90.mp4" | Select-Object -Last 1)
$rotProbe = & $exe --frame "$rotVid" 0.5 --out "$tmp\rot90_check.png" | Select-Object -Last 1
$rotVidOk = $false
if ($rotProbe -and (Test-Path $rotProbe)) {
    $rb = [IO.File]::ReadAllBytes($rotProbe)
    $rw = ([int]$rb[16] -shl 24) -bor ([int]$rb[17] -shl 16) -bor ([int]$rb[18] -shl 8) -bor [int]$rb[19]
    $rh = ([int]$rb[20] -shl 24) -bor ([int]$rb[21] -shl 16) -bor ([int]$rb[22] -shl 8) -bor [int]$rb[23]
    $rotVidOk = ($rw -eq 360 -and $rh -eq 640)
}
Check 'video --rotate 90 produces 360x640 mp4' $rotVidOk

# Filmstrip extraction test (fast single-pass ffmpeg hstack -> 16x 160x90 = 2560x90 frozen BitmapImage)
$fsType = $asm.GetType('EasyCutter.Filmstrip')
$fsImg = $fsType.GetMethod('Extract', $sbf, $null, @([string], [double], [int], [Threading.CancellationToken]), $null).Invoke($null, @("$tmp\v.mp4", [double]10.0, [int]0, [Threading.CancellationToken]::None))
Check 'filmstrip extracts frozen 2560x90 (16x 160x90) video strip' ($fsImg -ne $null -and $fsImg.IsFrozen -and $fsImg.PixelWidth -eq 2560 -and $fsImg.PixelHeight -eq 90)
$fsFlip = $fsType.GetMethod('Extract', $sbf, $null, @([string], [double], [int], [bool], [Threading.CancellationToken]), $null).Invoke($null, @("$tmp\v.mp4", [double]10.0, [int]0, [bool]$true, [Threading.CancellationToken]::None))
Check 'filmstrip flipH extracts frozen 2560x90 strip' ($fsFlip -ne $null -and $fsFlip.IsFrozen -and $fsFlip.PixelWidth -eq 2560 -and $fsFlip.PixelHeight -eq 90)

function GetPngDims($path) {
    if (-not $path -or -not (Test-Path $path)) { return @(0, 0) }
    $b = [IO.File]::ReadAllBytes($path)
    if ($b.Length -lt 24) { return @(0, 0) }
    $w = ([int]$b[16] -shl 24) -bor ([int]$b[17] -shl 16) -bor ([int]$b[18] -shl 8) -bor ([int]$b[19])
    $h = ([int]$b[20] -shl 24) -bor ([int]$b[21] -shl 16) -bor ([int]$b[22] -shl 8) -bor ([int]$b[23])
    return @($w, $h)
}

# Video crop (--crop 0.25,0.25,0.5,0.5 on 640x360 -> 320x180)
$cropVid = (& $exe --trim "$tmp\v.mp4" 1 3 --crop 0.25,0.25,0.5,0.5 --out "$tmp\crop.mp4" | Select-Object -Last 1)
$cropProbe = & $exe --frame "$cropVid" 0.5 --out "$tmp\crop_check.png" | Select-Object -Last 1
$cd = GetPngDims $cropProbe
Check ("video --crop produces 320x180 mp4 ({0}x{1})" -f $cd[0], $cd[1]) ($cd[0] -eq 320 -and $cd[1] -eq 180)

# Rotate + Crop combo on frame (--rotate 90 -> 360x640, then crop top half -> 360x320)
$rcFrame = (& $exe --frame "$tmp\v.mp4" 1.0 --rotate 90 --crop 0,0,1,0.5 --out "$tmp\rc_frame.png" | Select-Object -Last 1)
$rcd = GetPngDims $rcFrame
Check ("frame --rotate 90 --crop -> 360x320 PNG ({0}x{1})" -f $rcd[0], $rcd[1]) ($rcd[0] -eq 360 -and $rcd[1] -eq 320)

# Cropped GIF export
$cropGif = (& $exe --trim "$tmp\v.mp4" 1 2.5 --crop 0.25,0,0.5,1 --format .gif --out "$tmp\crop.gif" | Select-Object -Last 1)
$cGifOk = $cropGif -and (Test-Path $cropGif) -and ([Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($cropGif)[0..5]) -eq 'GIF89a')
Check 'video --crop --format .gif exports valid GIF89a' $cGifOk

# Export speed tests (2x audio, 0.5x video, and cut-out + 2x combo)
$spFast = (& $exe --trim "$tmp\a.mp3" 1 5 --speed 2.0 --out "$tmp\speed2x.mp3" | Select-Object -Last 1)
$mSpF = if ($spFast -and (Test-Path $spFast)) { GetAudioMetrics $spFast } else { @{ Dur = 0 } }
Check ("--speed 2.0 mp3 4s -> {0:0.00}s" -f $mSpF.Dur) ([Math]::Abs($mSpF.Dur - 2.0) -lt 0.2)

$spSlow = (& $exe --trim "$tmp\v.mp4" 1 3 --speed 0.5 --out "$tmp\speed05x.mp4" | Select-Object -Last 1)
$mSpS = if ($spSlow -and (Test-Path $spSlow)) { GetAudioMetrics $spSlow } else { @{ Dur = 0 } }
Check ("--speed 0.5 mp4 2s -> {0:0.00}s" -f $mSpS.Dur) ([Math]::Abs($mSpS.Dur - 4.0) -lt 0.25)

$spCut = (& $exe --trim "$tmp\a.mp3" 3 7 --cut-out --speed 2.0 --out "$tmp\cut_speed2x.mp3" | Select-Object -Last 1)
$mSpC = if ($spCut -and (Test-Path $spCut)) { GetAudioMetrics $spCut } else { @{ Dur = 0 } }
Check ("--cut-out --speed 2.0 mp3 6s kept -> {0:0.00}s" -f $mSpC.Dur) ([Math]::Abs($mSpC.Dur - 3.0) -lt 0.25)

# Fast lossless stream copy (--fast on mp3, mp4, --no-audio, and incompatible-filter guard)
$fastMp3 = (& $exe --trim "$tmp\a.mp3" 1 5 --fast --out "$tmp\fast.mp3" | Select-Object -Last 1)
$mFastA = if ($fastMp3 -and (Test-Path $fastMp3)) { GetAudioMetrics $fastMp3 } else { @{ Dur = 0 } }
Check ("--fast stream copy mp3 -> {0:0.00}s" -f $mFastA.Dur) ([Math]::Abs($mFastA.Dur - 4.0) -lt 0.25)

$fastMp4 = (& $exe --trim "$tmp\v.mp4" 1 5 --fast --no-audio --out "$tmp\fast_mute.mp4" | Select-Object -Last 1)
$mFastV = if ($fastMp4 -and (Test-Path $fastMp4)) { GetAudioMetrics $fastMp4 } else { @{ HasAudio = $true } }
Check '--fast --no-audio mp4 stream-copies video without audio' ($fastMp4 -and (Test-Path $fastMp4) -and (Get-Item $fastMp4).Length -gt 5000 -and (-not $mFastV.HasAudio))

$fastErr = Join-Path $tmp 'fasterr.txt'
$fastBad = Start-Process $exe -ArgumentList "--trim `"$tmp\a.mp3`" 1 4 --fast --vol 1.5" -NoNewWindow -Wait -PassThru -RedirectStandardError $fastErr
Check '--fast rejects incompatible re-encode filter cleanly' ($fastBad.ExitCode -ne 0 -and (Get-Content $fastErr -Raw) -match 'cannot be combined')

# Horizontal video mirror (--flip-h on video and frame grab)
$flipVid = (& $exe --trim "$tmp\v.mp4" 1 3 --flip-h --out "$tmp\fliph.mp4" | Select-Object -Last 1)
$flipD = GetPngDims (& $exe --frame "$flipVid" 0.5 --out "$tmp\fliph_check.png" | Select-Object -Last 1)
Check ("video --flip-h produces 640x360 mp4 ({0}x{1})" -f $flipD[0], $flipD[1]) ($flipD[0] -eq 640 -and $flipD[1] -eq 360)

$frFlip = (& $exe --frame "$tmp\v.mp4" 1.0 --flip-h --out "$tmp\grab_flip.png" | Select-Object -Last 1)
$frOrig = (& $exe --frame "$tmp\v.mp4" 1.0 --out "$tmp\grab_orig.png" | Select-Object -Last 1)
$flipChanged = $false
if ($frFlip -and $frOrig -and (Test-Path $frFlip) -and (Test-Path $frOrig)) {
    $b1 = [IO.File]::ReadAllBytes($frOrig); $b2 = [IO.File]::ReadAllBytes($frFlip)
    $flipChanged = ($b1.Length -ne $b2.Length) -or ([Convert]::ToBase64String($b1) -ne [Convert]::ToBase64String($b2))
}
Check 'video --frame --flip-h mirrors frame pixels' $flipChanged

# CollectMediaFiles folder expansion & non-media filtering
$qDir = Join-Path $tmp 'queue-dir'
New-Item -ItemType Directory -Force $qDir | Out-Null
Copy-Item "$tmp\a.mp3" "$qDir\01.mp3"; Copy-Item "$tmp\v.mp4" "$qDir\02.mp4"
Set-Content "$qDir\notes.txt" 'ignore me'
$collectM = $appType.GetMethod('CollectMediaFiles', $sbf)
$qList = $collectM.Invoke($null, @(,[string[]]@($qDir)))
Check 'CollectMediaFiles expands folder to sorted media files only' ($qList.Count -eq 2 -and $qList[0].EndsWith('01.mp3') -and $qList[1].EndsWith('02.mp4'))

# Multi-clip split export (--split on mp3, --fast on mp4, and --cut-out conflict guard)
$splitLines = @(& $exe --trim "$tmp\a.mp3" 1 9 --split 3,6 --out "$tmp\split_out.mp3" | Where-Object { $_ -and -not $_.StartsWith('progress ') -and -not $_.StartsWith('part ') })
$spOk = $splitLines.Count -eq 3
if ($spOk) {
    $m1 = GetAudioMetrics $splitLines[0]; $m2 = GetAudioMetrics $splitLines[1]; $m3 = GetAudioMetrics $splitLines[2]
    $spOk = ([Math]::Abs($m1.Dur - 2.0) -lt 0.15) -and ([Math]::Abs($m2.Dur - 3.0) -lt 0.15) -and ([Math]::Abs($m3.Dur - 3.0) -lt 0.15)
}
Check 'split mp3 1-9s at 3,6s produces 3 exact parts (2s, 3s, 3s)' $spOk

$fastSplit = @(& $exe --trim "$tmp\v.mp4" 1 7 --split 4 --fast --out "$tmp\fsplit.mp4" | Where-Object { $_ -and -not $_.StartsWith('progress ') -and -not $_.StartsWith('part ') })
Check 'split --fast mp4 produces 2 lossless video parts' ($fastSplit.Count -eq 2 -and (Test-Path $fastSplit[0]) -and (Test-Path $fastSplit[1]) -and (Get-Item $fastSplit[0]).Length -gt 4000 -and (Get-Item $fastSplit[1]).Length -gt 4000)

$spCutErr = Join-Path $tmp 'spcut.txt'
$spCutBad = Start-Process $exe -ArgumentList "--trim `"$tmp\a.mp3`" 1 8 --split 4 --cut-out" -NoNewWindow -Wait -PassThru -RedirectStandardError $spCutErr
Check '--split rejects --cut-out combination cleanly' ($spCutBad.ExitCode -ne 0 -and (Get-Content $spCutErr -Raw) -match 'cannot be combined')

# Overwrite protection: --out equal to source must fail cleanly
$owProc = Start-Process $exe -ArgumentList "--trim `"$tmp\a.mp3`" 1 4 --out `"$tmp\a.mp3`"" -NoNewWindow -Wait -PassThru
Check 'refuses overwriting source file in place' ($owProc.ExitCode -ne 0)

# Audio-only on a video with no audio must say so (not a generic ffmpeg message)
$errFile = Join-Path $tmp 'err.txt'
$naProc = Start-Process $exe -ArgumentList "--trim `"$tmp\silent.mp4`" 1 3 --audio-only" -NoNewWindow -Wait -PassThru -RedirectStandardError $errFile
Check 'audio-only on silent video reports no audio track' ($naProc.ExitCode -ne 0 -and (Get-Content $errFile -Raw) -match 'no audio track')

# ---- 5. Without ffmpeg (Windows engine + native WAV only) ----
$savedPath = $env:PATH
$env:PATH = (($env:PATH -split ';') | Where-Object { $_ -and -not (Test-Path (Join-Path $_ 'ffmpeg.exe')) }) -join ';'
try {
    $nf = (& $exe --trim "$tmp\a.mp3" 1 4 --out "$tmp\noff_plain.mp3" | Select-Object -Last 1)
    $env:PATH = $savedPath; $mNf = if ($nf -and (Test-Path $nf)) { GetAudioMetrics $nf } else { @{ Dur = 0 } }; $env:PATH = (($savedPath -split ';') | Where-Object { $_ -and -not (Test-Path (Join-Path $_ 'ffmpeg.exe')) }) -join ';'
    Check ("no-ffmpeg: Windows trims mp3 -> {0:0.00}s" -f $mNf.Dur) ([Math]::Abs($mNf.Dur - 3) -lt 0.15)

    $nw = (& $exe --trim "$tmp\a.wav" 1 4 --vol 0.5 --fade 0.3 --out "$tmp\noff_fx.wav" | Select-Object -Last 1)
    Check 'no-ffmpeg: native WAV vol+fade works' ($nw -and (Test-Path $nw) -and (Get-Item $nw).Length -eq 44 + 3 * 44100 * 2)

    $qWavM = $null
    $env:PATH = $savedPath; $qWavM = GetAudioMetrics "$tmp\quiet.wav"; $env:PATH = (($savedPath -split ';') | Where-Object { $_ -and -not (Test-Path (Join-Path $_ 'ffmpeg.exe')) }) -join ';'
    $nwn = (& $exe --trim "$tmp\quiet.wav" 1 4 --normalize --out "$tmp\noff_norm.wav" | Select-Object -Last 1)
    $env:PATH = $savedPath; $mNwn = if ($nwn -and (Test-Path $nwn)) { GetAudioMetrics $nwn } else { @{ Rms = 0 } }; $env:PATH = (($savedPath -split ';') | Where-Object { $_ -and -not (Test-Path (Join-Path $_ 'ffmpeg.exe')) }) -join ';'
    Check ("no-ffmpeg: native WAV --normalize boosts RMS {0:0.000} > {1:0.000}" -f $mNwn.Rms, $qWavM.Rms) ($nwn -and $mNwn.Rms -gt $qWavM.Rms * 5.0)

    $nwc = (& $exe --trim "$tmp\a.wav" 3 7 --cut-out --out "$tmp\noff_cutout.wav" | Select-Object -Last 1)
    Check 'no-ffmpeg: native WAV --cut-out joins outer 6s cleanly' ($nwc -and (Test-Path $nwc) -and (Get-Item $nwc).Length -eq 44 + 6 * 44100 * 2)

    $nws = @(& $exe --trim "$tmp\a.wav" 1 7 --split 4 --vol 0.5 --out "$tmp\noff_split.wav" | Where-Object { $_ -and -not $_.StartsWith('progress ') -and -not $_.StartsWith('part ') })
    Check 'no-ffmpeg: native WAV --split --vol exports 2 exact 3s parts' ($nws.Count -eq 2 -and (Get-Item $nws[0]).Length -eq 44 + 3 * 44100 * 2 -and (Get-Item $nws[1]).Length -eq 44 + 3 * 44100 * 2)

    $fxErr = Join-Path $tmp 'fxerr.txt'
    $fxP = Start-Process $exe -ArgumentList "--trim `"$tmp\a.mp3`" 1 4 --vol 1.5" -NoNewWindow -Wait -PassThru -RedirectStandardError $fxErr
    Check 'no-ffmpeg: mp3 volume gives clear ffmpeg-needed error' ($fxP.ExitCode -ne 0 -and (Get-Content $fxErr -Raw) -match 'need ffmpeg')

    $crErr = Join-Path $tmp 'crerr.txt'
    $crP = Start-Process $exe -ArgumentList "--trim `"$tmp\v.mp4`" 1 4 --crop 0.1,0.1,0.8,0.8" -NoNewWindow -Wait -PassThru -RedirectStandardError $crErr
    Check 'no-ffmpeg: crop gives clear ffmpeg-needed error' ($crP.ExitCode -ne 0 -and (Get-Content $crErr -Raw) -match 'ffmpeg')

    $spErr = Join-Path $tmp 'sperr.txt'
    $spP = Start-Process $exe -ArgumentList "--trim `"$tmp\a.wav`" 1 4 --speed 1.5" -NoNewWindow -Wait -PassThru -RedirectStandardError $spErr
    Check 'no-ffmpeg: speed gives clear ffmpeg-needed error' ($spP.ExitCode -ne 0 -and (Get-Content $spErr -Raw) -match 'ffmpeg')

    $fcErr = Join-Path $tmp 'fcerr.txt'
    $fcP = Start-Process $exe -ArgumentList "--trim `"$tmp\a.mp3`" 1 4 --fast" -NoNewWindow -Wait -PassThru -RedirectStandardError $fcErr
    Check 'no-ffmpeg: --fast gives clear ffmpeg-needed error' ($fcP.ExitCode -ne 0 -and (Get-Content $fcErr -Raw) -match 'ffmpeg')

    $flErr = Join-Path $tmp 'flerr.txt'
    $flP = Start-Process $exe -ArgumentList "--trim `"$tmp\v.mp4`" 1 4 --flip-h" -NoNewWindow -Wait -PassThru -RedirectStandardError $flErr
    Check 'no-ffmpeg: --flip-h gives clear ffmpeg-needed error' ($flP.ExitCode -ne 0 -and (Get-Content $flErr -Raw) -match 'ffmpeg')

    $ao = (& $exe --trim "$tmp\v.mp4" 1 4 --audio-only | Select-Object -Last 1)
    $env:PATH = $savedPath; $mAo = if ($ao -and (Test-Path $ao)) { GetAudioMetrics $ao } else { @{ Dur = 0 } }
    Check ("no-ffmpeg: audio-only -> $([IO.Path]::GetExtension($ao)) {0:0.00}s" -f $mAo.Dur) ($ao -and $ao.EndsWith('.m4a') -and [Math]::Abs($mAo.Dur - 3) -lt 0.15)
}
finally { $env:PATH = $savedPath }

Remove-Item $tmp -Recurse -Force
if ($fail) { Write-Output "$fail failed"; exit 1 } else { Write-Output "all passed" }
