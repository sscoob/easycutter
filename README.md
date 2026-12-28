<p align="center"><img src="docs/icon.png" width="96" alt=""></p>

<h1 align="center">EasyCutter</h1>

<p align="center"><b>Right-click any audio or video file → Trim File. Done.</b><br>
A 189 KB Windows tool. No installer, no ads, no account, nothing else to download.</p>

<p align="center"><a href="https://github.com/sscoob/easycutter/releases/latest/download/EasyCutter.exe"><b>Download EasyCutter.exe</b></a> · <a href="https://sscoob.github.io/easycutter/">Website &amp; Live Playground</a></p>

![EasyCutter Video Filmstrip and Live Crop](docs/screenshot-video.png)

![EasyCutter Audio Studio](docs/screenshot.png)

## How to use

1. Download `EasyCutter.exe` and double-click it once. That adds **Trim File** to your right-click menu (just for your user, no admin needed).
2. Right-click any audio or video file → **Trim File**.
3. Drag the yellow handles (or right-click anywhere on the track to snap the nearer handle) and press **Save trim**. Need **Multi-clip Split (`B`)**, **Fast lossless stream copy (`K`)**, **Video crop (`C`)**, **Rotate (`V`)**, **Horizontal flip (`H`)**, **Speed export (`0.5×–2×`)**, **Cut out middle (`X`)**, export volume, fades, **Norm**, **Discord 10 MB fit**, **Auto-trim silence**, or GIF export? Click **Options** (`E`). Press `G` to save the current video frame as PNG, `Ctrl+Shift+C` to copy it straight to your clipboard, or drop/paste multiple files or a folder to queue them up. Your original file is never touched.

> Windows 11 with the new menu: Trim File is under **Show more options** (or Shift + right-click).

## What's inside

- **Live 16-frame video filmstrip + YouTube-style hover thumbnail preview** — videos load an async 16-frame (`160×90`) filmstrip inside the track with a crisp floating hover preview card that glides above your cursor as you skim the timeline, gold bottom-anchored waveform, 40× mouse-wheel zoom, `Shift+Wheel` & natural scrollbar pan, precision hover hairline, double-click handle snap, and **right-click track quick-snap**.
- **Interactive multi-clip Split (`B`) & lossless Fast copy (`K`)** — drop draggable split markers anywhere inside your selection to slice one file into numbered clips (`part 1`, `part 2`, `part 3`…) in a single export (works with **Fast** stream copy, filters, crop/rotate/flip, GIF, Discord caps, and pure `.wav` without `ffmpeg`). Press `Tab` / `Shift+Tab` to jump across cut points, right-click or double-click a split pin to remove it, and copy or drag all saved clips out at once.
- **Interactive video crop (`C`), live rotate (`V`) & horizontal flip (`H`)** — drag 4 bold gold corner brackets directly on the video stage with rule-of-thirds guides, live output pixel readout, and `Free · 16:9 · 9:16 · 1:1 · 4:5` aspect locks. Rotate `90° / 180° / 270°` or mirror horizontally (`H`) live — filmstrip, hover thumbnails, video export, GIF, and PNG frame grabs all follow rotation, flip, and crop.
- **Cut out middle (`X`) & Export speed (`0.5×–2×`)** — flip to **Cut out** (`X`) to remove `[start..end]` and join both outer segments seamlessly, or change speed (`0.5× / 0.75× / 1× / 1.25× / 1.5× / 2×`) for both preview and pitch-preserved export.
- **Audio Studio visualizer + volume, Norm & live fades** — 37-bar zero-idle-CPU level visualizer on audio files that responds to playback, fades, and export gain; separate listening volume, **Export vol (0% Mute → 200% Boost)**, 1-click **Norm**, **Auto-trim silence (`T`)**, and live fade preview (`0.5s–3s`).
- **1-click output modes, Discord size cap & clipboard frames** — videos: `Original`, `Audio only`, `Mute video`, **`→ GIF`**, **`≤10 MB` / `≤25 MB` (`D`)**, **`Frame` (`G`)** PNG save, and **`Ctrl+Shift+C`** direct image copy. Audio: `Original`, `MP3`, `WAV`, `M4A`.
- **Multi-file / folder queue & instant sharing** — drop multiple files or an entire folder (or `Ctrl+V` copied files) to get a live `‹ 1 / N ›` batch navigator, native Windows taskbar progress bar while saving, saved size savings readout (`4.2 MB · 72% smaller`), **Copy file(s) (`Ctrl+C`)** or **drag the saved status straight into Discord / Explorer**, and background saves that survive closing the window.

### Keys

| Key | Does |
| --- | --- |
| Space / Click stage | Play / pause the selection (double-click to maximize) |
| I / O (or `[` / `]`) | Set start / end at the playhead |
| B / Shift+B | Add split marker at playhead / clear all splits |
| Tab / Shift+Tab | Jump to next / previous cut point or split marker |
| Right-click track | Snap nearer handle to cursor (or remove clicked split pin) |
| ← → / `,` `.` | Nudge 0.1 s (`Shift` = 1 s) · step 1 frame |
| `0` – `9` | Jump to 0% – 90% of file |
| ↑ ↓ / M | Listening volume / Mute |
| C / V / H / G | Interactive video crop / Rotate 90° / Flip H / Save frame PNG |
| Ctrl+Shift+C | Copy current video frame image straight to clipboard |
| E / F / L | Toggle Options drawer / Cycle fade / Toggle loop |
| X / K / T / N / D | Cut out / Fast lossless copy / Auto-trim / Normalize / Fit 10 or 25 MB |
| P / Shift+P | Preview from start / preview last 2 s before end |
| PgUp / PgDn | Previous / next queued or folder media file |
| Wheel / Shift+Wheel | Zoom in / out (`Ctrl+0` resets) · Pan when zoomed |
| Double-click handle | Snap handle to playhead |
| R / Ctrl+Z / Ctrl+Y | Reset / Undo / Redo |
| Enter / Ctrl+S | Save trim (`Ctrl+Shift+S` = Save as…) |
| Ctrl+C / Ctrl+O / Ctrl+V | Copy saved file / Open file / Paste file to open |
| ? or F1 | Show all shortcuts |
| Esc | Exit crop / close overlay / cancel save / quit |

## Formats

Uses the media engine built into Windows, so it works out of the box with:
**mp3, m4a, wav, wma, mp4, mov, mkv, webm, avi, wmv**.
mkv, mov, webm and avi are saved as mp4. Pure `.wav` volume, fade, peak normalize, and cut-out exports + pure-WPF frame grabs also work without `ffmpeg`.

Want **instant lossless Fast copy**, **filmstrip timelines**, **video crop**, **rotation & flip**, **speed export**, **Cut-out on MP3/MP4**, **Discord 10/25 MB compression**, **GIF export**, **flac, ogg, opus**, or loudness normalize/volume/fade on MP3/MP4? Put [`ffmpeg.exe`](https://www.gyan.dev/ffmpeg/builds/) next to `EasyCutter.exe` (or anywhere on your PATH). EasyCutter detects and uses it automatically.

## Notes

- **"Windows protected your PC"**: the exe isn't code-signed (that costs money). Click **More info → Run anyway**. The full source is one file, [`src/EasyCutter.cs`](src/EasyCutter.cs), so you can read it or build it yourself.
- Cuts are exact (re-encoded with hardware acceleration where available), not snapped to keyframes.
- **Uninstall**: Settings → Apps → EasyCutter → Uninstall, or run `EasyCutter.exe` and click Uninstall.
- Needs Windows 10 or 11 (uses .NET Framework 4.8, which ships with Windows).

## Build it yourself

No SDK needed, Windows already has the C# compiler:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1        # -> dist\EasyCutter.exe
powershell -ExecutionPolicy Bypass -File tests\test.ps1   # 96 checks (trim tests need ffmpeg on PATH)
```

## License

MIT
