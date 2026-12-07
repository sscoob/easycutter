# EasyCutter tests. Run after build.ps1:  powershell -ExecutionPolicy Bypass -File tests\test.ps1
# 1) Timeline pointer logic (drag handles, click to seek, limits).
# 2) Real trims of generated media (needs ffmpeg/ffprobe on PATH to make the samples and check results).
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$exe = "$root\dist\EasyCutter.exe"
$fail = 0
function Check($name, $ok) { if ($ok) { Write-Output "PASS $name" } else { Write-Output "FAIL $name"; $script:fail++ } }

# ---- 1. Timeline ----
Add-Type -AssemblyName PresentationFramework
$asm = [Reflection.Assembly]::LoadFile($exe)
$tl = [Activator]::CreateInstance($asm.GetType('EasyCutter.Timeline'))
$f = { param($n) $tl.GetType().GetField($n) }
& $f 'Duration' | ForEach-Object { $_.SetValue($tl, 10.0) }
& $f 'End' | ForEach-Object { $_.SetValue($tl, 10.0) }
$tl.Measure([Windows.Size]::new(524, 56)); $tl.Arrange([Windows.Rect]::new(0, 0, 524, 56))   # track = 500px for 10s => 50px/s, x = 12 + 50*t
$bf = [Reflection.BindingFlags]'Instance,NonPublic,Public'
$call = { param($m, $a) $tl.GetType().GetMethod($m, $bf).Invoke($tl, $a) }
$get = { param($n) [double](& $f $n).GetValue($tl) }
& $call 'Press' @([double]12); & $call 'Move' @([double]112); & $call 'Release' $null
Check 'drag start handle to 2s' ([Math]::Abs((& $get 'Start') - 2) -lt 0.001)
& $call 'Press' @([double]512); & $call 'Move' @([double]312); & $call 'Release' $null
Check 'drag end handle to 6s' ([Math]::Abs((& $get 'End') - 6) -lt 0.001)
& $call 'Press' @([double]212); & $call 'Release' $null
Check 'click track seeks to 4s, keeps handles' ([Math]::Abs((& $get 'Pos') - 4) -lt 0.001 -and (& $get 'Start') -eq 2 -and (& $get 'End') -eq 6)
& $call 'Press' @([double]112); & $call 'Move' @([double]900); & $call 'Release' $null
Check 'start handle cannot pass end' ((& $get 'Start') -lt (& $get 'End'))
& $call 'Press' @([double]312); & $call 'Move' @([double]-50); & $call 'Release' $null
Check 'end handle stays after start' ((& $get 'End') -gt (& $get 'Start'))

# ---- 2. Real trims ----
if (-not (Get-Command ffmpeg -ErrorAction SilentlyContinue)) { Write-Output "SKIP trims (ffmpeg not on PATH)"; exit $fail }
$tmp = Join-Path $env:TEMP "easycutter-test"
if (Test-Path $tmp) { Remove-Item $tmp -Recurse -Force }
New-Item -ItemType Directory $tmp | Out-Null
$mk = @{
    'a.mp3' = '-f lavfi -i sine=frequency=440:duration=10 -c:a libmp3lame'
    'a.wav' = '-f lavfi -i sine=frequency=440:duration=10'
    'a.m4a' = '-f lavfi -i sine=frequency=440:duration=10 -c:a aac'
    'a.ogg' = '-f lavfi -i sine=frequency=440:duration=10 -c:a libvorbis'
    'v.mp4' = '-f lavfi -i testsrc=duration=10:size=640x360:rate=30 -f lavfi -i sine=duration=10 -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest'
    'v.mkv' = '-f lavfi -i testsrc=duration=10:size=640x360:rate=30 -f lavfi -i sine=duration=10 -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest'
}
foreach ($k in $mk.Keys) {
    $p = Start-Process ffmpeg -ArgumentList ("-loglevel error -y " + $mk[$k] + " `"$tmp\$k`"") -NoNewWindow -Wait -PassThru
    if ($p.ExitCode -ne 0) { Check "make $k" $false }
}
foreach ($k in $mk.Keys) {
    $out = (& $exe --trim "$tmp\$k" 1 4 | Select-Object -Last 1)
    # Decode and count samples: header durations can be estimates.
    $dur = 0
    if ($out -and (Test-Path $out)) {
        $pcm = Join-Path $tmp 'check.raw'
        Start-Process ffmpeg -ArgumentList "-v error -y -i `"$out`" -map 0:a -f s16le -ac 1 -ar 8000 `"$pcm`"" -NoNewWindow -Wait
        $dur = (Get-Item $pcm).Length / 2 / 8000
    }
    Check ("trim $k 1s-4s -> {0:0.00}s" -f $dur) ([Math]::Abs($dur - 3) -lt 0.1)
}
Remove-Item $tmp -Recurse -Force
if ($fail) { Write-Output "$fail failed"; exit 1 } else { Write-Output "all passed" }
