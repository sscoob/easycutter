// EasyCutter: right-click any audio/video file -> "Trim File".
// Single file, .NET Framework 4.8 (built into Windows 10/11), compiled by build.ps1.
// Note: the built-in compiler only knows C# 5, so no $"", ?. or => members here.
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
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
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.0.0.0")]

namespace EasyCutter
{
    static class App
    {
        public const string Version = "1.0.0";
        public static readonly Color AccentColor = Color.FromRgb(0xFF, 0xCC, 0x00);
        public static readonly Brush Accent = Freeze(new SolidColorBrush(AccentColor));
        public static readonly Brush Bg = Freeze(new SolidColorBrush(Color.FromRgb(0x0B, 0x0B, 0x0B)));
        public static readonly Brush Panel = Freeze(new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1C)));
        public static readonly Brush Muted = Freeze(new SolidColorBrush(Color.FromRgb(0x8A, 0x8A, 0x8A)));

        static Brush Freeze(Brush b) { b.Freeze(); return b; }

        [STAThread]
        static int Main(string[] args)
        {
            // Worker mode: EasyCutter.exe --trim <file> <startSec> <endSec>
            // Prints "progress <0..1>" lines, then the saved path. The editor runs saves this way.
            if (args.Length == 4 && args[0] == "--trim")
            {
                Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new System.Text.UTF8Encoding(false)) { AutoFlush = true });
                try
                {
                    var inv = CultureInfo.InvariantCulture;
                    string outp = Trimmer.Trim(args[1], double.Parse(args[2], inv), double.Parse(args[3], inv), p => Console.WriteLine("progress " + p.ToString(inv))).GetAwaiter().GetResult();
                    Console.WriteLine(outp);
                    return 0;
                }
                catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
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
        public static Border Button(string label, Brush bg, Brush fg, Action click)
        {
            var t = Text(label, 14, fg);
            t.FontWeight = FontWeights.SemiBold;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            var b = new Border { Background = bg, CornerRadius = new CornerRadius(8), Padding = new Thickness(16, 8, 16, 8), Child = t, Cursor = Cursors.Hand };
            b.MouseEnter += delegate { b.Opacity = 0.85; };
            b.MouseLeave += delegate { b.Opacity = 1; };
            b.MouseLeftButtonUp += delegate { click(); };
            return b;
        }

        public static string Fmt(double s)
        {
            s = Math.Round(Math.Max(0, s), 2);
            var t = TimeSpan.FromSeconds(s);
            if (t.TotalHours >= 1) return string.Format("{0}:{1:00}:{2:00}.{3:00}", (int)t.TotalHours, t.Minutes, t.Seconds, t.Milliseconds / 10);
            return string.Format("{0}:{1:00}.{2:00}", t.Minutes, t.Seconds, t.Milliseconds / 10);
        }
    }

    // ---------- Trimming ----------
    static class Trimmer
    {
        // Returns the saved file path. Order: Windows (same format) -> ffmpeg (same format) -> Windows (mp4/m4a).
        public static async Task<string> Trim(string src, double start, double end, Action<double> progress)
        {
            if (end - start < 0.05) throw new Exception("Selection is too short.");
            string ext = Path.GetExtension(src);
            try { return await Windows(src, start, end, progress, false); }
            catch (Exception) { }
            string ff = FindFfmpeg();
            if (ff != null)
            {
                try { return await Ffmpeg(ff, src, start, end, progress); }
                catch (Exception) { }
            }
            try { return await Windows(src, start, end, progress, true); }
            catch (Exception) { }
            throw new Exception("Windows can't trim " + ext + " files. Put ffmpeg.exe next to EasyCutter.exe (or on PATH) and try again.");
        }

        public static string OutPath(string src, string ext)
        {
            string dir = Path.GetDirectoryName(src), name = Path.GetFileNameWithoutExtension(src);
            string p = Path.Combine(dir, name + " (trim)" + ext);
            for (int i = 2; File.Exists(p); i++) p = Path.Combine(dir, name + " (trim " + i + ")" + ext);
            return p;
        }

        static async Task<string> Windows(string src, double start, double end, Action<double> progress, bool convert)
        {
            var inF = await Await(WS.StorageFile.GetFileFromPathAsync(src));
            var profile = await Await(WP.MediaEncodingProfile.CreateFromFileAsync(inF));
            string ext = Path.GetExtension(src).ToLowerInvariant();
            bool video = profile.Video != null && profile.Video.Width > 0;
            bool noContainer = profile.Container == null || string.IsNullOrEmpty(profile.Container.Subtype);

            if (convert || (noContainer && ext != ".wav"))
            {
                profile = video ? WP.MediaEncodingProfile.CreateMp4(WP.VideoEncodingQuality.Auto) : WP.MediaEncodingProfile.CreateM4a(WP.AudioEncodingQuality.High);
                ext = video ? ".mp4" : ".m4a";
            }
            else if (ext == ".wav")
            {
                var w = WP.MediaEncodingProfile.CreateWav(WP.AudioEncodingQuality.High);
                if (profile.Audio != null) w.Audio = profile.Audio;
                w.Video = null;
                profile = w;
            }
            if (!video) profile.Video = null;   // mp3 cover art etc.: keep it audio-only

            string outPath = OutPath(src, Path.GetExtension(src).ToLowerInvariant() == ext ? Path.GetExtension(src) : ext);
            var folder = await Await(WS.StorageFolder.GetFolderFromPathAsync(Path.GetDirectoryName(outPath)));
            var outF = await Await(folder.CreateFileAsync(Path.GetFileName(outPath), WS.CreationCollisionOption.FailIfExists));
            try
            {
                var t = new WT.MediaTranscoder();
                t.HardwareAccelerationEnabled = true;
                t.TrimStartTime = TimeSpan.FromSeconds(start);
                t.TrimStopTime = TimeSpan.FromSeconds(end);
                var prep = await Await(t.PrepareFileTranscodeAsync(inF, outF, profile));
                if (!prep.CanTranscode) throw new Exception("Cannot transcode: " + prep.FailureReason);
                var op = prep.TranscodeAsync();
                if (progress != null) op.Progress = (a, p) => progress(p / 100.0);
                var tcs = new TaskCompletionSource<bool>();
                op.Completed = (o, st) => Done(tcs, st, o.ErrorCode, true);
                await tcs.Task;
                if (new FileInfo(outPath).Length == 0) throw new Exception("Empty output.");
                return outPath;
            }
            catch
            {
                try { File.Delete(outPath); } catch { }
                throw;
            }
        }

        static Task<T> Await<T>(WF.IAsyncOperation<T> op)
        {
            var tcs = new TaskCompletionSource<T>();
            op.Completed = (o, st) =>
            {
                if (st == WF.AsyncStatus.Completed) tcs.SetResult(o.GetResults());
                else Done(tcs, st, o.ErrorCode, default(T));
            };
            return tcs.Task;
        }

        static void Done<T>(TaskCompletionSource<T> tcs, WF.AsyncStatus st, Exception err, T ok)
        {
            if (st == WF.AsyncStatus.Completed) tcs.SetResult(ok);
            else if (st == WF.AsyncStatus.Error) tcs.SetException(err ?? new Exception("Windows media error."));
            else tcs.SetCanceled();
        }

        public static string FindFfmpeg()
        {
            string here = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ffmpeg.exe");
            if (File.Exists(here)) return here;
            foreach (string d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            {
                try
                {
                    string p = Path.Combine(d.Trim().Trim('"'), "ffmpeg.exe");
                    if (d.Trim().Length > 0 && File.Exists(p)) return p;
                }
                catch { }
            }
            return null;
        }

        static Task<string> Ffmpeg(string ff, string src, double start, double end, Action<double> progress)
        {
            return Task.Run(() =>
            {
                var inv = CultureInfo.InvariantCulture;
                string outPath = OutPath(src, Path.GetExtension(src));
                double len = end - start;
                var psi = new ProcessStartInfo(ff, string.Format(inv, "-hide_banner -nostdin -y -ss {0:0.###} -i \"{1}\" -t {2:0.###} -map_metadata 0 \"{3}\"", start, src, len, outPath));
                psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.RedirectStandardError = true;
                var rx = new Regex(@"time=(\d+):(\d+):(\d+(\.\d+)?)");
                using (var p = Process.Start(psi))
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
                    if (p.ExitCode != 0 || !File.Exists(outPath) || new FileInfo(outPath).Length == 0)
                    {
                        try { File.Delete(outPath); } catch { }
                        throw new Exception("ffmpeg failed: " + last);
                    }
                }
                return outPath;
            });
        }

        // Duration via ffmpeg, used only when Windows can't preview the file.
        public static double FfmpegDuration(string ff, string src)
        {
            var psi = new ProcessStartInfo(ff, "-hide_banner -nostdin -i \"" + src + "\"");
            psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.RedirectStandardError = true;
            using (var p = Process.Start(psi))
            {
                string all = p.StandardError.ReadToEnd();
                p.WaitForExit();
                var m = Regex.Match(all, @"Duration: (\d+):(\d+):(\d+(\.\d+)?)");
                if (!m.Success) return 0;
                return int.Parse(m.Groups[1].Value) * 3600 + int.Parse(m.Groups[2].Value) * 60 + double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
            }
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
                // Bring a bundled ffmpeg.exe along if one sits next to the download.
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
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
            if (removeFiles && Directory.Exists(Dir))
            {
                // The exe can't delete itself while running: let a hidden cmd do it a moment later.
                var psi = new ProcessStartInfo("cmd.exe", "/c timeout /t 2 /nobreak >nul & rmdir /s /q \"" + Dir + "\"");
                psi.CreateNoWindow = true; psi.UseShellExecute = false;
                Process.Start(psi);
            }
        }
    }

    // ---------- Timeline: track, selection, two handles, playhead ----------
    class Timeline : FrameworkElement
    {
        public double Duration = 1, Start, End = 1, Pos;
        public event Action<double> Seek;
        public event Action Changed;
        int drag; // 0 none, 1 start, 2 end, 3 playhead
        const double Pad = 12;
        static readonly Brush Sel = MakeSel();
        static Brush MakeSel() { var b = new SolidColorBrush(Color.FromArgb(0x40, App.AccentColor.R, App.AccentColor.G, App.AccentColor.B)); b.Freeze(); return b; }

        public Timeline() { Height = 56; Cursor = Cursors.Hand; Focusable = false; }

        double X(double t) { return Pad + (ActualWidth - 2 * Pad) * (Duration > 0 ? t / Duration : 0); }
        double T(double x) { double v = (x - Pad) / Math.Max(1, ActualWidth - 2 * Pad) * Duration; return Math.Max(0, Math.Min(Duration, v)); }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight, top = 10, th = h - 20;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            dc.DrawRoundedRectangle(App.Panel, null, new Rect(Pad, top, Math.Max(0, w - 2 * Pad), th), 6, 6);
            double xs = X(Start), xe = X(End);
            dc.DrawRectangle(Sel, null, new Rect(xs, top, Math.Max(0, xe - xs), th));
            var edge = new Pen(App.Accent, 2); edge.Freeze();
            dc.DrawLine(edge, new Point(xs, top + 1), new Point(xe, top + 1));
            dc.DrawLine(edge, new Point(xs, top + th - 1), new Point(xe, top + th - 1));
            dc.DrawRoundedRectangle(App.Accent, null, new Rect(xs - 6, 2, 12, h - 4), 4, 4);
            dc.DrawRoundedRectangle(App.Accent, null, new Rect(xe - 6, 2, 12, h - 4), 4, 4);
            double xp = X(Pos);
            dc.DrawRectangle(Brushes.White, null, new Rect(xp - 1, 4, 2, h - 8));
        }

        int Hit(double x)
        {
            double ds = Math.Abs(x - X(Start)), de = Math.Abs(x - X(End));
            if (Math.Min(ds, de) > 12) return 3;
            if (ds < de) return 1;
            if (de < ds) return 2;
            return x <= X(Start) ? 1 : 2;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            CaptureMouse();
            Press(e.GetPosition(this).X);
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            double x = e.GetPosition(this).X;
            if (drag == 0) { Cursor = Hit(x) == 3 ? Cursors.Hand : Cursors.SizeWE; return; }
            Move(x);
        }

        // Pointer logic, separate from WPF events so tests can drive it.
        internal void Press(double x) { drag = Hit(x); Move(x); }
        internal void Release() { drag = 0; }

        internal void Move(double x)
        {
            double t = T(x);
            if (drag == 1) { Start = Math.Min(t, End - 0.05); if (Start < 0) Start = 0; t = Start; }
            else if (drag == 2) { End = Math.Max(t, Start + 0.05); if (End > Duration) End = Duration; t = End; }
            if (drag == 1 || drag == 2) { if (Changed != null) Changed(); }
            Pos = t;
            if (Seek != null) Seek(t);
            InvalidateVisual();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { Release(); ReleaseMouseCapture(); }
    }

    // ---------- Editor ----------
    class EditorWindow : Window
    {
        readonly string src;
        readonly MediaPlayer me = new MediaPlayer();   // MediaElement never opens audio-only files
        readonly Border video = new Border { Visibility = Visibility.Hidden };
        readonly Timeline tl = new Timeline();
        readonly TextBlock times, status, playIcon;
        readonly Border saveBtn;
        readonly Grid stage = new Grid();
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        bool playing, busy, canPreview;
        string lastSaved;

        public EditorWindow(string file)
        {
            src = file;
            Title = Path.GetFileName(file) + " - EasyCutter";
            Width = 760; Height = 270; MinWidth = 460; MinHeight = 230;
            Background = App.Bg; FontFamily = new FontFamily("Segoe UI");
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            App.DarkTitle(this);

            var root = new Grid { Margin = new Thickness(16) };
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Stage: video, or file name for audio.
            var name = App.Text(Path.GetFileName(file), 18, Brushes.White);
            name.HorizontalAlignment = HorizontalAlignment.Center; name.FontWeight = FontWeights.SemiBold;
            stage.Children.Add(name);
            stage.Children.Add(video);
            stage.Background = Brushes.Black;
            var stageBorder = new Border { CornerRadius = new CornerRadius(10), Background = Brushes.Black, Child = stage, ClipToBounds = true };
            root.Children.Add(stageBorder);

            Grid.SetRow(tl, 1); tl.Margin = new Thickness(0, 12, 0, 6);
            root.Children.Add(tl);

            // Bottom bar: play, times, save.
            var bar = new Grid();
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var play = App.Button("▶", App.Panel, Brushes.White, Toggle);
            playIcon = (TextBlock)play.Child; play.Width = 52;
            bar.Children.Add(play);
            times = App.Text("", 14, Brushes.White); times.Margin = new Thickness(14, 0, 8, 0);
            times.FontFamily = new FontFamily("Consolas, Segoe UI");
            Grid.SetColumn(times, 1); bar.Children.Add(times);
            saveBtn = App.Button("Save trim", App.Accent, Brushes.Black, Save);
            Grid.SetColumn(saveBtn, 2); bar.Children.Add(saveBtn);
            Grid.SetRow(bar, 2); root.Children.Add(bar);

            status = App.Text("Space play  ·  I / O set start / end  ·  ← → nudge  ·  Enter save", 12, App.Muted);
            status.Margin = new Thickness(2, 10, 0, 0);
            status.MouseLeftButtonUp += delegate { if (lastSaved != null) Process.Start("explorer.exe", "/select,\"" + lastSaved + "\""); };
            Grid.SetRow(status, 3); root.Children.Add(status);
            Content = root;

            tl.Seek += SeekTo;
            tl.Changed += UpdateTimes;
            me.MediaOpened += OnOpened;
            me.MediaFailed += OnFailed;
            me.MediaEnded += delegate { Pause(); };
            timer.Tick += Tick;
            Loaded += delegate { me.Open(new Uri(src)); };
            Closed += delegate { timer.Stop(); me.Close(); };
            PreviewKeyDown += OnKey;
            UpdateTimes();
        }

        void OnOpened(object s, EventArgs e)
        {
            canPreview = true;
            Begin(me.NaturalDuration.HasTimeSpan ? me.NaturalDuration.TimeSpan.TotalSeconds : 0);
            if (me.HasVideo && me.NaturalVideoWidth > 0)
            {
                ShowVideo();
                video.Visibility = Visibility.Visible;
                me.ScrubbingEnabled = true;   // video only: on audio-only files it stops them opening
                // Fit the window to the video's shape.
                var wa = SystemParameters.WorkArea;
                double h = Math.Min(wa.Height * 0.85, (Width - 32) * me.NaturalVideoHeight / me.NaturalVideoWidth + 200);
                Top = Math.Max(wa.Top, Top - (h - Height) / 2); Height = h;
            }
            timer.Start();
        }

        void ShowVideo()
        {
            var vd = new VideoDrawing { Player = me, Rect = new Rect(0, 0, me.NaturalVideoWidth, me.NaturalVideoHeight) };
            video.Background = new DrawingBrush(vd) { Stretch = Stretch.Uniform };
        }

        void OnFailed(object s, ExceptionEventArgs e)
        {
            // Windows can't play it. With ffmpeg we can still trim, just without preview.
            string ff = Trimmer.FindFfmpeg();
            double d = ff != null ? Trimmer.FfmpegDuration(ff, src) : 0;
            if (d > 0) { Begin(d); Status("Preview not supported for this format. Trimming still works.", false); }
            else { Status("Windows can't open this file (" + Path.GetExtension(src) + ").", false); busy = true; saveBtn.Opacity = 0.3; }
        }

        void Begin(double dur)
        {
            tl.Duration = Math.Max(0.1, dur); tl.Start = 0; tl.End = tl.Duration; tl.Pos = 0;
            UpdateTimes(); tl.InvalidateVisual();
        }

        void Tick(object s, EventArgs e)
        {
            if (!playing) return;
            double p = me.Position.TotalSeconds;
            if (p >= tl.End) { Pause(); p = tl.End; me.Position = TimeSpan.FromSeconds(p); }
            tl.Pos = p; tl.InvalidateVisual();
        }

        void SeekTo(double t)
        {
            tl.Pos = t;
            if (canPreview) me.Position = TimeSpan.FromSeconds(t);
            tl.InvalidateVisual();
        }

        void Toggle()
        {
            if (!canPreview) return;
            if (playing) { Pause(); return; }
            if (tl.Pos < tl.Start || tl.Pos >= tl.End - 0.05) SeekTo(tl.Start);
            me.Play(); playing = true; playIcon.Text = "❚❚";
        }

        void Pause() { me.Pause(); playing = false; playIcon.Text = "▶"; }

        void UpdateTimes()
        {
            times.Text = App.Fmt(tl.Start) + "  →  " + App.Fmt(tl.End) + "    " + (tl.End - tl.Start).ToString("0.00", CultureInfo.InvariantCulture) + "s";
            tl.InvalidateVisual();
        }

        void OnKey(object s, KeyEventArgs e)
        {
            double step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 1 : 0.1;
            switch (e.Key)
            {
                case Key.Space: Toggle(); break;
                case Key.I: case Key.OemOpenBrackets: tl.Start = Math.Min(tl.Pos, tl.End - 0.05); if (tl.Start < 0) tl.Start = 0; UpdateTimes(); break;
                case Key.O: case Key.OemCloseBrackets: tl.End = Math.Max(tl.Pos, tl.Start + 0.05); if (tl.End > tl.Duration) tl.End = tl.Duration; UpdateTimes(); break;
                case Key.Left: SeekTo(Math.Max(0, tl.Pos - step)); break;
                case Key.Right: SeekTo(Math.Min(tl.Duration, tl.Pos + step)); break;
                case Key.Enter: Save(); break;
                case Key.Escape: Close(); break;
                default: return;
            }
            e.Handled = true;
        }

        void Status(string text, bool link)
        {
            status.Text = text;
            status.Foreground = link ? App.Accent : App.Muted;
            status.Cursor = link ? Cursors.Hand : null;
            status.TextDecorations = link ? TextDecorations.Underline : null;
        }

        async void Save()
        {
            if (busy) return;
            busy = true; Pause(); lastSaved = null;
            var label = (TextBlock)saveBtn.Child;
            label.Text = "Saving…";
            Status("Trimming " + App.Fmt(tl.Start) + " → " + App.Fmt(tl.End), false);
            try
            {
                Action<double> prog = p => Dispatcher.BeginInvoke(new Action(() => label.Text = ((int)(p * 100)) + "%"));
                lastSaved = await Worker(tl.Start, tl.End, prog);
                Status("Saved " + Path.GetFileName(lastSaved) + "  ·  show in folder", true);
            }
            catch (Exception ex) { Status(ex.Message, false); }
            label.Text = "Save trim";
            busy = false;
        }

        // Saves run in a second copy of this exe: Windows' video transcoder stalls inside a process
        // whose preview player has the same file open. Closing this window doesn't stop the save.
        Task<string> Worker(double a, double b, Action<double> progress)
        {
            return Task.Run(() =>
            {
                var inv = CultureInfo.InvariantCulture;
                var psi = new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName,
                    string.Format(inv, "--trim \"{0}\" {1:0.###} {2:0.###}", src, a, b));
                psi.UseShellExecute = false; psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = System.Text.Encoding.UTF8;
                using (var p = Process.Start(psi))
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
            });
        }
    }

    // ---------- Shown when the exe is run directly ----------
    class HomeWindow : Window
    {
        public HomeWindow(string installError)
        {
            Title = "EasyCutter";
            Width = 440; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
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
            var ver = App.Text("v" + App.Version, 11, App.Muted); ver.Margin = new Thickness(0, 14, 0, 0);
            sp.Children.Add(ver);
            Content = sp;

            Drop += (s, e) =>
            {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0) Open(files[0]);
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
