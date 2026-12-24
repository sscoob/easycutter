<p align="center"><img src="docs/icon.png" width="96" alt=""></p>

<h1 align="center">EasyCutter</h1>

<p align="center"><b>Right-click any audio or video file → Trim File. Done.</b><br>
A 138 KB Windows tool. No installer, no ads, no account, nothing else to download.</p>

<p align="center"><a href="https://github.com/sscoob/easycutter/releases/latest/download/EasyCutter.exe"><b>⬇ Download EasyCutter.exe</b></a> · <a href="https://sscoob.github.io/easycutter/">Website</a></p>

![EasyCutter](docs/screenshot.png)

## How to use

1. Download `EasyCutter.exe` and double-click it once. That adds **Trim File** to your right-click menu (just for your user, no admin needed).
2. Right-click any audio or video file → **Trim File**.
3. Drag the yellow handles and press **Save trim**. Need **Cut out middle (`X`)**, **Rotate video (`V`)**, export volume, fades, **Norm**, **Discord 10 MB fit**, **Auto-trim silence**, GIF export, or format conversion? Click **Options** (`E`). Press `G` on any video to save the current frame as PNG. Your original file is never touched.

> Windows 11 with the new menu: Trim File is under **Show more options** (or Shift + right-click).

## What's inside

- **Calm single-bar layout + structured 2-row Options drawer (`E`)** — opens with just Play, clickable timestamps, listening volume, **Options ▾**, and **Save trim**. Active options light up as `Options (N)` with a summary tooltip.
- **Zero-allocation cached timeline** — cached waveform, selection clip, fade curves, and ruler labels (zero per-frame allocations on playback), throttled video scrubbing, mouse-wheel **zoom (up to 40×)**, `Shift+Wheel` & natural scrollbar pan, **double-click handle snap**, and **Auto-trim silence (`T`)**.
- **Listening & export volume + Normalize + live fade preview** — separate listening volume, **Export vol (0% Mute → 200% Boost)**, 1-click **Norm** loudness leveling (also works on pure WAV without `ffmpeg`), and fades (`0.5s–3s`) that preview live during playback.
- **Cut out middle (`X`) & Rotate video (`V`)** — flip to **Cut out** mode to remove the middle `[start..end]` and join the outer parts seamlessly (skips the cut during preview, works on pure `.wav` without `ffmpeg` too), or press `V` / **Rot** on videos to rotate `90° / 180° / 270°` live (applied to video export and PNG frame grabs).
- **1-click output modes & Discord size cap** — videos: `Original`, `Audio only`, `Mute video`, **`→ GIF`**, plus **`≤10 MB` / `≤25 MB` (`D`)** automatic bitrate fit and **`Frame` (`G`)** instant PNG frame capture (works even without `ffmpeg`). Audio: `Original`, `MP3`, `WAV`, `M4A`.
- **In-place timestamp editing** — click any timestamp to edit right in place (accepts commas like `1:02,5`), or right-click Start/End to snap to the playhead.
- **Instant sharing & comfort** — smooth yellow progress bar, smart output size estimate, **Save as…**, cancelable exports (closing mid-save still finishes), **Copy file (`Ctrl+C`)** OR **drag the saved status straight into Discord / Explorer**, and a clean drop-zone Home window with recent files.

### Keys

| Key | Does |
| --- | --- |
| Space / Click stage | Play / pause the selection (double-click to maximize) |
| I / O (or `[` / `]`) | Set start / end at the playhead |
| ← → / `,` `.` | Nudge 0.1 s (`Shift` = 1 s) · step 1 frame |
| `0` – `9` | Jump to 0% – 90% of file |
| ↑ ↓ / M | Listening volume / Mute |
| E / F / L | Toggle Options drawer / Cycle fade / Toggle loop |
| X / T / N / D | Cut out middle / Auto-trim silence / Normalize audio / Fit 10 or 25 MB |
| V / G | Rotate video 90° clockwise / Save current video frame PNG |
| P / Shift+P | Preview from start / preview last 2 s before end |
| Home / End | Jump to start / end handle |
| Wheel / Shift+Wheel | Zoom in / out (`Ctrl+0` resets) · Pan when zoomed |
| Double-click handle | Snap handle to playhead |
| R | Reset trim & output options |
| Ctrl+Z / Ctrl+Y | Undo / Redo |
| Enter / Ctrl+S | Save trim (`Ctrl+Shift+S` = Save as…) |
| Ctrl+C / Ctrl+O | Copy saved file / Open another file |
| ? or F1 | Show all shortcuts |
| Esc | Close overlay / cancel save / quit |

## Formats

Uses the media engine built into Windows, so it works out of the box with:
**mp3, m4a, wav, wma, mp4, mov, mkv, webm, avi, wmv**.
mkv, mov, webm and avi are saved as mp4. Pure `.wav` volume/fade exports also work without `ffmpeg`.

Want **Cut-out on MP3/MP4**, **video rotation**, **Discord 10/25 MB compression**, **GIF export**, **flac, ogg, opus**, waveforms for compressed files, or loudness normalize/volume/fade on MP3/MP4? Put [`ffmpeg.exe`](https://www.gyan.dev/ffmpeg/builds/) next to `EasyCutter.exe` (or anywhere on your PATH). EasyCutter detects and uses it automatically.

## Notes

- **"Windows protected your PC"**: the exe isn't code-signed (that costs money). Click **More info → Run anyway**. The full source is one file, [`src/EasyCutter.cs`](src/EasyCutter.cs), so you can read it or build it yourself.
- Cuts are exact (re-encoded with hardware acceleration where available), not snapped to keyframes.
- **Uninstall**: Settings → Apps → EasyCutter → Uninstall, or run `EasyCutter.exe` and click Uninstall.
- Needs Windows 10 or 11 (uses .NET Framework 4.8, which ships with Windows).

## Build it yourself

No SDK needed, Windows already has the C# compiler:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1        # -> dist\EasyCutter.exe
powershell -ExecutionPolicy Bypass -File tests\test.ps1   # tests (trim tests need ffmpeg on PATH)
```

## License

MIT
