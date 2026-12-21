<p align="center"><img src="docs/icon.png" width="96" alt=""></p>

<h1 align="center">EasyCutter</h1>

<p align="center"><b>Right-click any audio or video file → Trim File. Done.</b><br>
A 101 KB Windows tool. No installer, no ads, no account, nothing else to download.</p>

<p align="center"><a href="https://github.com/sscoob/easycutter/releases/latest/download/EasyCutter.exe"><b>⬇ Download EasyCutter.exe</b></a> · <a href="https://sscoob.github.io/easycutter/">Website</a></p>

![EasyCutter](docs/screenshot.png)

## How to use

1. Download `EasyCutter.exe` and double-click it once. That adds **Trim File** to your right-click menu (just for your user, no admin needed).
2. Right-click any audio or video file → **Trim File**.
3. Drag the yellow handles and press **Save trim**. Need export volume, fades, loop, speed, or format conversion? Click **Options** (`E`). Your original file is never touched.

> Windows 11 with the new menu: Trim File is under **Show more options** (or Shift + right-click).

## What's inside

- **Calm single-bar layout** — just Play, timestamps, listening volume, **Options ▾**, and **Save trim**. Active options light up as `Options (N)` so nothing is hidden or cluttered.
- **Waveform timeline** with mouse-wheel **zoom (up to 40×)**, pan, edge time markers, hover time preview, snap-to-playhead, **double-click handle snap**, and draggable selection window (grab the yellow top/bottom edge or Alt+drag).
- **Listening & export volume** — separate listening volume (remembered across sessions) and **Export vol (0% Mute → 200% Boost)** inside Options.
- **Fade in / out** (`0.5s`, `1s`, `2s`), **Loop selection**, **Playback speed** (`0.5×`–`2×`), and **Undo / Redo**.
- **1-click output modes** — extract **Audio only** or **Mute video** from videos, or convert audio to MP3 / WAV / M4A.
- **Click any timestamp** to type an exact start, end, or duration (accepts commas too, like `1:02,5`).
- **Visual progress bar**, estimated output size, **Save as…**, cancelable exports (closing mid-save lets the export finish), drag-and-drop new files onto the editor, recent files on Home, and **Copy file** (`Ctrl+C`) after saving to paste straight into Discord.

### Keys

| Key | Does |
| --- | --- |
| Space / Click stage | Play / pause the selection (double-click to maximize) |
| I / O (or `[` / `]`) | Set start / end at the playhead |
| ← → / `,` `.` | Nudge 0.1 s (`Shift` = 1 s) · step 1 frame |
| ↑ ↓ / M | Listening volume / Mute |
| E / F / L | Toggle Options drawer / Cycle fade / Toggle loop |
| P / Shift+P | Preview from start / preview last 2 s before end |
| Home / End | Jump to start / end handle |
| Wheel / Double-click handle | Zoom in / out (`Ctrl+0` resets) · snap handle to playhead |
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

Want **flac, ogg, opus**, waveform for compressed files, or volume boost/fade on MP3/MP4? Put [`ffmpeg.exe`](https://www.gyan.dev/ffmpeg/builds/) next to `EasyCutter.exe` (or anywhere on your PATH). EasyCutter detects and uses it automatically.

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
