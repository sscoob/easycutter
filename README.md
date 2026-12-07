<p align="center"><img src="docs/icon.png" width="96" alt=""></p>

<h1 align="center">EasyCutter</h1>

<p align="center"><b>Right-click any audio or video file → Trim File. Done.</b><br>
A 43 KB Windows tool. No installer, no ads, no account, nothing else to download.</p>

<p align="center"><a href="https://github.com/sscoob/easycutter/releases/latest/download/EasyCutter.exe"><b>⬇ Download EasyCutter.exe</b></a> · <a href="https://sscoob.github.io/easycutter/">Website</a></p>

![EasyCutter](docs/screenshot.png)

## How to use

1. Download `EasyCutter.exe` and double-click it once. That adds **Trim File** to your right-click menu (just for your user, no admin needed).
2. Right-click any audio or video file → **Trim File**.
3. Drag the yellow handles, press **Save trim**. The new file lands next to the original as `name (trim).mp3`. Your original is never touched.

> Windows 11 with the new menu: Trim File is under **Show more options** (or Shift + right-click).

### Keys

| Key | Does |
| --- | --- |
| Space | Play / pause the selection |
| I / O | Set start / end at the playhead |
| ← → | Nudge playhead 0.1 s (Shift = 1 s) |
| Enter | Save |
| Esc | Close |

## Formats

Uses the media engine built into Windows, so it works out of the box with:
**mp3, m4a, wav, wma, mp4, mov, mkv, webm, avi, wmv**.
mkv, mov, webm and avi are saved as mp4.

Want **flac, ogg, opus** and other formats too? Put [`ffmpeg.exe`](https://www.gyan.dev/ffmpeg/builds/) next to `EasyCutter.exe` (or anywhere on your PATH). EasyCutter uses it automatically when Windows can't handle a file.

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
