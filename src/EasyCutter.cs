// EasyCutter: right-click any audio/video file -> "Trim File".
// Single file, .NET Framework 4.8 (built into Windows 10/11), compiled by build.ps1.
// Note: the built-in compiler only knows C# 5, so no $"", ?. or => members here.
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using WF = global::Windows.Foundation;
using WS = global::Windows.Storage;
using WT = global::Windows.Media.Transcoding;
using WP = global::Windows.Media.MediaProperties;

[assembly: System.Reflection.AssemblyTitle("EasyCutter")]
[assembly: System.Reflection.AssemblyProduct("EasyCutter")]
[assembly: System.Reflection.AssemblyVersion("1.2.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.2.0.0")]

namespace EasyCutter
{
    static class App
    {
        public const string Version = "1.2.0";
        public static readonly Color AccentColor = Color.FromRgb(0xFF, 0xCC, 0x00);
        public static readonly Brush Accent = Freeze(new SolidColorBrush(AccentColor));
        public static readonly Brush AccentDim = Freeze(new SolidColorBrush(Color.FromArgb(0x36, 0xFF, 0xCC, 0x00)));
        public static readonly Brush Bg = Freeze(new SolidColorBrush(Color.FromRgb(0x0B, 0x0B, 0x0B)));
        public static readonly Brush Surface = Freeze(new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x14)));
        public static readonly Brush Panel = Freeze(new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1C)));
        public static readonly Brush PanelHover = Freeze(new SolidColorBrush(Color.FromRgb(0x28, 0x28, 0x28)));
        public static readonly Brush Line = Freeze(new SolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x2A)));
        public static readonly Brush Muted = Freeze(new SolidColorBrush(Color.FromRgb(0x8A, 0x8A, 0x8A)));
        public static readonly Brush Subtle = Freeze(new SolidColorBrush(Color.FromRgb(0x4A, 0x4A, 0x4A)));
        public static readonly Brush DimOverlay = Freeze(new SolidColorBrush(Color.FromArgb(0x90, 0x00, 0x00, 0x00)));
        public static readonly Brush BadgeBg = Freeze(new SolidColorBrush(Color.FromArgb(0xC8, 0x10, 0x10, 0x10)));

        public static Brush Freeze(Brush b) { b.Freeze(); return b; }

        [STAThread]
        static int Main(string[] args)
        {
            // Worker mode: EasyCutter.exe --trim <file> <startSec> <endSec> [--vol <0..2>] [--fade <sec>] [--audio-only] [--no-audio] [--format <.ext>] [--out <path>] [--stdin-cancel]
            if (args.Length >= 4 && args[0] == "--trim")
            {
                Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
                Console.SetError(new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true });
                var cts = new CancellationTokenSource();
                try
                {
                    var inv = CultureInfo.InvariantCulture;
                    string src = args[1];
                    double start = double.Parse(args[2], inv);
                    double end = double.Parse(args[3], inv);
                    var opt = new TrimOptions();
                    bool listenCancel = false;
                    for (int i = 4; i < args.Length; i++)
                    {
                        string a = args[i];
                        if (a == "--vol" && i + 1 < args.Length) opt.Volume = Clamp(double.Parse(args[++i], inv), 0, 2);
                        else if (a == "--fade" && i + 1 < args.Length) opt.Fade = Math.Max(0, double.Parse(args[++i], inv));
                        else if (a == "--audio-only") opt.AudioOnly = true;
                        else if (a == "--no-audio") opt.NoAudio = true;
                        else if (a == "--format" && i + 1 < args.Length) opt.Format = args[++i];
                        else if (a == "--out" && i + 1 < args.Length) opt.CustomOut = args[++i];
                        else if (a == "--stdin-cancel") listenCancel = true;
                    }
                    if (listenCancel)
                    {
                        var t = new Thread(() =>
                        {
                            try
                            {
                                string line;
                                while ((line = Console.In.ReadLine()) != null)
                                    if (line.Trim() == "cancel") { cts.Cancel(); return; }
                                // EOF (editor closed): keep saving in the background.
                            }
                            catch { }
                        });
                        t.IsBackground = true;
                        t.Start();
                    }
                    string outp = Trimmer.Trim(src, start, end, opt, p => { try { Console.WriteLine("progress " + p.ToString(inv)); } catch { } }, cts.Token).GetAwaiter().GetResult();
                    try { Console.WriteLine(outp); } catch { }
                    return 0;
                }
                catch (OperationCanceledException) { try { Console.Error.WriteLine("Cancelled."); } catch { } return 2; }
                catch (Exception e) { try { Console.Error.WriteLine(e.Message); } catch { } return 1; }
            }
            if (args.Length == 1 && args[0] == "--install") { Setup.Install(); return 0; }
            if (args.Length == 1 && args[0] == "--uninstall") { Setup.Uninstall(true); return 0; }

            var app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            Window w;
            if (args.Length >= 1 && File.Exists(args[0])) w = new EditorWindow(Path.GetFullPath(args[0]));
            else
            {
                string err = null;
                try { Setup.Install(); } catch (Exception e) { err = e.Message; }
                w = new HomeWindow(err);
            }
            app.Run(w);
            return 0;
        }

        public static double Clamp(double v, double lo, double hi) { return v < lo ? lo : (v > hi ? hi : v); }

        // Dark title bar on Windows 10/11.
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
        public static void DarkTitle(Window w)
        {
            w.SourceInitialized += delegate
            {
                int on = 1;
                DwmSetWindowAttribute(new WindowInteropHelper(w).Handle, 20, ref on, 4);
            };
        }

        public static TextBlock Text(string s, double size, Brush fg)
        {
            return new TextBlock { Text = s, FontSize = size, Foreground = fg, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        }

        // Flat clickable button (no WPF chrome).
        public static Border Button(string label, Brush bg, Brush fg, Action click, string tip)
        {
            var t = Text(label, 13.5, fg);
            t.FontWeight = FontWeights.SemiBold;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            var b = new Border { Background = bg, CornerRadius = new CornerRadius(8), Padding = new Thickness(15, 7, 15, 7), Child = t, Cursor = Cursors.Hand, ToolTip = tip, VerticalAlignment = VerticalAlignment.Center };
            b.MouseEnter += delegate { b.Opacity = 0.86; };
            b.MouseLeave += delegate { b.Opacity = 1; };
            b.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; click(); };
            return b;
        }

        public static Border Button(string label, Brush bg, Brush fg, Action click) { return Button(label, bg, fg, click, null); }

        // Compact pill toggle / cycler button.
        public static Border Pill(string label, Action click, Action rightClick, string tip)
        {
            var t = Text(label, 12.5, Brushes.White);
            t.FontWeight = FontWeights.Medium;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            var b = new Border
            {
                Background = Panel, BorderBrush = Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7), Padding = new Thickness(10, 5, 10, 5),
                Child = t, Cursor = Cursors.Hand, ToolTip = tip, VerticalAlignment = VerticalAlignment.Center
            };
            Brush normal = null;
            b.MouseEnter += delegate { if (!(b.Tag is bool && (bool)b.Tag)) normal = b.Background; b.Background = PanelHover; };
            b.MouseLeave += delegate { b.Background = b.Tag is bool && (bool)b.Tag ? AccentDim : (normal ?? Panel); };
            b.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (click != null) click(); };
            b.MouseRightButtonDown += (s, e) => { e.Handled = true; };
            if (rightClick != null) b.MouseRightButtonUp += (s, e) => { e.Handled = true; rightClick(); };
            return b;
        }

        public static void SetPillActive(Border b, bool active, string label)
        {
            b.Tag = active;
            b.Background = active ? AccentDim : Panel;
            b.BorderBrush = active ? Accent : Line;
            var t = (TextBlock)b.Child;
            if (label != null) t.Text = label;
            t.Foreground = active ? Accent : Brushes.White;
        }

        public static string Fmt(double s)
        {
            s = Math.Round(Math.Max(0, s), 2);
            var t = TimeSpan.FromSeconds(s);
            if (t.TotalHours >= 1) return string.Format("{0}:{1:00}:{2:00}.{3:00}", (int)t.TotalHours, t.Minutes, t.Seconds, t.Milliseconds / 10);
            return string.Format("{0}:{1:00}.{2:00}", t.Minutes, t.Seconds, t.Milliseconds / 10);
        }

        public static string FmtShort(double s)
        {
            s = Math.Max(0, s);
            var t = TimeSpan.FromSeconds(s);
            if (t.TotalHours >= 1) return string.Format("{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds);
            return string.Format("{0}:{1:00}", t.Minutes, t.Seconds);
        }

        public static bool TryParseTime(string raw, out double sec)
        {
            sec = 0;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string s = raw.Trim().TrimEnd('s', 'S').Trim().Replace(',', '.');
            var inv = CultureInfo.InvariantCulture;
            string[] parts = s.Split(':');
            if (parts.Length == 1)
            {
                double v;
                if (!double.TryParse(parts[0], NumberStyles.Float, inv, out v) || v < 0) return false;
                sec = v; return true;
            }
            if (parts.Length == 2)
            {
                int m; double ss;
                if (!int.TryParse(parts[0], NumberStyles.Integer, inv, out m) || m < 0) return false;
                if (!double.TryParse(parts[1], NumberStyles.Float, inv, out ss) || ss < 0) return false;
                sec = m * 60 + ss; return true;
            }
            if (parts.Length == 3)
            {
                int h, m; double ss;
                if (!int.TryParse(parts[0], NumberStyles.Integer, inv, out h) || h < 0) return false;
                if (!int.TryParse(parts[1], NumberStyles.Integer, inv, out m) || m < 0) return false;
                if (!double.TryParse(parts[2], NumberStyles.Float, inv, out ss) || ss < 0) return false;
                sec = h * 3600 + m * 60 + ss; return true;
            }
            return false;
        }

        public static string FmtBytes(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            double kb = bytes / 1024.0;
            if (kb < 1024) return Math.Round(kb) + " KB";
            double mb = kb / 1024.0;
            if (mb < 1024) return mb.ToString(mb >= 100 ? "0" : "0.0", CultureInfo.InvariantCulture) + " MB";
            return (mb / 1024.0).ToString("0.00", CultureInfo.InvariantCulture) + " GB";
        }
    }

    // ---------- Persistent user preferences (HKCU\Software\EasyCutter) ----------
    static class Prefs
    {
        public const string KeyPath = @"Software\EasyCutter";

        public static double PreviewVolume
        {
            get
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(KeyPath))
                    {
                        if (k == null) return 0.85;
                        object v = k.GetValue("PreviewVolume");
                        double d;
                        if (v != null && double.TryParse(v.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                            return App.Clamp(d, 0, 1);
                    }
                }
                catch { }
                return 0.85;
            }
            set
            {
                try { using (var k = Registry.CurrentUser.CreateSubKey(KeyPath)) k.SetValue("PreviewVolume", App.Clamp(value, 0, 1).ToString("0.###", CultureInfo.InvariantCulture)); }
                catch { }
            }
        }

        public static bool Muted
        {
            get
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(KeyPath))
                        return k != null && Convert.ToInt32(k.GetValue("Muted", 0)) != 0;
                }
                catch { return false; }
            }
            set
            {
                try { using (var k = Registry.CurrentUser.CreateSubKey(KeyPath)) k.SetValue("Muted", value ? 1 : 0); }
                catch { }
            }
        }

        public static bool Loop
        {
            get
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(KeyPath))
                        return k != null && Convert.ToInt32(k.GetValue("Loop", 0)) != 0;
                }
                catch { return false; }
            }
            set
            {
                try { using (var k = Registry.CurrentUser.CreateSubKey(KeyPath)) k.SetValue("Loop", value ? 1 : 0); }
                catch { }
            }
        }

        public static List<string> GetRecent()
        {
            var list = new List<string>();
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(KeyPath))
                {
                    if (k == null) return list;
                    string raw = k.GetValue("Recent", "") as string;
                    if (string.IsNullOrEmpty(raw)) return list;
                    foreach (string line in raw.Split('\n'))
                    {
                        string p = line.Trim();
                        if (p.Length > 0 && File.Exists(p) && !list.Contains(p)) list.Add(p);
                        if (list.Count >= 4) break;
                    }
                }
            }
            catch { }
            return list;
        }

        public static void AddRecent(string path)
        {
            try
            {
                string full = Path.GetFullPath(path);
                var list = GetRecent();
                list.RemoveAll(x => string.Equals(x, full, StringComparison.OrdinalIgnoreCase));
                list.Insert(0, full);
                if (list.Count > 4) list.RemoveRange(4, list.Count - 4);
                using (var k = Registry.CurrentUser.CreateSubKey(KeyPath))
                    k.SetValue("Recent", string.Join("\n", list.ToArray()));
            }
            catch { }
        }
    }

    // ---------- Trim options & Media info ----------
    class TrimOptions
    {
        public double Volume = 1.0;     // 0.0 (mute) .. 2.0 (200% boost)
        public double Fade = 0.0;       // fade in & out seconds
        public bool AudioOnly = false;  // extract audio from video
        public bool NoAudio = false;    // strip audio from video
        public string Format = null;    // optional target extension, e.g. ".mp3", ".wav"
        public string CustomOut = null; // optional explicit output path (Save As)
    }

    struct MediaInfo
    {
        public double Duration;
        public bool HasVideo;
        public bool HasAudio;
    }

    // ---------- Trimming ----------
    static class Trimmer
    {
        static bool ffChecked;
        static string ffCached;

        public class NoAudioException : Exception { public NoAudioException() : base("This file has no audio track to extract.") { } }

        public static Task<string> Trim(string src, double start, double end, Action<double> progress)
        {
            return Trim(src, start, end, new TrimOptions(), progress, CancellationToken.None);
        }

        public static async Task<string> Trim(string src, double start, double end, TrimOptions opt, Action<double> progress, CancellationToken ct)
        {
            if (opt == null) opt = new TrimOptions();
            if (end - start < 0.05) throw new Exception("Selection is too short.");
            ct.ThrowIfCancellationRequested();

            if (!string.IsNullOrEmpty(opt.CustomOut))
            {
                if (string.Equals(Path.GetFullPath(opt.CustomOut), Path.GetFullPath(src), StringComparison.OrdinalIgnoreCase))
                    throw new Exception("Pick a different file name so the original isn't overwritten.");
            }

            string srcExt = Path.GetExtension(src);
            string srcExtLow = srcExt.ToLowerInvariant();
            bool hasVol = Math.Abs(opt.Volume - 1.0) > 0.005;
            bool hasFade = opt.Fade > 0.005;
            bool hasFormat = !string.IsNullOrEmpty(opt.Format) && !opt.Format.Equals(srcExtLow, StringComparison.OrdinalIgnoreCase);
            bool customDiffExt = !string.IsNullOrEmpty(opt.CustomOut) && !Path.GetExtension(opt.CustomOut).Equals(srcExtLow, StringComparison.OrdinalIgnoreCase);
            string ff = FindFfmpeg();

            string wantExt = srcExtLow;
            if (!string.IsNullOrEmpty(opt.CustomOut) && Path.GetExtension(opt.CustomOut).Length > 0)
                wantExt = Path.GetExtension(opt.CustomOut).ToLowerInvariant();
            else if (!string.IsNullOrEmpty(opt.Format))
                wantExt = opt.Format.StartsWith(".") ? opt.Format.ToLowerInvariant() : "." + opt.Format.ToLowerInvariant();
            else if (opt.AudioOnly)
                wantExt = ff != null ? ".mp3" : ".m4a";

            bool needsEffects = hasVol || hasFade;
            bool simple = !needsEffects && !opt.AudioOnly && !opt.NoAudio && !hasFormat && !customDiffExt;

            if (simple)
            {
                try { return await Windows(src, start, end, opt, progress, false, ct); }
                catch (OperationCanceledException) { throw; }
                catch (Exception) { }
                if (ff != null)
                {
                    try { return await Ffmpeg(ff, src, start, end, opt, wantExt, progress, ct); }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception) { }
                }
                try { return await Windows(src, start, end, opt, progress, true, ct); }
                catch (OperationCanceledException) { throw; }
                catch (Exception) { }
                throw new Exception("Windows can't trim " + srcExt + " files. Put ffmpeg.exe next to EasyCutter.exe (or on PATH) and try again.");
            }

            string ffErr = null;
            if (ff != null)
            {
                try { return await Ffmpeg(ff, src, start, end, opt, wantExt, progress, ct); }
                catch (OperationCanceledException) { throw; }
                catch (NoAudioException) { throw; }
                catch (Exception ex)
                {
                    if (needsEffects) throw;
                    ffErr = ex.Message;
                }
            }

            // Pure C# WAV fallback for volume/fade without ffmpeg
            if (srcExtLow == ".wav" && !opt.NoAudio && (wantExt == ".wav" || wantExt == ""))
            {
                try { return await TrimWavNative(src, start, end, opt, progress, ct); }
                catch (OperationCanceledException) { throw; }
                catch (Exception) { }
            }

            // Windows native fallback for AudioOnly (m4a/wav) or NoAudio when no gain/fade needed
            if (!needsEffects && (opt.AudioOnly || opt.NoAudio || wantExt == ".mp4" || wantExt == ".m4a" || wantExt == ".wav"))
            {
                try { return await Windows(src, start, end, opt, progress, wantExt != srcExtLow, ct); }
                catch (OperationCanceledException) { throw; }
                catch (Exception) { }
            }

            if (ffErr != null) throw new Exception(ffErr);
            if (needsEffects)
                throw new Exception("Volume adjustment and fades need ffmpeg.exe next to EasyCutter.exe (or on PATH).");
            throw new Exception("This export option needs ffmpeg.exe next to EasyCutter.exe (or on PATH).");
        }

        public static string OutPath(string src, string ext, string suffix)
        {
            string dir = Path.GetDirectoryName(src), name = Path.GetFileNameWithoutExtension(src);
            string tag = string.IsNullOrEmpty(suffix) ? "trim" : suffix;
            string p = Path.Combine(dir, name + " (" + tag + ")" + ext);
            for (int i = 2; File.Exists(p); i++) p = Path.Combine(dir, name + " (" + tag + " " + i + ")" + ext);
            return p;
        }

        public static string OutPath(string src, string ext) { return OutPath(src, ext, "trim"); }

        static string ResolveOutPath(string src, string ext, TrimOptions opt)
        {
            if (!string.IsNullOrEmpty(opt.CustomOut))
            {
                string dir = Path.GetDirectoryName(opt.CustomOut);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                return opt.CustomOut;
            }
            string suffix = opt.AudioOnly ? "audio" : (opt.NoAudio ? "muted" : "trim");
            string finalExt = Path.GetExtension(src).Equals(ext, StringComparison.OrdinalIgnoreCase) ? Path.GetExtension(src) : ext;
            return OutPath(src, finalExt, suffix);
        }

        static async Task<string> Windows(string src, double start, double end, TrimOptions opt, Action<double> progress, bool convert, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var inF = await Await(WS.StorageFile.GetFileFromPathAsync(src), ct);
            var profile = await Await(WP.MediaEncodingProfile.CreateFromFileAsync(inF), ct);
            string srcExt = Path.GetExtension(src).ToLowerInvariant();
            string ext = srcExt;
            bool video = profile.Video != null && profile.Video.Width > 0;
            bool noContainer = profile.Container == null || string.IsNullOrEmpty(profile.Container.Subtype);

            string targetFmt = !string.IsNullOrEmpty(opt.CustomOut) && Path.GetExtension(opt.CustomOut).Length > 0
                ? Path.GetExtension(opt.CustomOut).ToLowerInvariant()
                : (!string.IsNullOrEmpty(opt.Format) ? opt.Format.ToLowerInvariant() : null);

            if (opt.AudioOnly)
            {
                if (targetFmt == ".wav")
                {
                    var w = WP.MediaEncodingProfile.CreateWav(WP.AudioEncodingQuality.High);
                    w.Video = null; profile = w; ext = ".wav";
                }
                else
                {
                    profile = WP.MediaEncodingProfile.CreateM4a(WP.AudioEncodingQuality.High);
                    profile.Video = null; ext = ".m4a";
                }
                video = false;
            }
            else if (targetFmt == ".wav" || (ext == ".wav" && !convert))
            {
                var w = WP.MediaEncodingProfile.CreateWav(WP.AudioEncodingQuality.High);
                if (ext == ".wav" && profile.Audio != null) w.Audio = profile.Audio;
                w.Video = null;
                profile = w; ext = ".wav"; video = false;
            }
            else if (convert || (noContainer && ext != ".wav") || targetFmt == ".mp4" || targetFmt == ".m4a")
            {
                bool makeMp4 = targetFmt == ".mp4" || (targetFmt != ".m4a" && video);
                profile = makeMp4 ? WP.MediaEncodingProfile.CreateMp4(WP.VideoEncodingQuality.Auto) : WP.MediaEncodingProfile.CreateM4a(WP.AudioEncodingQuality.High);
                ext = makeMp4 ? ".mp4" : ".m4a";
            }

            if (!video) profile.Video = null;
            if (opt.NoAudio) profile.Audio = null;

            string outPath = ResolveOutPath(src, ext, opt);
            var folder = await Await(WS.StorageFolder.GetFolderFromPathAsync(Path.GetDirectoryName(outPath)), ct);
            var collision = !string.IsNullOrEmpty(opt.CustomOut) ? WS.CreationCollisionOption.ReplaceExisting : WS.CreationCollisionOption.FailIfExists;
            var outF = await Await(folder.CreateFileAsync(Path.GetFileName(outPath), collision), ct);
            try
            {
                var t = new WT.MediaTranscoder();
                t.HardwareAccelerationEnabled = true;
                t.TrimStartTime = TimeSpan.FromSeconds(start);
                t.TrimStopTime = TimeSpan.FromSeconds(end);
                var prep = await Await(t.PrepareFileTranscodeAsync(inF, outF, profile), ct);
                if (!prep.CanTranscode) throw new Exception("Cannot transcode: " + prep.FailureReason);
                var op = prep.TranscodeAsync();
                if (progress != null) op.Progress = (a, p) => progress(p / 100.0);
                var tcs = new TaskCompletionSource<bool>();
                op.Completed = (o, st) => Done(tcs, st, o.ErrorCode, true);
                using (ct.Register(() => { try { op.Cancel(); } catch { } })) { await tcs.Task; }
                ct.ThrowIfCancellationRequested();
                if (!File.Exists(outPath) || new FileInfo(outPath).Length == 0) throw new Exception("Empty output.");
                return outPath;
            }
            catch
            {
                try { File.Delete(outPath); } catch { }
                throw;
            }
        }

        static Task<T> Await<T>(WF.IAsyncOperation<T> op, CancellationToken ct)
        {
            var tcs = new TaskCompletionSource<T>();
            op.Completed = (o, st) =>
            {
                if (st == WF.AsyncStatus.Completed) tcs.TrySetResult(o.GetResults());
                else Done(tcs, st, o.ErrorCode, default(T));
            };
            if (ct.CanBeCanceled) ct.Register(() => { try { op.Cancel(); } catch { } tcs.TrySetCanceled(); });
            return tcs.Task;
        }

        static void Done<T>(TaskCompletionSource<T> tcs, WF.AsyncStatus st, Exception err, T ok)
        {
            if (st == WF.AsyncStatus.Completed) tcs.TrySetResult(ok);
            else if (st == WF.AsyncStatus.Error) tcs.TrySetException(err ?? new Exception("Windows media error."));
            else tcs.TrySetCanceled();
        }

        public static string FindFfmpeg()
        {
            if (ffChecked) return ffCached;
            ffChecked = true;
            string here = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ffmpeg.exe");
            if (File.Exists(here)) { ffCached = here; return here; }
            foreach (string d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            {
                try
                {
                    string p = Path.Combine(d.Trim().Trim('"'), "ffmpeg.exe");
                    if (d.Trim().Length > 0 && File.Exists(p)) { ffCached = p; return p; }
                }
                catch { }
            }
            return null;
        }

        public static MediaInfo ProbeFfmpeg(string ff, string src)
        {
            var info = new MediaInfo();
            var psi = new ProcessStartInfo(ff, "-hide_banner -nostdin -i \"" + src + "\"");
            psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.RedirectStandardError = true;
            using (var p = Process.Start(psi))
            {
                string all = p.StandardError.ReadToEnd();
                p.WaitForExit();
                var m = Regex.Match(all, @"Duration: (\d+):(\d+):(\d+(\.\d+)?)");
                if (m.Success)
                    info.Duration = int.Parse(m.Groups[1].Value) * 3600 + int.Parse(m.Groups[2].Value) * 60 + double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
                foreach (string line in all.Split('\n'))
                {
                    if (line.IndexOf("Stream #", StringComparison.Ordinal) < 0) continue;
                    if (line.IndexOf("Audio:", StringComparison.Ordinal) >= 0) info.HasAudio = true;
                    if (line.IndexOf("Video:", StringComparison.Ordinal) >= 0 && line.IndexOf("attached pic", StringComparison.OrdinalIgnoreCase) < 0)
                        info.HasVideo = true;
                }
            }
            return info;
        }

        public static double FfmpegDuration(string ff, string src) { return ProbeFfmpeg(ff, src).Duration; }

        static Task<string> Ffmpeg(string ff, string src, double start, double end, TrimOptions opt, string wantExt, Action<double> progress, CancellationToken ct)
        {
            return Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                var inv = CultureInfo.InvariantCulture;
                var info = ProbeFfmpeg(ff, src);
                if (opt.AudioOnly && !info.HasAudio) throw new NoAudioException();

                string ext = string.IsNullOrEmpty(wantExt) ? Path.GetExtension(src).ToLowerInvariant() : wantExt.ToLowerInvariant();
                string outPath = ResolveOutPath(src, ext, opt);
                double len = end - start;
                double fade = opt.Fade > 0.005 ? Math.Min(opt.Fade, len / 2.0) : 0;
                double fadeOutStart = Math.Max(0, len - fade);

                var sb = new StringBuilder();
                sb.AppendFormat(inv, "-hide_banner -nostdin -y -ss {0:0.###} -i \"{1}\" -t {2:0.###}", start, src, len);

                bool keepVideo = info.HasVideo && !opt.AudioOnly && ext != ".mp3" && ext != ".wav" && ext != ".m4a" && ext != ".ogg" && ext != ".opus" && ext != ".flac";
                bool keepAudio = info.HasAudio && !opt.NoAudio;

                if (!keepVideo) sb.Append(" -vn");
                if (!keepAudio) sb.Append(" -an");

                if (keepVideo && fade > 0.005)
                    sb.AppendFormat(inv, " -vf \"fade=t=in:st=0:d={0:0.###},fade=t=out:st={1:0.###}:d={0:0.###}\"", fade, fadeOutStart);

                if (keepAudio)
                {
                    var af = new List<string>();
                    if (opt.Volume <= 0.005) af.Add("volume=0");
                    else if (Math.Abs(opt.Volume - 1.0) > 0.005) af.Add("volume=" + opt.Volume.ToString("0.###", inv));
                    if (fade > 0.005)
                        af.Add(string.Format(inv, "afade=t=in:st=0:d={0:0.###},afade=t=out:st={1:0.###}:d={0:0.###}", fade, fadeOutStart));
                    if (af.Count > 0) sb.Append(" -af \"" + string.Join(",", af.ToArray()) + "\"");
                }

                if (ext == ".mp3") sb.Append(" -c:a libmp3lame -q:a 2");
                else if (ext == ".m4a") sb.Append(" -c:a aac -b:a 192k -movflags +faststart");
                else if (keepVideo && (ext == ".mp4" || ext == ".mov" || ext == ".m4v")) sb.Append(" -preset veryfast -pix_fmt yuv420p -movflags +faststart");

                sb.AppendFormat(" -map_metadata 0 \"{0}\"", outPath);

                var psi = new ProcessStartInfo(ff, sb.ToString());
                psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.RedirectStandardError = true;
                var rx = new Regex(@"time=(\d+):(\d+):(\d+(\.\d+)?)");
                using (var p = Process.Start(psi))
                using (ct.Register(() => { try { if (!p.HasExited) p.Kill(); } catch { } }))
                {
                    string line, last = "";
                    while ((line = p.StandardError.ReadLine()) != null)
                    {
                        last = line;
                        var m = rx.Match(line);
                        if (m.Success && progress != null)
                            progress(Math.Min(1, (int.Parse(m.Groups[1].Value) * 3600 + int.Parse(m.Groups[2].Value) * 60 + double.Parse(m.Groups[3].Value, inv)) / len));
                    }
                    p.WaitForExit();
                    if (ct.IsCancellationRequested)
                    {
                        try { File.Delete(outPath); } catch { }
                        ct.ThrowIfCancellationRequested();
                    }
                    if (p.ExitCode != 0 || !File.Exists(outPath) || new FileInfo(outPath).Length == 0)
                    {
                        try { File.Delete(outPath); } catch { }
                        throw new Exception("ffmpeg failed: " + last);
                    }
                }
                return outPath;
            }, ct);
        }

        // Pure C# 16-bit PCM WAV trimmer with exact volume & fade (works without ffmpeg.exe).
        public static Task<string> TrimWavNative(string src, double start, double end, TrimOptions opt, Action<double> progress, CancellationToken ct)
        {
            return Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                using (var fs = File.OpenRead(src))
                using (var br = new BinaryReader(fs))
                {
                    if (new string(br.ReadChars(4)) != "RIFF") throw new Exception("Not a RIFF WAV.");
                    br.ReadInt32();
                    if (new string(br.ReadChars(4)) != "WAVE") throw new Exception("Not a WAVE file.");

                    int audioFmt = 0, channels = 0, sampleRate = 0, bits = 0, blockAlign = 0;
                    long dataPos = -1, dataLen = 0;
                    while (fs.Position + 8 <= fs.Length)
                    {
                        string id = new string(br.ReadChars(4));
                        uint size = br.ReadUInt32();
                        long chunkStart = fs.Position;
                        long next = chunkStart + size + (size & 1);
                        if (id == "fmt " && size >= 16)
                        {
                            audioFmt = br.ReadInt16(); channels = br.ReadInt16();
                            sampleRate = br.ReadInt32(); br.ReadInt32();
                            blockAlign = br.ReadInt16(); bits = br.ReadInt16();
                            if (audioFmt == -2 && size >= 40)
                            {
                                br.ReadInt16(); br.ReadInt16(); br.ReadInt32();
                                audioFmt = br.ReadInt16();
                            }
                        }
                        else if (id == "data")
                        {
                            dataPos = chunkStart;
                            dataLen = Math.Min((long)size, fs.Length - chunkStart);
                            break;
                        }
                        if (next <= chunkStart || next > fs.Length) break;
                        fs.Position = next;
                    }
                    if (audioFmt != 1 || bits != 16 || dataPos < 0 || channels <= 0 || sampleRate <= 0)
                        throw new Exception("Only 16-bit PCM WAV supported natively.");

                    long totalFrames = dataLen / blockAlign;
                    long fStart = Math.Max(0, Math.Min(totalFrames, (long)Math.Round(start * sampleRate)));
                    long fEnd = Math.Max(fStart, Math.Min(totalFrames, (long)Math.Round(end * sampleRate)));
                    long outFrames = fEnd - fStart;
                    if (outFrames <= 0) throw new Exception("Selection is too short.");

                    string outPath = ResolveOutPath(src, ".wav", opt);
                    double gain = opt.Volume;
                    double lenSec = (double)outFrames / sampleRate;
                    long fadeFrames = opt.Fade > 0.005 ? (long)Math.Round(Math.Min(opt.Fade, lenSec / 2.0) * sampleRate) : 0;

                    try
                    {
                        using (var ofs = File.Create(outPath))
                        using (var bw = new BinaryWriter(ofs))
                        {
                            uint outDataBytes = (uint)(outFrames * blockAlign);
                            bw.Write(Encoding.ASCII.GetBytes("RIFF"));
                            bw.Write(36 + outDataBytes);
                            bw.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                            bw.Write(16);
                            bw.Write((short)1);
                            bw.Write((short)channels);
                            bw.Write(sampleRate);
                            bw.Write(sampleRate * blockAlign);
                            bw.Write((short)blockAlign);
                            bw.Write((short)16);
                            bw.Write(Encoding.ASCII.GetBytes("data"));
                            bw.Write(outDataBytes);

                            fs.Position = dataPos + fStart * blockAlign;
                            int chunkFrames = 8192;
                            byte[] buf = new byte[chunkFrames * blockAlign];
                            long done = 0;
                            while (done < outFrames)
                            {
                                ct.ThrowIfCancellationRequested();
                                int take = (int)Math.Min(chunkFrames, outFrames - done);
                                int read = fs.Read(buf, 0, take * blockAlign);
                                if (read <= 0) break;
                                int framesRead = read / blockAlign;
                                for (int f = 0; f < framesRead; f++)
                                {
                                    long idx = done + f;
                                    double mul = gain;
                                    if (fadeFrames > 0)
                                    {
                                        if (idx < fadeFrames) mul *= (double)idx / fadeFrames;
                                        else if (idx > outFrames - fadeFrames) mul *= (double)(outFrames - idx) / fadeFrames;
                                    }
                                    if (Math.Abs(mul - 1.0) > 0.0005)
                                    {
                                        int baseOff = f * blockAlign;
                                        for (int c = 0; c < channels; c++)
                                        {
                                            int off = baseOff + c * 2;
                                            short sample = (short)(buf[off] | (buf[off + 1] << 8));
                                            int scaled = (int)Math.Round(sample * mul);
                                            if (scaled > 32767) scaled = 32767;
                                            else if (scaled < -32768) scaled = -32768;
                                            buf[off] = (byte)(scaled & 0xFF);
                                            buf[off + 1] = (byte)((scaled >> 8) & 0xFF);
                                        }
                                    }
                                }
                                bw.Write(buf, 0, framesRead * blockAlign);
                                done += framesRead;
                                if (progress != null) progress((double)done / outFrames);
                            }
                        }
                        return outPath;
                    }
                    catch
                    {
                        try { File.Delete(outPath); } catch { }
                        throw;
                    }
                }
            }, ct);
        }
    }

    // ---------- Fast async waveform peak extraction ----------
    static class Waveform
    {
        const int Bins = 240;

        public static float[] Extract(string src, CancellationToken ct)
        {
            try
            {
                if (Path.GetExtension(src).Equals(".wav", StringComparison.OrdinalIgnoreCase))
                {
                    float[] w = ExtractWav(src, ct);
                    if (w != null) return w;
                }
                string ff = Trimmer.FindFfmpeg();
                if (ff != null) return ExtractFfmpeg(ff, src, ct);
            }
            catch { }
            return null;
        }

        static float[] ExtractWav(string src, CancellationToken ct)
        {
            using (var fs = File.OpenRead(src))
            using (var br = new BinaryReader(fs))
            {
                if (fs.Length < 44 || new string(br.ReadChars(4)) != "RIFF") return null;
                br.ReadInt32();
                if (new string(br.ReadChars(4)) != "WAVE") return null;

                int audioFmt = 0, channels = 0, bits = 0, blockAlign = 0;
                long dataPos = -1, dataLen = 0;
                while (fs.Position + 8 <= fs.Length)
                {
                    string id = new string(br.ReadChars(4));
                    uint size = br.ReadUInt32();
                    long chunkStart = fs.Position;
                    long next = chunkStart + size + (size & 1);
                    if (id == "fmt " && size >= 16)
                    {
                        audioFmt = br.ReadInt16(); channels = br.ReadInt16();
                        br.ReadInt32(); br.ReadInt32();
                        blockAlign = br.ReadInt16(); bits = br.ReadInt16();
                        if (audioFmt == -2 && size >= 40)
                        {
                            br.ReadInt16(); br.ReadInt16(); br.ReadInt32();
                            audioFmt = br.ReadInt16();
                        }
                    }
                    else if (id == "data") { dataPos = chunkStart; dataLen = Math.Min((long)size, fs.Length - chunkStart); break; }
                    if (next <= chunkStart || next > fs.Length) break;
                    fs.Position = next;
                }
                if (dataPos < 0 || blockAlign <= 0 || channels <= 0 || (audioFmt != 1 && audioFmt != 3)) return null;
                if (bits != 8 && bits != 16 && bits != 24 && bits != 32) return null;

                long totalFrames = dataLen / blockAlign;
                if (totalFrames <= 0) return null;

                float[] peaks = new float[Bins];
                byte[] buf = new byte[blockAlign * Math.Max(256, 8192 / blockAlign)];   // whole frames only
                fs.Position = dataPos;
                long frameIdx = 0;
                int step = (int)Math.Max(1, totalFrames / 60000);
                while (frameIdx < totalFrames)
                {
                    if (ct.IsCancellationRequested) return null;
                    int read = fs.Read(buf, 0, (int)Math.Min(buf.Length, (totalFrames - frameIdx) * blockAlign));
                    int frames = read / blockAlign;
                    if (frames <= 0) break;
                    for (int f = 0; f < frames; f += step)
                    {
                        int bin = (int)((frameIdx + f) * Bins / totalFrames);
                        if (bin >= Bins) bin = Bins - 1;
                        int off = f * blockAlign;
                        float amp = 0;
                        if (audioFmt == 1 && bits == 16) amp = Math.Abs((short)(buf[off] | (buf[off + 1] << 8))) / 32768f;
                        else if (audioFmt == 1 && bits == 8) amp = Math.Abs(buf[off] - 128) / 128f;
                        else if (audioFmt == 1 && bits == 24)
                        {
                            int s24 = buf[off] | (buf[off + 1] << 8) | (buf[off + 2] << 16);
                            if ((s24 & 0x800000) != 0) s24 |= unchecked((int)0xFF000000);
                            amp = Math.Abs(s24) / 8388608f;
                        }
                        else if (audioFmt == 3 && bits == 32) amp = Math.Min(1f, Math.Abs(BitConverter.ToSingle(buf, off)));
                        if (amp > peaks[bin]) peaks[bin] = amp;
                    }
                    frameIdx += frames;
                }
                return Normalize(peaks);
            }
        }

        static float[] ExtractFfmpeg(string ff, string src, CancellationToken ct)
        {
            // 1 kHz mono PCM + skip video/subtitles/data for fast low-memory peak extraction
            var psi = new ProcessStartInfo(ff, "-v error -nostdin -i \"" + src + "\" -vn -sn -dn -ac 1 -ar 1000 -f s16le -");
            psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
            var chunks = new List<float>(2048);
            using (var p = Process.Start(psi))
            using (ct.Register(() => { try { if (!p.HasExited) p.Kill(); } catch { } }))
            {
                var errTask = p.StandardError.ReadToEndAsync();
                byte[] buf = new byte[4096];
                var stream = p.StandardOutput.BaseStream;
                int n;
                const int subBlock = 32;
                int carry = 0;
                float curMax = 0;
                while ((n = stream.Read(buf, 0, buf.Length)) > 0)
                {
                    if (ct.IsCancellationRequested) return null;
                    int samples = n / 2;
                    for (int i = 0; i < samples; i++)
                    {
                        short s = (short)(buf[i * 2] | (buf[i * 2 + 1] << 8));
                        float a = Math.Abs(s) / 32768f;
                        if (a > curMax) curMax = a;
                        carry++;
                        if (carry >= subBlock) { chunks.Add(curMax); curMax = 0; carry = 0; }
                    }
                }
                if (carry > 0) chunks.Add(curMax);
                p.WaitForExit();
                if (ct.IsCancellationRequested || chunks.Count == 0) return null;
            }
            float[] peaks = new float[Bins];
            for (int b = 0; b < Bins; b++)
            {
                int i0 = (int)((long)b * chunks.Count / Bins);
                int i1 = Math.Max(i0 + 1, (int)((long)(b + 1) * chunks.Count / Bins));
                float mx = 0;
                for (int i = i0; i < i1 && i < chunks.Count; i++) if (chunks[i] > mx) mx = chunks[i];
                peaks[b] = mx;
            }
            return Normalize(peaks);
        }

        static float[] Normalize(float[] peaks)
        {
            float max = 0;
            for (int i = 0; i < peaks.Length; i++) if (peaks[i] > max) max = peaks[i];
            if (max < 0.001f) return null;
            for (int i = 0; i < peaks.Length; i++) peaks[i] = peaks[i] / max;
            return peaks;
        }
    }

    // ---------- Install / context menu (current user only, no admin) ----------
    static class Setup
    {
        public static readonly string[] Exts = {
            ".mp3", ".wav", ".m4a", ".aac", ".flac", ".ogg", ".opus", ".wma",
            ".mp4", ".m4v", ".mov", ".mkv", ".webm", ".avi", ".wmv", ".3gp" };
        const string Verb = @"\shell\EasyCutter";
        const string UninstKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\EasyCutter";

        public static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "EasyCutter"); } }
        public static string Exe { get { return Path.Combine(Dir, "EasyCutter.exe"); } }

        [DllImport("shell32.dll")] static extern void SHChangeNotify(int e, int f, IntPtr a, IntPtr b);

        public static void Install()
        {
            string self = Process.GetCurrentProcess().MainModule.FileName;
            Directory.CreateDirectory(Dir);
            if (!string.Equals(Path.GetFullPath(self), Path.GetFullPath(Exe), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(self, Exe, true);
                string ff = Path.Combine(Path.GetDirectoryName(self), "ffmpeg.exe");
                if (File.Exists(ff)) File.Copy(ff, Path.Combine(Dir, "ffmpeg.exe"), true);
            }
            foreach (string ext in Exts)
            {
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\SystemFileAssociations\" + ext + Verb))
                {
                    k.SetValue("MUIVerb", "Trim File");
                    k.SetValue("Icon", "\"" + Exe + "\",0");
                    using (var c = k.CreateSubKey("command")) c.SetValue("", "\"" + Exe + "\" \"%1\"");
                }
            }
            using (var k = Registry.CurrentUser.CreateSubKey(UninstKey))
            {
                k.SetValue("DisplayName", "EasyCutter");
                k.SetValue("DisplayVersion", App.Version);
                k.SetValue("DisplayIcon", "\"" + Exe + "\",0");
                k.SetValue("InstallLocation", Dir);
                k.SetValue("UninstallString", "\"" + Exe + "\" --uninstall");
                k.SetValue("NoModify", 1); k.SetValue("NoRepair", 1);
            }
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }

        public static bool Installed()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\SystemFileAssociations\.mp3" + Verb)) return k != null && File.Exists(Exe);
        }

        public static void Uninstall(bool removeFiles)
        {
            foreach (string ext in Exts)
                Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\SystemFileAssociations\" + ext + Verb, false);
            Registry.CurrentUser.DeleteSubKeyTree(UninstKey, false);
            Registry.CurrentUser.DeleteSubKeyTree(Prefs.KeyPath, false);
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
            if (removeFiles && Directory.Exists(Dir))
            {
                var psi = new ProcessStartInfo("cmd.exe", "/c timeout /t 2 /nobreak >nul & rmdir /s /q \"" + Dir + "\"");
                psi.CreateNoWindow = true; psi.UseShellExecute = false;
                Process.Start(psi);
            }
        }
    }

    // ---------- Crisp monochrome vector speaker icon (frozen geometry, zero repaint allocs) ----------
    class SpeakerIcon : FrameworkElement
    {
        public int Level = 2; // 0 = muted, 1 = low, 2 = high
        public Brush IconBrush = Brushes.White;
        Pen cachedPen;

        static readonly StreamGeometry Cone = BuildCone();
        static readonly StreamGeometry Arc1 = BuildArc(11.2, 5.3, 10.7, 3.6);
        static readonly StreamGeometry Arc2 = BuildArc(13.6, 3.3, 12.7, 6.2);

        static StreamGeometry BuildCone()
        {
            var geo = new StreamGeometry();
            using (var g = geo.Open())
            {
                g.BeginFigure(new Point(1.5, 5.5), true, true);
                g.LineTo(new Point(4.8, 5.5), false, false);
                g.LineTo(new Point(8.5, 2.5), false, false);
                g.LineTo(new Point(8.5, 13.5), false, false);
                g.LineTo(new Point(4.8, 10.5), false, false);
                g.LineTo(new Point(1.5, 10.5), false, false);
            }
            geo.Freeze();
            return geo;
        }

        static StreamGeometry BuildArc(double x, double y1, double y2, double r)
        {
            var geo = new StreamGeometry();
            using (var g = geo.Open())
            {
                g.BeginFigure(new Point(x, y1), false, false);
                g.ArcTo(new Point(x, y2), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
            }
            geo.Freeze();
            return geo;
        }

        public SpeakerIcon() { Width = 18; Height = 16; IsHitTestVisible = false; VerticalAlignment = VerticalAlignment.Center; UpdatePen(); }

        void UpdatePen()
        {
            cachedPen = new Pen(IconBrush, 1.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            cachedPen.Freeze();
        }

        public void Set(int level, Brush brush)
        {
            if (Level == level && IconBrush == brush) return;
            Level = level;
            if (IconBrush != brush) { IconBrush = brush; UpdatePen(); }
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawGeometry(IconBrush, null, Cone);
            if (Level == 0)
            {
                dc.DrawLine(cachedPen, new Point(11.5, 5.5), new Point(16, 10.5));
                dc.DrawLine(cachedPen, new Point(16, 5.5), new Point(11.5, 10.5));
            }
            else
            {
                dc.DrawGeometry(null, cachedPen, Arc1);
                if (Level >= 2) dc.DrawGeometry(null, cachedPen, Arc2);
            }
        }
    }

    // ---------- Custom minimal slider (volume / export gain) ----------
    class MiniSlider : FrameworkElement
    {
        public double Min = 0, Max = 1, Value = 1, DefaultValue = 1;
        public double SnapValue = double.NaN, SnapThreshold = 0.08, WheelStep = 0.05;
        public Brush FillBrush = Brushes.White;
        public event Action<double> ValueChanged;
        public event Action DragStarted;

        bool dragging, hover;
        const double Pad = 7;

        public MiniSlider(double width)
        {
            Width = width; Height = 24; Cursor = Cursors.Hand; Focusable = false;
            VerticalAlignment = VerticalAlignment.Center;
        }

        double X(double v) { return Pad + Math.Max(1, ActualWidth - 2 * Pad) * ((v - Min) / Math.Max(0.0001, Max - Min)); }
        double V(double x) { double r = (x - Pad) / Math.Max(1, ActualWidth - 2 * Pad); return App.Clamp(Min + r * (Max - Min), Min, Max); }

        public void SetValue(double v)
        {
            Value = App.Clamp(v, Min, Max);
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight, cy = h / 2;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            dc.DrawRoundedRectangle(App.Line, null, new Rect(Pad, cy - 2, Math.Max(0, w - 2 * Pad), 4), 2, 2);
            if (!double.IsNaN(SnapValue) && SnapValue > Min && SnapValue < Max)
            {
                double sx = X(SnapValue);
                dc.DrawRectangle(App.Muted, null, new Rect(sx - 0.75, cy - 5, 1.5, 10));
            }
            double vx = X(Value);
            dc.DrawRoundedRectangle(FillBrush, null, new Rect(Pad, cy - 2, Math.Max(0, vx - Pad), 4), 2, 2);
            double r = (hover || dragging) ? 6.2 : 5.0;
            dc.DrawEllipse(FillBrush, null, new Point(vx, cy), r, r);
        }

        protected override void OnMouseEnter(MouseEventArgs e) { hover = true; InvalidateVisual(); }
        protected override void OnMouseLeave(MouseEventArgs e) { hover = false; InvalidateVisual(); }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (e.ClickCount == 2)
            {
                if (DragStarted != null) DragStarted();
                Apply(DefaultValue);
                return;
            }
            if (DragStarted != null) DragStarted();
            CaptureMouse();
            Press(e.GetPosition(this).X);
        }

        protected override void OnMouseMove(MouseEventArgs e) { if (dragging) Move(e.GetPosition(this).X); }

        protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); if (dragging) Release(); }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            Release();
            ReleaseMouseCapture();
            e.Handled = true;
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            e.Handled = true;
            if (DragStarted != null) DragStarted();
            double delta = e.Delta > 0 ? WheelStep : -WheelStep;
            double nv = App.Clamp(Math.Round((Value + delta) / WheelStep) * WheelStep, Min, Max);
            Apply(nv);
        }

        internal void Press(double x) { dragging = true; Move(x); }
        internal void Release() { dragging = false; InvalidateVisual(); }
        internal void Move(double x)
        {
            double v = V(x);
            if (!double.IsNaN(SnapValue) && Math.Abs(v - SnapValue) <= SnapThreshold) v = SnapValue;
            Apply(v);
        }

        void Apply(double v)
        {
            v = App.Clamp(v, Min, Max);
            if (Math.Abs(v - Value) < 0.0001) { InvalidateVisual(); return; }
            Value = v;
            InvalidateVisual();
            if (ValueChanged != null) ValueChanged(Value);
        }
    }

    // ---------- Timeline: waveform, zoom/pan, hover pill, slide selection, snap ----------
    class Timeline : FrameworkElement
    {
        public double Duration = 1, Start, End = 1, Pos;
        public float[] Peaks;
        public event Action<double> Seek;
        public event Action Changed;
        public event Action DragStarted;
        public event Action ZoomChanged;

        int drag;          // 0 none, 1 start, 2 end, 3 playhead, 4 slide selection, 5 pan viewport
        double zoom = 1.0; // 1..40
        double viewStart;
        double snapAnchor = double.NaN;
        double slideAnchorT, slideOrigStart, slideOrigEnd;
        double panAnchorX, panOrigViewStart;
        double hoverX = -1;
        bool hovering;
        int hoverHit;

        // Cached track clip geometry (rebuilt only on resize)
        RectangleGeometry cachedClip;
        double cachedW = -1, cachedH = -1;

        const double Pad = 12;
        const double RulerH = 20;
        const double ScrollH = 10;
        static readonly Brush Sel = App.Freeze(new SolidColorBrush(Color.FromArgb(0x36, App.AccentColor.R, App.AccentColor.G, App.AccentColor.B)));
        static readonly Brush WaveOut = App.Freeze(new SolidColorBrush(Color.FromRgb(0x36, 0x36, 0x36)));
        static readonly Brush WaveIn = App.Freeze(new SolidColorBrush(Color.FromArgb(0xB8, App.AccentColor.R, App.AccentColor.G, App.AccentColor.B)));
        static readonly Brush HandleHot = App.Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xDF, 0x4D)));
        static readonly Brush Grip = App.Freeze(new SolidColorBrush(Color.FromArgb(0x90, 0x0B, 0x0B, 0x0B)));
        static readonly Pen EdgePen = MakePen(App.Accent, 2);
        static readonly Pen TickPen = MakePen(App.Subtle, 1);
        static readonly Pen PillPen = MakePen(App.Line, 1);
        static readonly Pen PillHotPen = MakePen(App.Accent, 1);
        static readonly Typeface Font = new Typeface(new FontFamily("Consolas, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        static readonly Typeface RulerFont = new Typeface(new FontFamily("Consolas, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        static Pen MakePen(Brush b, double t) { var p = new Pen(b, t); p.Freeze(); return p; }

        public Timeline() { Height = 78; Cursor = Cursors.Hand; Focusable = false; }

        public double Zoom { get { return zoom; } }
        public double ViewSpan { get { return Math.Max(0.05, Duration / Math.Max(1.0, zoom)); } }
        public double ViewStart { get { return App.Clamp(viewStart, 0, Math.Max(0, Duration - ViewSpan)); } }
        public double ViewEnd { get { return Math.Min(Duration, ViewStart + ViewSpan); } }

        double TrackW { get { return Math.Max(1, ActualWidth - 2 * Pad); } }
        double X(double t) { return Pad + TrackW * ((t - ViewStart) / Math.Max(0.0001, ViewSpan)); }
        double T(double x) { double v = ViewStart + ((x - Pad) / TrackW) * ViewSpan; return App.Clamp(v, 0, Duration); }

        public void ResetZoom()
        {
            zoom = 1.0; viewStart = 0;
            InvalidateVisual();
            if (ZoomChanged != null) ZoomChanged();
        }

        public void ZoomAt(double factor, double anchorX)
        {
            if (Duration <= 0.1) return;
            double anchorT = T(anchorX);
            double frac = App.Clamp((anchorX - Pad) / TrackW, 0, 1);
            double maxZoom = Math.Max(1.0, Math.Min(40.0, Duration / 0.5));
            zoom = App.Clamp(zoom * factor, 1.0, maxZoom);
            double span = ViewSpan;
            viewStart = App.Clamp(anchorT - frac * span, 0, Math.Max(0, Duration - span));
            InvalidateVisual();
            if (ZoomChanged != null) ZoomChanged();
        }

        public void PanBySeconds(double deltaSec)
        {
            if (zoom <= 1.001) return;
            viewStart = App.Clamp(ViewStart + deltaSec, 0, Math.Max(0, Duration - ViewSpan));
            InvalidateVisual();
        }

        public void EnsureVisible(double t)
        {
            if (zoom <= 1.001) return;
            double vs = ViewStart, ve = ViewEnd;
            if (t < vs || t > ve)
            {
                viewStart = App.Clamp(t - ViewSpan * 0.2, 0, Math.Max(0, Duration - ViewSpan));
                InvalidateVisual();
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            double top = RulerH, th = Math.Max(20, h - RulerH - ScrollH);
            double bot = top + th;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));

            var trackRect = new Rect(Pad, top, Math.Max(0, w - 2 * Pad), th);
            if (cachedClip == null || Math.Abs(cachedW - w) > 0.5 || Math.Abs(cachedH - h) > 0.5)
            {
                cachedClip = new RectangleGeometry(trackRect, 6, 6);
                cachedClip.Freeze();
                cachedW = w; cachedH = h;
            }
            dc.DrawRoundedRectangle(App.Panel, null, trackRect, 6, 6);

            // Ruler ticks + edge time labels when not hovering/dragging
            DrawTicks(dc, top);
            bool showPill = hovering || drag == 1 || drag == 2 || drag == 3 || drag == 4;
            if (!showPill && Duration > 0.1) DrawEdgeTimes(dc, w);

            // Clipped track contents: waveform + selection + dim outside
            dc.PushClip(cachedClip);
            double xs = X(Start), xe = X(End);

            if (Peaks != null && Peaks.Length > 0 && Duration > 0)
            {
                double midY = top + th / 2.0;
                double maxHalf = th * 0.40;
                double vs = ViewStart, ve = ViewEnd;
                int i0 = Math.Max(0, (int)Math.Floor((vs / Duration) * Peaks.Length));
                int i1 = Math.Min(Peaks.Length - 1, (int)Math.Ceiling((ve / Duration) * Peaks.Length));
                double barSpan = (TrackW / Peaks.Length) * zoom;
                double bw = App.Clamp(barSpan * 0.65, 1.4, 4.5);
                for (int i = i0; i <= i1; i++)
                {
                    double bt = (i + 0.5) * Duration / Peaks.Length;
                    double bx = X(bt);
                    double bh = Math.Max(2, Peaks[i] * maxHalf);
                    Brush wb = (bt >= Start && bt <= End) ? WaveIn : WaveOut;
                    dc.DrawRoundedRectangle(wb, null, new Rect(bx - bw / 2, midY - bh, bw, bh * 2), 1, 1);
                }
            }

            if (xs > Pad) dc.DrawRectangle(App.DimOverlay, null, new Rect(Pad, top, Math.Max(0, Math.Min(w - Pad, xs) - Pad), th));
            if (xe < w - Pad) dc.DrawRectangle(App.DimOverlay, null, new Rect(Math.Max(Pad, xe), top, Math.Max(0, (w - Pad) - Math.Max(Pad, xe)), th));
            double sx1 = App.Clamp(xs, Pad, w - Pad), sx2 = App.Clamp(xe, Pad, w - Pad);
            if (sx2 > sx1)
            {
                dc.DrawRectangle(Sel, null, new Rect(sx1, top, sx2 - sx1, th));
                dc.DrawLine(EdgePen, new Point(sx1, top + 1), new Point(sx2, top + 1));
                dc.DrawLine(EdgePen, new Point(sx1, bot - 1), new Point(sx2, bot - 1));
            }
            dc.Pop();

            // Comfortable 14px handles
            DrawHandle(dc, xs, top - 3, th + 6, hoverHit == 1 || drag == 1);
            DrawHandle(dc, xe, top - 3, th + 6, hoverHit == 2 || drag == 2);

            // Snap guide line while dragging handle near saved playhead
            if ((drag == 1 || drag == 2) && !double.IsNaN(snapAnchor))
            {
                double xa = X(snapAnchor);
                if (xa >= Pad && xa <= w - Pad)
                    dc.DrawLine(TickPen, new Point(xa, top), new Point(xa, bot));
            }

            // Playhead
            double xp = X(Pos);
            if (xp >= Pad - 2 && xp <= w - Pad + 2)
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(xp - 1, top - 1, 2, th + 2));
                dc.DrawEllipse(Brushes.White, null, new Point(xp, top - 1), 3.4, 3.4);
            }

            // Mini scrollbar when zoomed in
            if (zoom > 1.01 && Duration > 0)
            {
                double sy = bot + 4;
                dc.DrawRoundedRectangle(App.Panel, null, new Rect(Pad, sy, TrackW, 4), 2, 2);
                double bx = Pad + TrackW * (ViewStart / Duration);
                double bw = Math.Max(18, TrackW * (ViewSpan / Duration));
                dc.DrawRoundedRectangle(App.Muted, null, new Rect(bx, sy, Math.Min(bw, Pad + TrackW - bx), 4), 2, 2);
            }

            // Hover / drag time pill in top ruler area
            if (showPill)
            {
                string label;
                double px;
                bool accent = drag == 1 || drag == 2 || drag == 4;
                if (drag == 1) { label = "In " + App.Fmt(Start) + "  (" + (End - Start).ToString("0.00", CultureInfo.InvariantCulture) + "s)"; px = xs; }
                else if (drag == 2) { label = "Out " + App.Fmt(End) + "  (" + (End - Start).ToString("0.00", CultureInfo.InvariantCulture) + "s)"; px = xe; }
                else if (drag == 4) { label = App.Fmt(Start) + " → " + App.Fmt(End); px = (xs + xe) / 2; }
                else if (drag == 3) { label = App.Fmt(Pos); px = xp; }
                else { label = App.Fmt(T(hoverX)); px = hoverX; }
                DrawPill(dc, label, px, accent);
            }
        }

        void DrawEdgeTimes(DrawingContext dc, double w)
        {
            double ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var leftT = new FormattedText(App.FmtShort(ViewStart), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, RulerFont, 10, App.Subtle, ppd);
            var rightT = new FormattedText(App.FmtShort(ViewEnd), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, RulerFont, 10, App.Subtle, ppd);
            dc.DrawText(leftT, new Point(Pad, 2));
            dc.DrawText(rightT, new Point(Math.Max(Pad, w - Pad - rightT.Width), 2));
        }

        void DrawHandle(DrawingContext dc, double cx, double y, double h, bool hot)
        {
            if (cx < Pad - 12 || cx > ActualWidth - Pad + 12) return;
            dc.DrawRoundedRectangle(hot ? HandleHot : App.Accent, null, new Rect(cx - 7, y, 14, h), 4.5, 4.5);
            double gy = y + h / 2 - 7;
            dc.DrawRectangle(Grip, null, new Rect(cx - 2.2, gy, 1.5, 14));
            dc.DrawRectangle(Grip, null, new Rect(cx + 0.8, gy, 1.5, 14));
        }

        void DrawTicks(DrawingContext dc, double trackTop)
        {
            double span = ViewSpan;
            if (span <= 0) return;
            double[] steps = { 0.1, 0.25, 0.5, 1, 2, 5, 10, 15, 30, 60, 120, 300, 600, 1800, 3600 };
            double step = steps[steps.Length - 1];
            double target = span / Math.Max(3, TrackW / 70.0);
            for (int i = 0; i < steps.Length; i++) if (steps[i] >= target) { step = steps[i]; break; }

            double t0 = Math.Ceiling(ViewStart / step) * step;
            for (double t = t0; t <= ViewEnd + 0.0001; t += step)
            {
                double x = X(t);
                if (x < Pad + 28 || x > ActualWidth - Pad - 28) continue;
                dc.DrawLine(TickPen, new Point(x, trackTop - 5), new Point(x, trackTop - 1));
            }
        }

        void DrawPill(DrawingContext dc, string text, double cx, bool accent)
        {
            double ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Font, 11, accent ? App.Accent : Brushes.White, ppd);
            double pw = ft.Width + 12, ph = 17;
            double left = App.Clamp(cx - pw / 2, 2, Math.Max(2, ActualWidth - pw - 2));
            dc.DrawRoundedRectangle(App.Surface, accent ? PillHotPen : PillPen, new Rect(left, 0, pw, ph), 5, 5);
            dc.DrawText(ft, new Point(left + 6, 1.5));
        }

        int Hit(double x, double y, bool alt)
        {
            double top = RulerH, bot = Math.Max(top + 20, ActualHeight - ScrollH);
            if (zoom > 1.01 && y > bot) return 5;
            double xs = X(Start), xe = X(End);
            double ds = Math.Abs(x - xs), de = Math.Abs(x - xe);
            if (Math.Min(ds, de) <= 13)
            {
                if (ds < de) return 1;
                if (de < ds) return 2;
                return x <= xs ? 1 : 2;
            }
            bool insideSel = x > xs + 10 && x < xe - 10;
            bool onEdge = Math.Abs(y - top) <= 6 || Math.Abs(y - bot) <= 6;
            if (insideSel && (alt || onEdge)) return 4;
            return 3;
        }

        protected override void OnMouseEnter(MouseEventArgs e) { hovering = true; hoverX = e.GetPosition(this).X; InvalidateVisual(); }
        protected override void OnMouseLeave(MouseEventArgs e) { hovering = false; hoverHit = 0; InvalidateVisual(); }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Middle && zoom > 1.01)
            {
                CaptureMouse();
                drag = 5;
                panAnchorX = e.GetPosition(this).X;
                panOrigViewStart = ViewStart;
                Cursor = Cursors.SizeAll;
                e.Handled = true;
            }
        }

        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Middle && drag == 5)
            {
                Release(); ReleaseMouseCapture(); e.Handled = true;
            }
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            var pt = e.GetPosition(this);
            bool alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
            // Double-click a handle to snap it right to the current playhead.
            if (e.ClickCount == 2)
            {
                int h = Hit(pt.X, pt.Y, alt);
                if (h == 1 || h == 2)
                {
                    if (DragStarted != null) DragStarted();
                    if (h == 1) Start = App.Clamp(Pos, 0, Math.Max(0, End - 0.05));
                    else End = App.Clamp(Pos, Math.Min(Duration, Start + 0.05), Duration);
                    if (Changed != null) Changed();
                    InvalidateVisual();
                    e.Handled = true;
                    return;
                }
            }
            CaptureMouse();
            Press(pt.X, pt.Y, alt);
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var pt = e.GetPosition(this);
            hoverX = pt.X;
            if (drag == 0)
            {
                bool alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
                hoverHit = Hit(pt.X, pt.Y, alt);
                Cursor = (hoverHit == 1 || hoverHit == 2) ? Cursors.SizeWE : (hoverHit == 4 || hoverHit == 5 ? Cursors.SizeAll : Cursors.Hand);
                InvalidateVisual();
                return;
            }
            bool snap = (Keyboard.Modifiers & ModifierKeys.Shift) == 0;
            Move(pt.X, snap);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { Release(); ReleaseMouseCapture(); }

        protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); if (drag != 0) Release(); }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            e.Handled = true;
            double factor = e.Delta > 0 ? 1.35 : (1.0 / 1.35);
            ZoomAt(factor, e.GetPosition(this).X);
        }

        // Pointer logic, separate from WPF events so tests can drive it.
        internal void Press(double x) { Press(x, RulerH + 18, false); }
        internal void Press(double x, double y, bool alt)
        {
            drag = Hit(x, y, alt);
            if (drag == 1 || drag == 2 || drag == 4) { if (DragStarted != null) DragStarted(); }
            if (drag == 1 || drag == 2) snapAnchor = Pos;
            else snapAnchor = double.NaN;
            if (drag == 4) { slideAnchorT = T(x); slideOrigStart = Start; slideOrigEnd = End; InvalidateVisual(); return; }
            if (drag == 5) { panAnchorX = x; panOrigViewStart = ViewStart; Cursor = Cursors.SizeAll; return; }
            Move(x, false);
        }

        internal void Release() { drag = 0; snapAnchor = double.NaN; Cursor = Cursors.Hand; InvalidateVisual(); }

        internal void Move(double x) { Move(x, false); }
        internal void Move(double x, bool snapToPlayhead)
        {
            if (drag == 5)
            {
                double dt = -(x - panAnchorX) / TrackW * ViewSpan;
                viewStart = App.Clamp(panOrigViewStart + dt, 0, Math.Max(0, Duration - ViewSpan));
                InvalidateVisual();
                return;
            }
            if (drag == 4)
            {
                double dt = T(x) - slideAnchorT;
                double span = slideOrigEnd - slideOrigStart;
                double ns = App.Clamp(slideOrigStart + dt, 0, Math.Max(0, Duration - span));
                Start = ns;
                End = Math.Min(Duration, ns + span);
                Pos = App.Clamp(Pos, Start, End);
                if (Changed != null) Changed();
                if (Seek != null) Seek(Start);
                InvalidateVisual();
                return;
            }
            double t = T(x);
            if (snapToPlayhead && (drag == 1 || drag == 2) && !double.IsNaN(snapAnchor) && Math.Abs(x - X(snapAnchor)) <= 6) t = snapAnchor;
            if (drag == 1) { Start = Math.Min(t, End - 0.05); if (Start < 0) Start = 0; t = Start; }
            else if (drag == 2) { End = Math.Max(t, Start + 0.05); if (End > Duration) End = Duration; t = End; }
            if (drag == 1 || drag == 2) { if (Changed != null) Changed(); }
            Pos = t;
            if (Seek != null) Seek(t);
            InvalidateVisual();
        }
    }

    // ---------- Undo snapshot ----------
    struct EditState
    {
        public double Start, End, ClipVol, Fade;
        public int OutputMode;
    }

    // ---------- Editor ----------
    class EditorWindow : Window
    {
        string src;
        readonly MediaPlayer me = new MediaPlayer();   // MediaElement never opens audio-only files
        readonly Border video = new Border { Visibility = Visibility.Hidden };
        readonly Timeline tl = new Timeline();
        readonly TextBlock stageName, stageSub, infoBadge, playIcon, startLbl, endLbl, durLbl, sizeLbl, clipVolLbl, hudText, statusMain;
        readonly Border optionsPill, optionsDrawer, loopPill, speedPill, muteBtn, clipMuteBtn, fadePill, outPill, resetPill, saveAsPill, saveBtn, zoomPill, infoPill, hudBadge, dropOverlay, helpOverlay, progTrack, progFill;
        readonly SpeakerIcon prevVolIcon = new SpeakerIcon(), clipVolIcon = new SpeakerIcon();
        readonly StackPanel statusActions, topRight;
        readonly MiniSlider prevVolSlider, clipVolSlider;
        readonly Grid stage = new Grid();
        readonly TextBox inlineBox;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        readonly DispatcherTimer hudTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(950) };

        bool playing, busy, broken, canPreview, muted, loop, hasVideo, editingTime, ffmpegPresent, optionsOpen;
        FrameworkElement stageAudio;
        double previewVol = 0.85, clipVol = 1.0, fadeSec = 0.0, lastTickPos = -1;
        int speedIdx = 2;   // 1.0x
        int outputMode = 0; // Video: 0=Original, 1=Audio only, 2=Mute video; Audio: 0=Original, 1..N=targets
        int editTarget = 0; // 1=Start, 2=End, 3=Duration
        long fileBytes;
        string lastSaved;
        Process workerProc;
        bool workerCanceled;
        CancellationTokenSource waveCts;

        const double DrawerExtraHeight = 52;
        static readonly double[] Speeds = { 0.5, 0.75, 1.0, 1.5, 2.0 };
        static readonly double[] Fades = { 0.0, 0.5, 1.0, 2.0 };
        readonly List<EditState> undo = new List<EditState>();
        readonly List<EditState> redo = new List<EditState>();

        public EditorWindow(string file)
        {
            ffmpegPresent = Trimmer.FindFfmpeg() != null;
            previewVol = Prefs.PreviewVolume;
            muted = Prefs.Muted;
            loop = Prefs.Loop;

            Width = 780; Height = 295; MinWidth = 680; MinHeight = 260;
            Background = App.Bg; FontFamily = new FontFamily("Segoe UI");
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            AllowDrop = true;
            App.DarkTitle(this);

            var outer = new Grid();
            var root = new Grid { Margin = new Thickness(16, 14, 16, 12) };
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 0: stage
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });                       // 1: timeline
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });                       // 2: clean main bar
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });                       // 3: collapsible options drawer
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });                       // 4: progress + status bar

            // ---- Stage (video or clean audio card, subtle hover controls, HUD) ----
            var audioCenter = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(24, 0, 24, 0) };
            stageName = App.Text("", 18, Brushes.White);
            stageName.HorizontalAlignment = HorizontalAlignment.Center; stageName.FontWeight = FontWeights.SemiBold;
            stageSub = App.Text("", 12, App.Muted);
            stageSub.HorizontalAlignment = HorizontalAlignment.Center; stageSub.Margin = new Thickness(0, 4, 0, 0);
            audioCenter.Children.Add(stageName);
            audioCenter.Children.Add(stageSub);
            stage.Children.Add(audioCenter);
            stageAudio = audioCenter;
            stage.Children.Add(video);
            stage.Background = Brushes.Black;
            stage.Cursor = Cursors.Hand;
            stage.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount == 2) WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                else Toggle();
            };

            infoBadge = App.Text("", 11.5, App.Muted);
            infoPill = new Border { Background = App.BadgeBg, CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(10), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Child = infoBadge, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
            stage.Children.Add(infoPill);

            topRight = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(10), Opacity = 0.55 };
            var openMini = App.Pill("Open", OpenAnotherFile, null, "Open another file (Ctrl+O)");
            openMini.Background = App.BadgeBg; openMini.Padding = new Thickness(9, 3, 9, 3);
            var helpMini = App.Pill("?", ToggleHelp, null, "Keyboard shortcuts (F1)");
            helpMini.Background = App.BadgeBg; helpMini.Padding = new Thickness(8, 3, 8, 3); helpMini.Margin = new Thickness(6, 0, 0, 0);
            topRight.Children.Add(openMini);
            topRight.Children.Add(helpMini);
            stage.Children.Add(topRight);
            stage.MouseEnter += delegate { topRight.Opacity = 1.0; };
            stage.MouseLeave += delegate { topRight.Opacity = 0.55; };

            hudText = App.Text("", 13, Brushes.White); hudText.FontWeight = FontWeights.SemiBold;
            hudBadge = new Border { Background = App.BadgeBg, BorderBrush = App.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 5, 12, 5), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 10), Child = hudText, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
            stage.Children.Add(hudBadge);

            zoomPill = App.Pill("1×", () => { tl.ResetZoom(); ShowHud("Zoom 1×"); }, null, "Reset timeline zoom (Ctrl+0)");
            zoomPill.Background = App.BadgeBg;
            zoomPill.HorizontalAlignment = HorizontalAlignment.Right;
            zoomPill.VerticalAlignment = VerticalAlignment.Bottom;
            zoomPill.Padding = new Thickness(8, 3, 8, 3);
            zoomPill.Margin = new Thickness(10);
            zoomPill.Visibility = Visibility.Collapsed;
            stage.Children.Add(zoomPill);

            var stageBorder = new Border { CornerRadius = new CornerRadius(10), Background = Brushes.Black, Child = stage, ClipToBounds = true };
            root.Children.Add(stageBorder);

            // ---- Timeline ----
            tl.Margin = new Thickness(0, 10, 0, 4);
            Grid.SetRow(tl, 1);
            root.Children.Add(tl);

            // ---- Main Control Bar (clean, calm: Play · Timecodes · Listening Vol · Options · Save trim) ----
            var mainBar = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            mainBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            mainBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            mainBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var playBtn = App.Button("▶", App.Panel, Brushes.White, Toggle, "Play / Pause (Space)");
            playIcon = (TextBlock)playBtn.Child; playBtn.Width = 46; playBtn.Padding = new Thickness(0, 7, 0, 7);
            mainBar.Children.Add(playBtn);

            var timePanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 10, 0) };
            startLbl = MakeTimeLabel("Start time — click to type exact timestamp", () => BeginInlineEdit(1));
            var arrowLbl = App.Text(" → ", 13.5, App.Muted); arrowLbl.FontFamily = new FontFamily("Consolas, Segoe UI");
            endLbl = MakeTimeLabel("End time — click to type exact timestamp", () => BeginInlineEdit(2));
            durLbl = MakeTimeLabel("Selection length — click to type exact duration", () => BeginInlineEdit(3));
            durLbl.Foreground = App.Accent; durLbl.Margin = new Thickness(10, 0, 0, 0);
            sizeLbl = App.Text("", 12, App.Muted); sizeLbl.Margin = new Thickness(8, 0, 0, 0);
            inlineBox = new TextBox
            {
                Width = 86, Height = 24, FontSize = 13, FontFamily = new FontFamily("Consolas, Segoe UI"),
                Background = App.Surface, Foreground = App.Accent, CaretBrush = App.Accent,
                BorderBrush = App.Accent, BorderThickness = new Thickness(1),
                Padding = new Thickness(5, 2, 5, 2), VerticalContentAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed, Margin = new Thickness(6, 0, 0, 0)
            };
            inlineBox.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) { CommitInlineEdit(); e.Handled = true; }
                else if (e.Key == Key.Escape) { CancelInlineEdit(); e.Handled = true; }
            };
            inlineBox.LostFocus += delegate { if (editingTime) CancelInlineEdit(); };

            timePanel.Children.Add(startLbl);
            timePanel.Children.Add(arrowLbl);
            timePanel.Children.Add(endLbl);
            timePanel.Children.Add(durLbl);
            timePanel.Children.Add(sizeLbl);
            timePanel.Children.Add(inlineBox);
            Grid.SetColumn(timePanel, 1);
            mainBar.Children.Add(timePanel);

            var rightCtrl = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            muteBtn = MakeIconButton(prevVolIcon, ToggleMute, "Listening volume — click to mute (M)");
            prevVolSlider = new MiniSlider(72) { Min = 0, Max = 1, Value = previewVol, DefaultValue = 0.85, FillBrush = Brushes.White, ToolTip = "Listening volume (↑/↓ or scroll)" };
            prevVolSlider.ValueChanged += v =>
            {
                previewVol = v;
                if (muted && v > 0) muted = false;
                ApplyAudioVolume();
                Prefs.PreviewVolume = previewVol;
                Prefs.Muted = muted;
                ShowHud(muted ? "Muted" : "Volume " + ((int)Math.Round(previewVol * 100)) + "%");
            };
            optionsPill = App.Pill("Options ▾", ToggleOptions, null, "Export volume, fade, format, loop, speed & Save as (E)");
            optionsPill.Margin = new Thickness(10, 0, 8, 0);
            optionsPill.Padding = new Thickness(10, 6, 10, 6);
            saveBtn = App.Button("Save trim", App.Accent, Brushes.Black, OnSaveClick, "Save trimmed file (Enter or Ctrl+S)");
            rightCtrl.Children.Add(muteBtn);
            rightCtrl.Children.Add(prevVolSlider);
            rightCtrl.Children.Add(optionsPill);
            rightCtrl.Children.Add(saveBtn);
            Grid.SetColumn(rightCtrl, 2);
            mainBar.Children.Add(rightCtrl);

            Grid.SetRow(mainBar, 2);
            root.Children.Add(mainBar);

            // ---- Collapsible Options Drawer (Export vol, Fade, Output, Loop, Speed, Save as, Reset) ----
            optionsDrawer = new Border
            {
                Background = App.Surface, BorderBrush = App.Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed
            };
            var drawerGrid = new Grid();
            drawerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            drawerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var optLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var cvTitle = App.Text("Export vol", 12, App.Muted); cvTitle.Margin = new Thickness(2, 0, 4, 0);
            clipMuteBtn = MakeIconButton(clipVolIcon, ToggleClipMute, "Mute / restore exported clip volume");
            clipVolSlider = new MiniSlider(80)
            {
                Min = 0, Max = 2, Value = 1.0, DefaultValue = 1.0, SnapValue = 1.0, SnapThreshold = 0.08, WheelStep = 0.05,
                FillBrush = Brushes.White,
                ToolTip = "Exported clip volume (0% Mute to 200% Boost · double-click to reset to 100%)"
            };
            clipVolSlider.DragStarted += PushUndo;
            clipVolSlider.ValueChanged += v =>
            {
                clipVol = Math.Round(v * 20) / 20.0;
                UpdateClipVolUi();
                ApplyAudioVolume();
                ShowHud((clipVol <= 0.005 ? "Export vol: Muted" : "Export vol: " + ((int)Math.Round(clipVol * 100)) + "%") + EffectsWarning());
            };
            clipVolLbl = App.Text("100%", 11.5, App.Muted); clipVolLbl.Width = 38; clipVolLbl.FontFamily = new FontFamily("Consolas, Segoe UI");

            fadePill = App.Pill("Fade: Off", CycleFade, () => { PushUndo(); fadeSec = 0; UpdateOutputPills(); ShowHud("Fade: Off"); }, "Fade in & out on export (F · right-click off)");
            fadePill.Margin = new Thickness(8, 0, 0, 0);

            outPill = App.Pill("Original", CycleOutputMode, () => { PushUndo(); outputMode = 0; UpdateOutputPills(); ApplyAudioVolume(); ShowHud("Output: Original"); }, "Export mode / format (right-click to reset)");
            outPill.Margin = new Thickness(6, 0, 0, 0);

            optLeft.Children.Add(cvTitle);
            optLeft.Children.Add(clipMuteBtn);
            optLeft.Children.Add(clipVolSlider);
            optLeft.Children.Add(clipVolLbl);
            optLeft.Children.Add(fadePill);
            optLeft.Children.Add(outPill);
            drawerGrid.Children.Add(optLeft);

            var optRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            loopPill = App.Pill("↻ Loop", ToggleLoop, null, "Loop selection (L)");
            speedPill = App.Pill("1×", CycleSpeed, () => SetSpeed(2, true), "Playback speed (right-click for 1×)");
            speedPill.Margin = new Thickness(6, 0, 0, 0);
            saveAsPill = App.Pill("Save as…", SaveAs, null, "Choose output folder & filename (Ctrl+Shift+S)");
            saveAsPill.Margin = new Thickness(6, 0, 0, 0);
            resetPill = App.Pill("Reset", ResetEdits, null, "Reset trim & options (R)");
            resetPill.Margin = new Thickness(6, 0, 0, 0);
            resetPill.Visibility = Visibility.Collapsed;

            optRight.Children.Add(loopPill);
            optRight.Children.Add(speedPill);
            optRight.Children.Add(saveAsPill);
            optRight.Children.Add(resetPill);
            Grid.SetColumn(optRight, 1);
            drawerGrid.Children.Add(optRight);

            optionsDrawer.Child = drawerGrid;
            Grid.SetRow(optionsDrawer, 3);
            root.Children.Add(optionsDrawer);

            // ---- Progress bar + Status bar ----
            var footer = new StackPanel { Margin = new Thickness(2, 9, 2, 0) };
            progFill = new Border { Background = App.Accent, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            progTrack = new Border { Height = 3, Background = App.Panel, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 0, 6), Child = progFill, Visibility = Visibility.Collapsed };
            footer.Children.Add(progTrack);

            var statusRow = new DockPanel();
            statusActions = new StackPanel { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed };
            DockPanel.SetDock(statusActions, Dock.Right);
            statusActions.Children.Add(MakeActionLink("Copy file", CopySavedFile));
            statusActions.Children.Add(App.Text("  ·  ", 12, App.Subtle));
            statusActions.Children.Add(MakeActionLink("Show in folder", ShowInFolder));
            statusActions.Children.Add(App.Text("  ·  ", 12, App.Subtle));
            statusActions.Children.Add(MakeActionLink("Open trim", OpenSavedFile));
            statusRow.Children.Add(statusActions);

            statusMain = App.Text("", 12, App.Muted);
            statusRow.Children.Add(statusMain);
            footer.Children.Add(statusRow);
            Grid.SetRow(footer, 4);
            root.Children.Add(footer);

            // ---- Drag & drop overlay ----
            var dropText = App.Text("Drop audio or video file to open", 18, App.Accent);
            dropText.FontWeight = FontWeights.SemiBold; dropText.HorizontalAlignment = HorizontalAlignment.Center; dropText.VerticalAlignment = VerticalAlignment.Center;
            dropOverlay = new Border { Background = App.Freeze(new SolidColorBrush(Color.FromArgb(0xD8, 0x0B, 0x0B, 0x0B))), BorderBrush = App.Accent, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(12), Margin = new Thickness(12), Child = dropText, Visibility = Visibility.Collapsed, IsHitTestVisible = false };

            // ---- Shortcuts Help overlay ----
            helpOverlay = BuildHelpOverlay();

            outer.Children.Add(root);
            outer.Children.Add(dropOverlay);
            outer.Children.Add(helpOverlay);
            Content = outer;

            // Events
            tl.DragStarted += PushUndo;
            tl.Seek += SeekTo;
            tl.Changed += UpdateTimes;
            tl.ZoomChanged += UpdateZoomBadge;
            me.MediaOpened += OnOpened;
            me.MediaFailed += OnFailed;
            me.MediaEnded += OnMediaEnded;
            timer.Tick += Tick;
            hudTimer.Tick += delegate { hudTimer.Stop(); hudBadge.Visibility = Visibility.Collapsed; };
            Loaded += delegate { LoadFile(file); };
            Closed += OnWindowClosed;
            PreviewKeyDown += OnKey;

            DragEnter += OnDragOver;
            DragOver += OnDragOver;
            DragLeave += delegate { dropOverlay.Visibility = Visibility.Collapsed; };
            Drop += (s, e) =>
            {
                dropOverlay.Visibility = Visibility.Collapsed;
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0 && File.Exists(files[0])) LoadFile(files[0]);
            };

            App.SetPillActive(loopPill, loop, null);
            ApplyAudioVolume();
            UpdateClipVolUi();
            UpdateOutputPills();
        }

        void OnDragOver(object s, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effects = DragDropEffects.Copy; dropOverlay.Visibility = Visibility.Visible; }
            else e.Effects = DragDropEffects.None;
            e.Handled = true;
        }

        Border MakeIconButton(FrameworkElement icon, Action onClick, string tip)
        {
            var b = new Border { Background = Brushes.Transparent, CornerRadius = new CornerRadius(6), Padding = new Thickness(5, 4, 5, 4), Child = icon, Cursor = Cursors.Hand, ToolTip = tip, VerticalAlignment = VerticalAlignment.Center };
            b.MouseEnter += delegate { b.Background = App.PanelHover; };
            b.MouseLeave += delegate { b.Background = Brushes.Transparent; };
            b.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; onClick(); };
            return b;
        }

        TextBlock MakeTimeLabel(string tip, Action onClick)
        {
            var t = App.Text("0:00.00", 13.5, Brushes.White);
            t.FontFamily = new FontFamily("Consolas, Segoe UI");
            t.Cursor = Cursors.Hand; t.ToolTip = tip;
            t.MouseEnter += delegate { t.TextDecorations = TextDecorations.Underline; };
            t.MouseLeave += delegate { t.TextDecorations = null; };
            t.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            t.MouseLeftButtonUp += (s, e) => { e.Handled = true; onClick(); };
            return t;
        }

        TextBlock MakeActionLink(string label, Action onClick)
        {
            var t = App.Text(label, 12, App.Accent);
            t.Cursor = Cursors.Hand; t.FontWeight = FontWeights.SemiBold;
            t.MouseEnter += delegate { t.TextDecorations = TextDecorations.Underline; };
            t.MouseLeave += delegate { t.TextDecorations = null; };
            t.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            t.MouseLeftButtonUp += (s, e) => { e.Handled = true; onClick(); };
            return t;
        }

        Border BuildHelpOverlay()
        {
            var card = new Border { Background = App.Surface, BorderBrush = App.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(22, 18, 22, 18), MaxWidth = 540, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            var sp = new StackPanel();
            var hdr = App.Text("Keyboard shortcuts", 16, Brushes.White); hdr.FontWeight = FontWeights.Bold; hdr.Margin = new Thickness(0, 0, 0, 12);
            sp.Children.Add(hdr);

            string[,] rows = {
                { "Space", "Play / pause selection" },
                { "I / O  (or [ / ])", "Set start / end at playhead" },
                { "← / →   ·   , / .", "Nudge 0.1s (Shift 1s) · 1 frame step" },
                { "↑ / ↓   ·   M", "Listening volume · Mute" },
                { "E   ·   F   ·   L", "Options drawer · Fade · Loop" },
                { "P   ·   Shift+P", "Preview from start · Preview last 2s" },
                { "Home / End", "Jump to start / end handle" },
                { "Wheel / Double-click", "Zoom timeline · Snap handle to playhead" },
                { "Drag yellow border", "Slide whole selection window" },
                { "R", "Reset trim & options" },
                { "Ctrl+Z / Ctrl+Y", "Undo / Redo" },
                { "Enter / Ctrl+S", "Save trim (Ctrl+Shift+S = Save as)" },
                { "Ctrl+C   ·   Ctrl+O", "Copy saved file · Open another file" },
                { "Esc", "Close overlay / cancel / quit" }
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int i = 0; i < rows.GetLength(0); i++)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var k = App.Text(rows[i, 0], 12, App.Accent); k.FontFamily = new FontFamily("Consolas, Segoe UI"); k.Margin = new Thickness(0, 2, 12, 2);
                var d = App.Text(rows[i, 1], 12, Brushes.White); d.Margin = new Thickness(0, 2, 0, 2);
                Grid.SetRow(k, i); Grid.SetRow(d, i); Grid.SetColumn(d, 1);
                grid.Children.Add(k); grid.Children.Add(d);
            }
            sp.Children.Add(grid);
            var hint = App.Text("Click anywhere or press Esc to close", 11, App.Muted); hint.Margin = new Thickness(0, 12, 0, 0);
            sp.Children.Add(hint);
            card.Child = sp;

            var bg = new Border { Background = App.Freeze(new SolidColorBrush(Color.FromArgb(0xC8, 0x00, 0x00, 0x00))), Child = card, Visibility = Visibility.Collapsed };
            bg.MouseLeftButtonUp += (s, e) => { bg.Visibility = Visibility.Collapsed; e.Handled = true; };
            return bg;
        }

        void ToggleOptions()
        {
            optionsOpen = !optionsOpen;
            optionsDrawer.Visibility = optionsOpen ? Visibility.Visible : Visibility.Collapsed;
            if (WindowState == WindowState.Normal)
            {
                var wa = SystemParameters.WorkArea;
                double delta = optionsOpen ? DrawerExtraHeight : -DrawerExtraHeight;
                double nh = Math.Max(MinHeight, Math.Min(wa.Height * 0.9, Height + delta));
                Top = App.Clamp(Top, wa.Top, Math.Max(wa.Top, wa.Bottom - nh));
                Height = nh;
            }
            UpdateOptionsPill();
        }

        void UpdateOptionsPill()
        {
            var active = new List<string>();
            if (Math.Abs(clipVol - 1.0) > 0.005) active.Add("Export vol " + (clipVol <= 0.005 ? "Mute" : ((int)Math.Round(clipVol * 100)) + "%"));
            if (fadeSec > 0.005) active.Add("Fade " + fadeSec.ToString("0.#", CultureInfo.InvariantCulture) + "s");
            if (outputMode != 0) active.Add(((TextBlock)outPill.Child).Text);
            if (loop) active.Add("Loop");
            if (speedIdx != 2) active.Add(Speeds[speedIdx].ToString("0.##", CultureInfo.InvariantCulture) + "×");

            string arrow = optionsOpen ? " ▴" : " ▾";
            string lbl = active.Count > 0 ? "Options (" + active.Count + ")" + arrow : "Options" + arrow;
            App.SetPillActive(optionsPill, optionsOpen || active.Count > 0, lbl);
            optionsPill.ToolTip = active.Count > 0
                ? "Active: " + string.Join(" · ", active.ToArray()) + " (E to toggle)"
                : "Export volume, fade, format, loop, speed & Save as (E)";
        }

        void LoadFile(string file)
        {
            if (busy) { ShowHud("Saving… wait or press Esc to cancel"); return; }
            CancelWaveform();
            Pause();
            me.Close();
            me.ScrubbingEnabled = false;

            src = Path.GetFullPath(file);
            Prefs.AddRecent(src);
            canPreview = false; hasVideo = false; lastSaved = null; lastTickPos = -1;
            video.Visibility = Visibility.Hidden; video.Background = null;
            clipVol = 1.0; fadeSec = 0.0; outputMode = 0; speedIdx = 2;
            undo.Clear(); redo.Clear();
            clipVolSlider.SetValue(1.0);
            UpdateClipVolUi();
            UpdateOutputPills();
            SetSpeed(2, false);
            tl.Peaks = null;
            tl.ResetZoom();

            Title = Path.GetFileName(src) + " - EasyCutter";
            stageName.Text = Path.GetFileName(src);
            try { fileBytes = new FileInfo(src).Length; } catch { fileBytes = 0; }
            string ext = Path.GetExtension(src).TrimStart('.').ToUpperInvariant();
            infoBadge.Text = ext + (fileBytes > 0 ? " · " + App.FmtBytes(fileBytes) : "");
            infoPill.Visibility = Visibility.Collapsed;
            stageSub.Text = "Loading…";
            saveBtn.Opacity = 1; broken = false;
            stageAudio.Visibility = Visibility.Visible;
            DefaultStatus();

            me.Open(new Uri(src));
            StartWaveformLoad(src);
        }

        void StartWaveformLoad(string file)
        {
            CancelWaveform();
            waveCts = new CancellationTokenSource();
            var token = waveCts.Token;
            Task.Run(() =>
            {
                float[] peaks = Waveform.Extract(file, token);
                if (peaks == null || token.IsCancellationRequested) return;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (token.IsCancellationRequested || !string.Equals(src, file, StringComparison.OrdinalIgnoreCase)) return;
                    tl.Peaks = peaks;
                    tl.InvalidateVisual();
                }));
            });
        }

        void CancelWaveform()
        {
            if (waveCts != null) { try { waveCts.Cancel(); waveCts.Dispose(); } catch { } waveCts = null; }
        }

        void OnOpened(object s, EventArgs e)
        {
            canPreview = true;
            double dur = me.NaturalDuration.HasTimeSpan ? me.NaturalDuration.TimeSpan.TotalSeconds : 0;
            Begin(dur);
            hasVideo = me.HasVideo && me.NaturalVideoWidth > 0;
            string ext = Path.GetExtension(src).TrimStart('.').ToUpperInvariant();
            if (hasVideo)
            {
                me.ScrubbingEnabled = true;   // video only: on audio-only files it stops them opening
                ShowVideo();
                video.Visibility = Visibility.Visible;
                stageAudio.Visibility = Visibility.Collapsed;
                me.Position = TimeSpan.Zero;
                me.Pause();
                infoBadge.Text = string.Format("{0} · {1}×{2} · {3}", ext, me.NaturalVideoWidth, me.NaturalVideoHeight, App.FmtBytes(fileBytes));
                infoPill.Visibility = Visibility.Visible;
                if (WindowState == WindowState.Normal)
                {
                    var wa = SystemParameters.WorkArea;
                    double extra = optionsOpen ? DrawerExtraHeight : 0;
                    double h = Math.Min(wa.Height * 0.85, Math.Max(360, (Width - 32) * me.NaturalVideoHeight / me.NaturalVideoWidth + 195 + extra));
                    Top = App.Clamp(Top - (h - Height) / 2, wa.Top, Math.Max(wa.Top, wa.Bottom - h));
                    Height = h;
                }
            }
            else
            {
                stageSub.Text = ext + " audio · " + App.Fmt(dur) + (fileBytes > 0 ? " · " + App.FmtBytes(fileBytes) : "");
            }
            UpdateOutputPills();
            ApplyAudioVolume();
        }

        void ShowVideo()
        {
            var vd = new VideoDrawing { Player = me, Rect = new Rect(0, 0, me.NaturalVideoWidth, me.NaturalVideoHeight) };
            video.Background = new DrawingBrush(vd) { Stretch = Stretch.Uniform };
        }

        void OnFailed(object s, ExceptionEventArgs e)
        {
            string ff = Trimmer.FindFfmpeg();
            if (ff != null)
            {
                var info = Trimmer.ProbeFfmpeg(ff, src);
                if (info.Duration > 0)
                {
                    hasVideo = info.HasVideo;
                    Begin(info.Duration);
                    stageSub.Text = Path.GetExtension(src).TrimStart('.').ToUpperInvariant() + " · " + App.Fmt(info.Duration) + " (preview unavailable)";
                    UpdateOutputPills();
                    SetStatus("Preview not supported for this format — trimming still works.", false);
                    return;
                }
            }
            stageSub.Text = "Cannot open file";
            SetStatus("Windows can't open this file (" + Path.GetExtension(src) + "). Add ffmpeg.exe next to EasyCutter.exe.", false);
            broken = true; saveBtn.Opacity = 0.3;
        }

        void OnMediaEnded(object s, EventArgs e)
        {
            if (loop && canPreview) { SeekTo(tl.Start); StartPlayback(); }
            else Pause();
        }

        void Begin(double dur)
        {
            tl.Duration = Math.Max(0.1, dur); tl.Start = 0; tl.End = tl.Duration; tl.Pos = 0;
            tl.ResetZoom();
            UpdateTimes();
        }

        void Tick(object s, EventArgs e)
        {
            if (!playing) { timer.Stop(); return; }
            double p = me.Position.TotalSeconds;
            if (p >= tl.End)
            {
                if (loop) { p = tl.Start; me.Position = TimeSpan.FromSeconds(p); }
                else { Pause(); p = tl.End; me.Position = TimeSpan.FromSeconds(p); }
            }
            if (Math.Abs(p - lastTickPos) < 0.005) return;
            lastTickPos = p;
            tl.Pos = p;
            tl.EnsureVisible(p);
            tl.InvalidateVisual();
        }

        void SeekTo(double t)
        {
            tl.Pos = App.Clamp(t, 0, tl.Duration);
            lastTickPos = tl.Pos;
            if (canPreview) me.Position = TimeSpan.FromSeconds(tl.Pos);
            tl.InvalidateVisual();
        }

        void StartPlayback()
        {
            me.Play();
            me.SpeedRatio = Speeds[speedIdx];
            playing = true;
            playIcon.Text = "❚❚";
            timer.Start();
        }

        void Toggle()
        {
            if (!canPreview) return;
            if (playing) { Pause(); ShowHud("❚❚"); return; }
            if (tl.Pos < tl.Start || tl.Pos >= tl.End - 0.05) SeekTo(tl.Start);
            StartPlayback();
            ShowHud("▶");
        }

        void Pause() { timer.Stop(); me.Pause(); playing = false; playIcon.Text = "▶"; }

        void PreviewCut(bool nearEnd)
        {
            if (!canPreview) return;
            SeekTo(nearEnd ? Math.Max(tl.Start, tl.End - 2.0) : tl.Start);
            StartPlayback();
            ShowHud(nearEnd ? "Preview last 2s" : "Preview selection");
        }

        void ToggleLoop()
        {
            loop = !loop;
            Prefs.Loop = loop;
            App.SetPillActive(loopPill, loop, null);
            UpdateOptionsPill();
            ShowHud(loop ? "Loop On" : "Loop Off");
        }

        void CycleSpeed() { SetSpeed((speedIdx + 1) % Speeds.Length, true); }
        void SetSpeed(int idx, bool announce)
        {
            speedIdx = idx;
            double sp = Speeds[speedIdx];
            if (canPreview) me.SpeedRatio = sp;
            string lbl = sp.ToString("0.##", CultureInfo.InvariantCulture) + "×";
            App.SetPillActive(speedPill, speedIdx != 2, lbl);
            UpdateOptionsPill();
            if (announce) ShowHud("Speed " + lbl);
        }

        void ToggleMute()
        {
            muted = !muted;
            Prefs.Muted = muted;
            ApplyAudioVolume();
            ShowHud(muted ? "Muted" : "Volume " + ((int)Math.Round(previewVol * 100)) + "%");
        }

        void ToggleClipMute()
        {
            PushUndo();
            clipVol = clipVol > 0.005 ? 0.0 : 1.0;
            clipVolSlider.SetValue(clipVol);
            UpdateClipVolUi();
            ApplyAudioVolume();
            ShowHud((clipVol <= 0.005 ? "Export vol: Muted" : "Export vol: 100%") + EffectsWarning());
        }

        void ApplyAudioVolume()
        {
            bool effectiveMute = muted || previewVol <= 0.005 || clipVol <= 0.005 || (hasVideo && outputMode == 2);
            me.IsMuted = effectiveMute;
            me.Volume = effectiveMute ? 0 : Math.Min(1.0, previewVol * clipVol);
            prevVolSlider.SetValue(muted ? 0 : previewVol);
            int lvl = (muted || previewVol <= 0.005) ? 0 : (previewVol < 0.5 ? 1 : 2);
            prevVolIcon.Set(lvl, lvl == 0 ? App.Muted : Brushes.White);
            prevVolSlider.ToolTip = "Listening volume: " + (muted ? "Muted" : ((int)Math.Round(previewVol * 100)) + "%") + " (↑/↓ or scroll)";
        }

        void UpdateClipVolUi()
        {
            bool changed = Math.Abs(clipVol - 1.0) > 0.005;
            clipVolSlider.FillBrush = changed ? App.Accent : Brushes.White;
            clipVolSlider.InvalidateVisual();
            int lvl = clipVol <= 0.005 ? 0 : (clipVol < 0.8 ? 1 : 2);
            clipVolIcon.Set(lvl, changed ? App.Accent : Brushes.White);
            clipVolLbl.Text = clipVol <= 0.005 ? "Mute" : ((int)Math.Round(clipVol * 100)) + "%";
            clipVolLbl.Foreground = changed ? App.Accent : App.Muted;
            UpdateResetVisibility();
            UpdateOptionsPill();
        }

        void CycleFade()
        {
            PushUndo();
            int idx = 0;
            for (int i = 0; i < Fades.Length; i++) if (Math.Abs(Fades[i] - fadeSec) < 0.01) { idx = i; break; }
            fadeSec = Fades[(idx + 1) % Fades.Length];
            UpdateOutputPills();
            ShowHud((fadeSec > 0 ? "Fade " + fadeSec.ToString("0.#", CultureInfo.InvariantCulture) + "s" : "Fade: Off") + (fadeSec > 0 ? EffectsWarning() : ""));
        }

        string EffectsWarning()
        {
            if (ffmpegPresent || (Math.Abs(clipVol - 1.0) <= 0.005 && fadeSec <= 0.005)) return "";
            bool wavOnly = src != null && Path.GetExtension(src).Equals(".wav", StringComparison.OrdinalIgnoreCase) && outputMode == 0;
            return wavOnly ? "" : "  ·  needs ffmpeg.exe to export";
        }

        string[] AudioConvertTargets()
        {
            string ext = src != null ? Path.GetExtension(src).ToLowerInvariant() : "";
            if (!ffmpegPresent) return ext == ".wav" ? new[] { ".m4a" } : new[] { ".wav" };
            if (ext == ".mp3") return new[] { ".wav", ".m4a" };
            if (ext == ".wav") return new[] { ".mp3", ".m4a" };
            return new[] { ".mp3", ".wav" };
        }

        void CycleOutputMode()
        {
            PushUndo();
            int maxModes = hasVideo ? 3 : (1 + AudioConvertTargets().Length);
            outputMode = (outputMode + 1) % maxModes;
            UpdateOutputPills();
            ApplyAudioVolume();
            ShowHud("Output: " + ((TextBlock)outPill.Child).Text);
        }

        void UpdateOutputPills()
        {
            bool fadeOn = fadeSec > 0.005;
            App.SetPillActive(fadePill, fadeOn, fadeOn ? "Fade: " + fadeSec.ToString("0.#", CultureInfo.InvariantCulture) + "s" : "Fade: Off");
            string outLabel;
            if (hasVideo)
                outLabel = outputMode == 1 ? "Audio only" : (outputMode == 2 ? "Mute video" : "Original");
            else
            {
                string[] targets = AudioConvertTargets();
                outLabel = (outputMode >= 1 && outputMode <= targets.Length) ? "→ " + targets[outputMode - 1].TrimStart('.').ToUpperInvariant() : "Original";
            }
            App.SetPillActive(outPill, outputMode != 0, outLabel);
            UpdateResetVisibility();
            UpdateOptionsPill();
        }

        void UpdateZoomBadge()
        {
            if (tl.Zoom > 1.02)
            {
                zoomPill.Visibility = Visibility.Visible;
                App.SetPillActive(zoomPill, true, tl.Zoom.ToString("0.0", CultureInfo.InvariantCulture) + "×  Reset");
            }
            else zoomPill.Visibility = Visibility.Collapsed;
        }

        void UpdateTimes()
        {
            startLbl.Text = App.Fmt(tl.Start);
            endLbl.Text = App.Fmt(tl.End);
            double sel = Math.Max(0, tl.End - tl.Start);
            durLbl.Text = sel >= 60 ? App.Fmt(sel) : sel.ToString("0.00", CultureInfo.InvariantCulture) + "s";
            if (fileBytes > 0 && tl.Duration > 0.1)
            {
                long est = (long)Math.Max(1024, fileBytes * (sel / tl.Duration));
                sizeLbl.Text = "~" + App.FmtBytes(est);
            }
            else sizeLbl.Text = "";
            UpdateResetVisibility();
            tl.InvalidateVisual();
        }

        void UpdateResetVisibility()
        {
            bool modified = tl.Start > 0.01 || Math.Abs(tl.End - tl.Duration) > 0.01 || Math.Abs(clipVol - 1.0) > 0.005 || fadeSec > 0.005 || outputMode != 0;
            resetPill.Visibility = modified ? Visibility.Visible : Visibility.Collapsed;
        }

        // ---- Inline timestamp editing ----
        void BeginInlineEdit(int target)
        {
            editTarget = target;
            editingTime = true;
            double cur = target == 1 ? tl.Start : (target == 2 ? tl.End : (tl.End - tl.Start));
            inlineBox.Text = App.Fmt(cur);
            inlineBox.Visibility = Visibility.Visible;
            inlineBox.Focus();
            inlineBox.SelectAll();
        }

        void CommitInlineEdit()
        {
            if (!editingTime) return;
            double v;
            string raw = inlineBox.Text;
            CancelInlineEdit();
            if (!App.TryParseTime(raw, out v)) { ShowHud("Invalid time"); return; }
            PushUndo();
            if (editTarget == 1)
            {
                tl.Start = App.Clamp(v, 0, Math.Max(0, tl.End - 0.05));
                SeekTo(tl.Start);
            }
            else if (editTarget == 2)
            {
                tl.End = App.Clamp(v, Math.Min(tl.Duration, tl.Start + 0.05), tl.Duration);
                SeekTo(tl.End);
            }
            else if (editTarget == 3)
            {
                double len = Math.Max(0.05, v);
                tl.End = App.Clamp(tl.Start + len, tl.Start + 0.05, tl.Duration);
            }
            UpdateTimes();
            ShowHud("Updated time");
        }

        void CancelInlineEdit()
        {
            editingTime = false;
            inlineBox.Visibility = Visibility.Collapsed;
            Keyboard.ClearFocus();
        }

        // ---- Undo / Redo ----
        EditState CaptureState() { return new EditState { Start = tl.Start, End = tl.End, ClipVol = clipVol, Fade = fadeSec, OutputMode = outputMode }; }

        void RestoreState(EditState st)
        {
            tl.Start = App.Clamp(st.Start, 0, tl.Duration);
            tl.End = App.Clamp(st.End, Math.Min(tl.Duration, tl.Start + 0.05), tl.Duration);
            clipVol = st.ClipVol;
            fadeSec = st.Fade;
            outputMode = st.OutputMode;
            clipVolSlider.SetValue(clipVol);
            UpdateClipVolUi();
            UpdateOutputPills();
            ApplyAudioVolume();
            UpdateTimes();
        }

        void PushUndo()
        {
            var cur = CaptureState();
            if (undo.Count > 0)
            {
                var prev = undo[undo.Count - 1];
                if (Math.Abs(prev.Start - cur.Start) < 0.001 && Math.Abs(prev.End - cur.End) < 0.001 && Math.Abs(prev.ClipVol - cur.ClipVol) < 0.001 && Math.Abs(prev.Fade - cur.Fade) < 0.001 && prev.OutputMode == cur.OutputMode)
                    return;
            }
            undo.Add(cur);
            if (undo.Count > 50) undo.RemoveAt(0);
            redo.Clear();
        }

        void Undo()
        {
            if (undo.Count == 0) return;
            redo.Add(CaptureState());
            var st = undo[undo.Count - 1]; undo.RemoveAt(undo.Count - 1);
            RestoreState(st);
            ShowHud("Undo");
        }

        void Redo()
        {
            if (redo.Count == 0) return;
            undo.Add(CaptureState());
            var st = redo[redo.Count - 1]; redo.RemoveAt(redo.Count - 1);
            RestoreState(st);
            ShowHud("Redo");
        }

        void ResetEdits()
        {
            PushUndo();
            tl.Start = 0; tl.End = tl.Duration;
            clipVol = 1.0; fadeSec = 0.0; outputMode = 0;
            clipVolSlider.SetValue(1.0);
            UpdateClipVolUi();
            UpdateOutputPills();
            ApplyAudioVolume();
            UpdateTimes();
            ShowHud("Reset");
        }

        void ToggleHelp()
        {
            helpOverlay.Visibility = helpOverlay.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        }

        void ShowHud(string text)
        {
            hudText.Text = text;
            hudBadge.Visibility = Visibility.Visible;
            hudTimer.Stop();
            hudTimer.Start();
        }

        void DefaultStatus()
        {
            progTrack.Visibility = Visibility.Collapsed;
            statusActions.Visibility = Visibility.Collapsed;
            statusMain.Text = "Space play  ·  Drag yellow handles  ·  Wheel zoom  ·  E options  ·  ? keys";
            statusMain.Foreground = App.Muted;
        }

        void SetStatus(string text, bool savedOk)
        {
            statusMain.Text = text;
            statusMain.Foreground = savedOk ? App.Accent : App.Muted;
            statusActions.Visibility = savedOk && lastSaved != null ? Visibility.Visible : Visibility.Collapsed;
        }

        // ---- Keyboard shortcuts ----
        void OnKey(object s, KeyEventArgs e)
        {
            if (editingTime) return;
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;

            if (helpOverlay.Visibility == Visibility.Visible)
            {
                if (e.Key == Key.Escape || e.Key == Key.F1 || (shift && e.Key == Key.OemQuestion)) { helpOverlay.Visibility = Visibility.Collapsed; e.Handled = true; }
                return;
            }

            if (e.Key == Key.F1 || (shift && e.Key == Key.OemQuestion)) { ToggleHelp(); e.Handled = true; return; }
            if (ctrl)
            {
                switch (e.Key)
                {
                    case Key.Z: if (shift) Redo(); else Undo(); e.Handled = true; return;
                    case Key.Y: Redo(); e.Handled = true; return;
                    case Key.S: if (shift) SaveAs(); else Save(null); e.Handled = true; return;
                    case Key.O: OpenAnotherFile(); e.Handled = true; return;
                    case Key.C: if (lastSaved != null) { CopySavedFile(); e.Handled = true; } return;
                    case Key.D0: case Key.NumPad0: tl.ResetZoom(); ShowHud("Zoom 1×"); e.Handled = true; return;
                    case Key.OemPlus: case Key.Add: tl.ZoomAt(1.5, tl.ActualWidth / 2); e.Handled = true; return;
                    case Key.OemMinus: case Key.Subtract: tl.ZoomAt(1.0 / 1.5, tl.ActualWidth / 2); e.Handled = true; return;
                    case Key.Left: SeekTo(Math.Max(0, tl.Pos - 0.033)); e.Handled = true; return;
                    case Key.Right: SeekTo(Math.Min(tl.Duration, tl.Pos + 0.033)); e.Handled = true; return;
                }
            }

            double step = shift ? 1.0 : 0.1;
            switch (e.Key)
            {
                case Key.Space: Toggle(); break;
                case Key.I: case Key.OemOpenBrackets:
                    PushUndo();
                    tl.Start = Math.Max(0, Math.Min(tl.Pos, tl.End - 0.05));
                    UpdateTimes(); ShowHud("Start " + App.Fmt(tl.Start));
                    break;
                case Key.O: case Key.OemCloseBrackets:
                    PushUndo();
                    tl.End = Math.Min(tl.Duration, Math.Max(tl.Pos, tl.Start + 0.05));
                    UpdateTimes(); ShowHud("End " + App.Fmt(tl.End));
                    break;
                case Key.Left: SeekTo(Math.Max(0, tl.Pos - step)); break;
                case Key.Right: SeekTo(Math.Min(tl.Duration, tl.Pos + step)); break;
                case Key.OemComma: SeekTo(Math.Max(0, tl.Pos - 0.033)); break;
                case Key.OemPeriod: SeekTo(Math.Min(tl.Duration, tl.Pos + 0.033)); break;
                case Key.Up: AdjustPreviewVol(0.05); break;
                case Key.Down: AdjustPreviewVol(-0.05); break;
                case Key.M: ToggleMute(); break;
                case Key.E: ToggleOptions(); break;
                case Key.F: CycleFade(); break;
                case Key.L: ToggleLoop(); break;
                case Key.P: PreviewCut(shift); break;
                case Key.R: ResetEdits(); break;
                case Key.Home: SeekTo(shift ? 0 : tl.Start); break;
                case Key.End: SeekTo(shift ? tl.Duration : tl.End); break;
                case Key.Enter: Save(null); break;
                case Key.Escape:
                    if (busy) CancelSave();
                    else Close();
                    break;
                default: return;
            }
            e.Handled = true;
        }

        void AdjustPreviewVol(double delta)
        {
            muted = false;
            previewVol = App.Clamp(Math.Round((previewVol + delta) * 20) / 20.0, 0, 1);
            Prefs.PreviewVolume = previewVol;
            Prefs.Muted = false;
            ApplyAudioVolume();
            ShowHud("Volume " + ((int)Math.Round(previewVol * 100)) + "%");
        }

        // ---- File & post-save actions ----
        void OpenAnotherFile()
        {
            var d = new OpenFileDialog { Filter = "Audio and video|*" + string.Join(";*", Setup.Exts) + "|All files|*.*" };
            if (d.ShowDialog(this) == true) LoadFile(d.FileName);
        }

        void ShowInFolder()
        {
            if (lastSaved != null && File.Exists(lastSaved)) Process.Start("explorer.exe", "/select,\"" + lastSaved + "\"");
        }

        void CopySavedFile()
        {
            if (lastSaved == null || !File.Exists(lastSaved)) return;
            try
            {
                var col = new StringCollection(); col.Add(lastSaved);
                Clipboard.SetFileDropList(col);
                ShowHud("File copied — Ctrl+V anywhere!");
            }
            catch
            {
                try { Clipboard.SetText(lastSaved); ShowHud("Path copied"); } catch { }
            }
        }

        void OpenSavedFile()
        {
            if (lastSaved != null && File.Exists(lastSaved)) LoadFile(lastSaved);
        }

        // ---- Saving / Cancelable worker ----
        void OnSaveClick()
        {
            if (broken) return;
            if (busy) CancelSave();
            else Save(null);
        }

        void SaveAs()
        {
            if (busy || broken) return;
            var opt = BuildTrimOptions(null);
            string ext = !string.IsNullOrEmpty(opt.Format) ? opt.Format : (opt.AudioOnly ? (ffmpegPresent ? ".mp3" : ".m4a") : Path.GetExtension(src));
            string suggested = Trimmer.OutPath(src, ext, opt.AudioOnly ? "audio" : (opt.NoAudio ? "muted" : "trim"));
            var d = new SaveFileDialog
            {
                InitialDirectory = Path.GetDirectoryName(suggested),
                FileName = Path.GetFileName(suggested),
                DefaultExt = ext,
                Filter = "Media file (*" + ext + ")|*" + ext + "|MP4 video (*.mp4)|*.mp4|MP3 audio (*.mp3)|*.mp3|WAV audio (*.wav)|*.wav|M4A audio (*.m4a)|*.m4a|All files|*.*"
            };
            if (d.ShowDialog(this) != true) return;
            string chosen = d.FileName;
            if (Path.GetExtension(chosen).Length == 0) chosen += ext;
            Save(chosen);
        }

        TrimOptions BuildTrimOptions(string customOut)
        {
            var opt = new TrimOptions { Volume = clipVol, Fade = fadeSec, CustomOut = customOut };
            if (hasVideo)
            {
                if (outputMode == 1) opt.AudioOnly = true;
                else if (outputMode == 2) opt.NoAudio = true;
            }
            else
            {
                string[] targets = AudioConvertTargets();
                if (outputMode >= 1 && outputMode <= targets.Length) opt.Format = targets[outputMode - 1];
            }
            return opt;
        }

        void CancelSave()
        {
            workerCanceled = true;
            var p = workerProc;
            if (p != null)
            {
                try { p.StandardInput.WriteLine("cancel"); p.StandardInput.Close(); } catch { }
            }
            ShowHud("Cancelling…");
        }

        async void Save(string customOut)
        {
            if (busy || broken) return;
            busy = true; workerCanceled = false; Pause(); lastSaved = null;
            var label = (TextBlock)saveBtn.Child;
            label.Text = "Cancel";
            progFill.Width = 0;
            progTrack.Visibility = Visibility.Visible;
            string rangeText = "Trimming " + App.Fmt(tl.Start) + " → " + App.Fmt(tl.End);
            SetStatus(rangeText + "…", false);
            var opt = BuildTrimOptions(customOut);
            try
            {
                Action<double> prog = p => Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!busy) return;
                    double c = App.Clamp(p, 0, 1);
                    progFill.Width = Math.Max(0, progTrack.ActualWidth * c);
                    statusMain.Text = rangeText + "…  " + ((int)(c * 100)) + "%";
                }));
                lastSaved = await Worker(tl.Start, tl.End, opt, prog);
                progTrack.Visibility = Visibility.Collapsed;
                SetStatus("Saved " + Path.GetFileName(lastSaved), true);
                ShowHud("Saved!");
            }
            catch (Exception ex)
            {
                progTrack.Visibility = Visibility.Collapsed;
                if (workerCanceled) { DefaultStatus(); ShowHud("Cancelled"); }
                else SetStatus(ex.Message, false);
            }
            label.Text = "Save trim";
            busy = false;
        }

        void OnWindowClosed(object s, EventArgs e)
        {
            // A running save keeps going in its own process and still writes the file.
            CancelWaveform();
            timer.Stop(); hudTimer.Stop();
            me.Close();
        }

        // Saves run in a second copy of this exe: Windows' video transcoder stalls inside a process
        // whose preview player has the same file open.
        Task<string> Worker(double a, double b, TrimOptions opt, Action<double> progress)
        {
            string file = src;
            return Task.Run(() =>
            {
                var inv = CultureInfo.InvariantCulture;
                var sb = new StringBuilder();
                sb.AppendFormat(inv, "--trim \"{0}\" {1:0.###} {2:0.###} --stdin-cancel", file, a, b);
                if (Math.Abs(opt.Volume - 1.0) > 0.005) sb.AppendFormat(inv, " --vol {0:0.###}", opt.Volume);
                if (opt.Fade > 0.005) sb.AppendFormat(inv, " --fade {0:0.###}", opt.Fade);
                if (opt.AudioOnly) sb.Append(" --audio-only");
                if (opt.NoAudio) sb.Append(" --no-audio");
                if (!string.IsNullOrEmpty(opt.Format)) sb.AppendFormat(" --format \"{0}\"", opt.Format);
                if (!string.IsNullOrEmpty(opt.CustomOut)) sb.AppendFormat(" --out \"{0}\"", opt.CustomOut);

                var psi = new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, sb.ToString());
                psi.UseShellExecute = false; psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true; psi.RedirectStandardError = true; psi.RedirectStandardInput = true;
                psi.StandardOutputEncoding = Encoding.UTF8; psi.StandardErrorEncoding = Encoding.UTF8;

                using (var p = Process.Start(psi))
                {
                    workerProc = p;
                    if (workerCanceled) { try { p.StandardInput.WriteLine("cancel"); p.StandardInput.Close(); } catch { } }
                    try
                    {
                        var err = p.StandardError.ReadToEndAsync();
                        string line, path = null;
                        while ((line = p.StandardOutput.ReadLine()) != null)
                        {
                            double v;
                            if (line.StartsWith("progress ") && double.TryParse(line.Substring(9), NumberStyles.Float, inv, out v)) progress(v);
                            else if (line.Length > 0) path = line;
                        }
                        p.WaitForExit();
                        if (p.ExitCode != 0 || path == null) throw new Exception(err.Result.Trim().Length > 0 ? err.Result.Trim() : "Save failed.");
                        return path;
                    }
                    finally { workerProc = null; }
                }
            });
        }
    }

    // ---------- Shown when the exe is run directly ----------
    class HomeWindow : Window
    {
        public HomeWindow(string installError)
        {
            Title = "EasyCutter";
            Width = 460; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
            Background = App.Bg; FontFamily = new FontFamily("Segoe UI");
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            App.DarkTitle(this);
            AllowDrop = true;

            var sp = new StackPanel { Margin = new Thickness(24) };
            var title = App.Text("EasyCutter", 22, Brushes.White); title.FontWeight = FontWeights.Bold;
            sp.Children.Add(title);
            var msg = App.Text(installError == null
                ? "Ready. Right-click any audio or video file and pick “Trim File”."
                : "Could not set up the right-click menu: " + installError, 14, installError == null ? Brushes.White : App.Accent);
            msg.TextWrapping = TextWrapping.Wrap; msg.Margin = new Thickness(0, 10, 0, 4);
            sp.Children.Add(msg);
            var tip = App.Text("Windows 11: it's under “Show more options” (or Shift + right-click). You can also drop a file here.", 12, App.Muted);
            tip.TextWrapping = TextWrapping.Wrap;
            sp.Children.Add(tip);

            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 20, 0, 0) };
            row.Children.Add(App.Button("Open a file", App.Accent, Brushes.Black, OpenFile));
            var un = App.Button("Uninstall", App.Panel, Brushes.White, () =>
            {
                if (MessageBox.Show(this, "Remove EasyCutter and its right-click menu?", "EasyCutter", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                Setup.Uninstall(true);
                Close();
            });
            un.Margin = new Thickness(10, 0, 0, 0);
            row.Children.Add(un);
            sp.Children.Add(row);

            var recent = Prefs.GetRecent();
            if (recent.Count > 0)
            {
                var rHdr = App.Text("Recent", 11.5, App.Muted); rHdr.Margin = new Thickness(0, 18, 0, 6);
                sp.Children.Add(rHdr);
                for (int i = 0; i < Math.Min(3, recent.Count); i++)
                {
                    string file = recent[i];
                    var itemGrid = new Grid();
                    itemGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    itemGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var fn = App.Text(Path.GetFileName(file), 12.5, Brushes.White);
                    var dir = App.Text(Path.GetFileName(Path.GetDirectoryName(file) ?? ""), 11, App.Muted); dir.Margin = new Thickness(8, 0, 0, 0);
                    Grid.SetColumn(dir, 1);
                    itemGrid.Children.Add(fn); itemGrid.Children.Add(dir);
                    var item = new Border
                    {
                        Background = App.Surface, BorderBrush = App.Line, BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(7), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 5),
                        Child = itemGrid, Cursor = Cursors.Hand, ToolTip = file
                    };
                    item.MouseEnter += delegate { item.Background = App.Panel; item.BorderBrush = App.Accent; };
                    item.MouseLeave += delegate { item.Background = App.Surface; item.BorderBrush = App.Line; };
                    item.MouseLeftButtonUp += delegate { Open(file); };
                    sp.Children.Add(item);
                }
            }

            var ver = App.Text("v" + App.Version + (Trimmer.FindFfmpeg() != null ? "  ·  ffmpeg detected" : ""), 11, App.Muted);
            ver.Margin = new Thickness(0, 14, 0, 0);
            sp.Children.Add(ver);
            Content = sp;

            Drop += (s, e) =>
            {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0 && File.Exists(files[0])) Open(files[0]);
            };
        }

        void OpenFile()
        {
            var d = new OpenFileDialog { Filter = "Audio and video|*" + string.Join(";*", Setup.Exts) + "|All files|*.*" };
            if (d.ShowDialog(this) == true) Open(d.FileName);
        }

        void Open(string file)
        {
            var w = new EditorWindow(file);
            Application.Current.MainWindow = w;
            w.Show();
            Close();
        }
    }
}
