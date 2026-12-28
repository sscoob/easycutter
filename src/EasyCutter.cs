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
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using WF = global::Windows.Foundation;
using WS = global::Windows.Storage;
using WT = global::Windows.Media.Transcoding;
using WP = global::Windows.Media.MediaProperties;

[assembly: System.Reflection.AssemblyTitle("EasyCutter")]
[assembly: System.Reflection.AssemblyProduct("EasyCutter")]
[assembly: System.Reflection.AssemblyVersion("1.8.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.8.0.0")]

namespace EasyCutter
{
    static class App
    {
        public const string Version = "1.8.0";
        public static readonly Color AccentColor = Color.FromRgb(0xFF, 0xCC, 0x00);
        public static readonly Brush Accent = Freeze(new SolidColorBrush(AccentColor));
        public static readonly Brush AccentHover = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xD8, 0x38)));
        public static readonly Brush AccentPress = Freeze(new SolidColorBrush(Color.FromRgb(0xE0, 0xB2, 0x00)));
        public static readonly Brush AccentDim = Freeze(new SolidColorBrush(Color.FromArgb(0x32, 0xFF, 0xCC, 0x00)));
        public static readonly Brush AccentSubtle = Freeze(new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xCC, 0x00)));
        public static readonly Brush Bg = Freeze(new SolidColorBrush(Color.FromRgb(0x0B, 0x0B, 0x0B)));
        public static readonly Brush Surface = Freeze(new SolidColorBrush(Color.FromRgb(0x13, 0x13, 0x13)));
        public static readonly Brush StageBg = Freeze(CreateStageBrush());
        public static readonly Brush Panel = Freeze(new SolidColorBrush(Color.FromRgb(0x1B, 0x1B, 0x1B)));
        public static readonly Brush PanelHover = Freeze(new SolidColorBrush(Color.FromRgb(0x27, 0x27, 0x27)));
        public static readonly Brush PanelPress = Freeze(new SolidColorBrush(Color.FromRgb(0x15, 0x15, 0x15)));
        public static readonly Brush Line = Freeze(new SolidColorBrush(Color.FromRgb(0x28, 0x28, 0x28)));
        public static readonly Brush LineSoft = Freeze(new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x1E)));
        public static readonly Brush Muted = Freeze(new SolidColorBrush(Color.FromRgb(0x8C, 0x8C, 0x8C)));
        public static readonly Brush Subtle = Freeze(new SolidColorBrush(Color.FromRgb(0x52, 0x52, 0x52)));
        public static readonly Brush DimOverlay = Freeze(new SolidColorBrush(Color.FromArgb(0x96, 0x00, 0x00, 0x00)));
        public static readonly Brush BadgeBg = Freeze(new SolidColorBrush(Color.FromArgb(0xCC, 0x10, 0x10, 0x10)));

        public static Brush Freeze(Brush b) { b.Freeze(); return b; }

        static Brush CreateStageBrush()
        {
            var g = new LinearGradientBrush();
            g.StartPoint = new Point(0.5, 0);
            g.EndPoint = new Point(0.5, 1);
            g.GradientStops.Add(new GradientStop(Color.FromRgb(0x12, 0x12, 0x12), 0));
            g.GradientStops.Add(new GradientStop(Color.FromRgb(0x09, 0x09, 0x09), 1));
            return g;
        }

        [STAThread]
        static int Main(string[] args)
        {
            // Worker mode: EasyCutter.exe --trim <file> <startSec> <endSec> [--split <t1,t2,...>] [--vol <0..2>] [--fade <sec>] [--speed <0.5..2>] [--normalize] [--cut-out] [--rotate <deg>] [--flip-h] [--fast] [--crop <x,y,w,h>] [--max-mb <mb>] [--audio-only] [--no-audio] [--format <.ext>] [--out <path>] [--stdin-cancel]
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
                        else if (a == "--speed" && i + 1 < args.Length) opt.Speed = Clamp(double.Parse(args[++i], inv), 0.5, 2.0);
                        else if (a == "--normalize") opt.Normalize = true;
                        else if (a == "--cut-out") opt.CutOut = true;
                        else if (a == "--rotate" && i + 1 < args.Length) opt.Rotate = ((int.Parse(args[++i], inv) % 360) + 360) % 360;
                        else if (a == "--flip-h") opt.FlipH = true;
                        else if (a == "--fast") opt.FastCopy = true;
                        else if (a == "--crop" && i + 1 < args.Length) ParseCrop(args[++i], opt);
                        else if (a == "--split" && i + 1 < args.Length) ParseSplits(args[++i], opt);
                        else if (a == "--max-mb" && i + 1 < args.Length) opt.MaxMB = Math.Max(0, double.Parse(args[++i], inv));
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
                    if (opt.Splits != null && opt.Splits.Count > 0)
                    {
                        var outs = Trimmer.TrimSplit(
                            src, start, end, opt,
                            p => { try { Console.WriteLine("progress " + p.ToString(inv)); } catch { } },
                            (idx, total) => { try { Console.WriteLine("part " + idx + "/" + total); } catch { } },
                            cts.Token).GetAwaiter().GetResult();
                        for (int i = 0; i < outs.Count; i++) { try { Console.WriteLine(outs[i]); } catch { } }
                    }
                    else
                    {
                        string outp = Trimmer.Trim(src, start, end, opt, p => { try { Console.WriteLine("progress " + p.ToString(inv)); } catch { } }, cts.Token).GetAwaiter().GetResult();
                        try { Console.WriteLine(outp); } catch { }
                    }
                    return 0;
                }
                catch (OperationCanceledException) { try { Console.Error.WriteLine("Cancelled."); } catch { } return 2; }
                catch (Exception e) { try { Console.Error.WriteLine(e.Message); } catch { } return 1; }
            }
            // Frame grab mode: EasyCutter.exe --frame <file> <sec> [--out <path>] [--rotate <deg>] [--crop <x,y,w,h>]
            if (args.Length >= 3 && args[0] == "--frame")
            {
                Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
                Console.SetError(new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true });
                try
                {
                    var inv = CultureInfo.InvariantCulture;
                    string src = args[1];
                    double pos = Math.Max(0, double.Parse(args[2], inv));
                    string customOut = null;
                    int rot = 0;
                    bool flipH = false;
                    var cropOpt = new TrimOptions();
                    for (int i = 3; i < args.Length; i++)
                    {
                        if (args[i] == "--out" && i + 1 < args.Length) customOut = args[++i];
                        else if (args[i] == "--rotate" && i + 1 < args.Length) rot = ((int.Parse(args[++i], inv) % 360) + 360) % 360;
                        else if (args[i] == "--flip-h") flipH = true;
                        else if (args[i] == "--crop" && i + 1 < args.Length) ParseCrop(args[++i], cropOpt);
                    }
                    string outp = Trimmer.GrabFrame(src, pos, customOut, rot, flipH, cropOpt.HasCrop ? cropOpt : null);
                    Console.WriteLine(outp);
                    return 0;
                }
                catch (Exception e) { try { Console.Error.WriteLine(e.Message); } catch { } return 1; }
            }
            if (args.Length == 1 && args[0] == "--install") { Setup.Install(); return 0; }
            if (args.Length == 1 && args[0] == "--uninstall") { Setup.Uninstall(true); return 0; }

            var app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            Window w;
            var initFiles = CollectMediaFiles(args);
            if (initFiles.Count > 0) w = new EditorWindow(initFiles[0], initFiles.Count > 1 ? initFiles : null);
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

        public static void ParseCrop(string raw, TrimOptions opt)
        {
            if (string.IsNullOrEmpty(raw) || opt == null) return;
            string[] parts = raw.Split(',');
            if (parts.Length != 4) return;
            var inv = CultureInfo.InvariantCulture;
            double x, y, w, h;
            if (!double.TryParse(parts[0], NumberStyles.Float, inv, out x)) return;
            if (!double.TryParse(parts[1], NumberStyles.Float, inv, out y)) return;
            if (!double.TryParse(parts[2], NumberStyles.Float, inv, out w)) return;
            if (!double.TryParse(parts[3], NumberStyles.Float, inv, out h)) return;
            w = Clamp(w, 0.05, 1.0);
            h = Clamp(h, 0.05, 1.0);
            x = Clamp(x, 0, 1.0 - w);
            y = Clamp(y, 0, 1.0 - h);
            opt.CropX = x; opt.CropY = y; opt.CropW = w; opt.CropH = h;
        }

        public static void ParseSplits(string raw, TrimOptions opt)
        {
            if (string.IsNullOrEmpty(raw) || opt == null) return;
            var inv = CultureInfo.InvariantCulture;
            var list = new List<double>();
            foreach (string part in raw.Split(','))
            {
                double v;
                if (double.TryParse(part.Trim(), NumberStyles.Float, inv, out v) && v > 0) list.Add(v);
            }
            if (list.Count > 0) { list.Sort(); opt.Splits = list; }
        }

        // Dark title bar + subtle dark border on Windows 10/11.
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
        public static void DarkTitle(Window w)
        {
            w.SourceInitialized += delegate
            {
                IntPtr hwnd = new WindowInteropHelper(w).Handle;
                int on = 1;
                DwmSetWindowAttribute(hwnd, 20, ref on, 4);
                int border = 0x00282828; // COLORREF BGR #282828 (Win11+)
                DwmSetWindowAttribute(hwnd, 34, ref border, 4);
            };
        }

        // Safe Windows taskbar progress via ITaskbarList3 (never crashes if shell lacks taskbar COM).
        [ComImport, Guid("EA1AFB91-9E28-4B86-90E9-9E9F8A5EEFAF"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ITaskbarList3
        {
            [PreserveSig] int HrInit();
            [PreserveSig] int AddTab(IntPtr hwnd);
            [PreserveSig] int DeleteTab(IntPtr hwnd);
            [PreserveSig] int ActivateTab(IntPtr hwnd);
            [PreserveSig] int SetActiveAlt(IntPtr hwnd);
            [PreserveSig] int MarkFullscreenWindow(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool full);
            [PreserveSig] int SetProgressValue(IntPtr hwnd, ulong done, ulong total);
            [PreserveSig] int SetProgressState(IntPtr hwnd, int state);
        }
        static ITaskbarList3 taskbar;
        static bool taskbarInit;
        public static void SetTaskbarProgress(Window w, double frac, bool active)
        {
            try
            {
                if (!taskbarInit)
                {
                    taskbarInit = true;
                    var t = Type.GetTypeFromCLSID(new Guid("56FDF344-FD6D-11d0-958A-006097C9A090"));
                    var obj = t != null ? Activator.CreateInstance(t) as ITaskbarList3 : null;
                    if (obj != null && obj.HrInit() == 0) taskbar = obj;
                }
                if (taskbar == null || w == null) return;
                IntPtr hwnd = new WindowInteropHelper(w).Handle;
                if (hwnd == IntPtr.Zero) return;
                if (!active) taskbar.SetProgressState(hwnd, 0); // TBPF_NOPROGRESS
                else
                {
                    taskbar.SetProgressState(hwnd, 2); // TBPF_NORMAL
                    taskbar.SetProgressValue(hwnd, (ulong)Math.Round(Clamp(frac, 0, 1) * 1000), 1000);
                }
            }
            catch { taskbar = null; }
        }

        public static TextBlock Text(string s, double size, Brush fg)
        {
            return new TextBlock { Text = s, FontSize = size, Foreground = fg, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        }

        // Flat clickable button (no WPF chrome) with real press tracking.
        public static Border Button(string label, Brush bg, Brush fg, Action click, string tip)
        {
            var t = Text(label, 13.5, fg);
            t.FontWeight = FontWeights.SemiBold;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            bool isAccent = bg == Accent;
            var b = new Border
            {
                Background = bg, CornerRadius = new CornerRadius(8), Padding = new Thickness(16, 0, 16, 0),
                Height = 34, Child = t, Cursor = Cursors.Hand, ToolTip = tip, VerticalAlignment = VerticalAlignment.Center
            };
            bool down = false;
            b.MouseEnter += delegate { b.Background = isAccent ? AccentHover : PanelHover; };
            b.MouseLeave += delegate { down = false; b.Background = bg; };
            b.MouseLeftButtonDown += (s, e) => { down = true; b.Background = isAccent ? AccentPress : PanelPress; e.Handled = true; };
            b.MouseLeftButtonUp += (s, e) =>
            {
                bool fire = down;
                down = false;
                b.Background = b.IsMouseOver ? (isAccent ? AccentHover : PanelHover) : bg;
                e.Handled = true;
                if (fire && click != null) click();
            };
            return b;
        }

        public static Border Button(string label, Brush bg, Brush fg, Action click) { return Button(label, bg, fg, click, null); }

        // Compact pill toggle / cycler button with optional crisp vector icon and press tracking.
        public static Border Pill(string label, Action click, Action rightClick, string tip) { return Pill(null, label, click, rightClick, tip); }

        public static Border Pill(Geometry iconGeo, string label, Action click, Action rightClick, string tip)
        {
            var t = Text(label, 12.2, Brushes.White);
            t.FontWeight = FontWeights.Medium;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            UIElement content = t;
            if (iconGeo != null)
            {
                var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                var ic = new VectorIcon(iconGeo, 12, Brushes.White) { Margin = new Thickness(0, 0, string.IsNullOrEmpty(label) ? 0 : 5, 0) };
                sp.Children.Add(ic);
                if (!string.IsNullOrEmpty(label)) sp.Children.Add(t);
                content = sp;
            }
            var b = new Border
            {
                Background = Panel, BorderBrush = Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7), Padding = new Thickness(10, 0, 10, 0), Height = 28,
                Child = content, Cursor = Cursors.Hand, ToolTip = tip, VerticalAlignment = VerticalAlignment.Center
            };
            Brush normal = null;
            bool downL = false, downR = false;
            b.MouseEnter += delegate { if (!(b.Tag is bool && (bool)b.Tag)) normal = b.Background; b.Background = PanelHover; };
            b.MouseLeave += delegate { downL = false; downR = false; b.Background = b.Tag is bool && (bool)b.Tag ? AccentDim : (normal ?? Panel); };
            b.MouseLeftButtonDown += (s, e) => { downL = true; b.Background = PanelPress; e.Handled = true; };
            b.MouseLeftButtonUp += (s, e) =>
            {
                bool fire = downL;
                downL = false;
                b.Background = b.IsMouseOver ? PanelHover : (b.Tag is bool && (bool)b.Tag ? AccentDim : (normal ?? Panel));
                e.Handled = true;
                if (fire && click != null) click();
            };
            b.MouseRightButtonDown += (s, e) => { downR = true; e.Handled = true; };
            if (rightClick != null) b.MouseRightButtonUp += (s, e) =>
            {
                bool fire = downR;
                downR = false;
                e.Handled = true;
                if (fire) rightClick();
            };
            return b;
        }

        public static string GetPillText(Border b)
        {
            var tb = b.Child as TextBlock;
            if (tb != null) return tb.Text;
            var sp = b.Child as StackPanel;
            if (sp != null)
                foreach (UIElement c in sp.Children)
                    if (c is TextBlock) return ((TextBlock)c).Text;
            return "";
        }

        public static void SetPillActive(Border b, bool active, string label)
        {
            b.Tag = active;
            b.Background = active ? AccentDim : Panel;
            b.BorderBrush = active ? Accent : Line;
            Brush fg = active ? Accent : Brushes.White;
            var tb = b.Child as TextBlock;
            if (tb != null)
            {
                if (label != null) tb.Text = label;
                tb.Foreground = fg;
                return;
            }
            var sp = b.Child as StackPanel;
            if (sp != null)
            {
                foreach (UIElement c in sp.Children)
                {
                    var txt = c as TextBlock;
                    if (txt != null) { if (label != null) txt.Text = label; txt.Foreground = fg; }
                    var ic = c as VectorIcon;
                    if (ic != null) ic.SetBrush(fg);
                }
            }
        }

        public static void SetPillEnabled(Border b, bool enabled)
        {
            b.IsHitTestVisible = enabled;
            b.Opacity = enabled ? 1.0 : 0.35;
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

        public static List<string> CollectMediaFiles(string[] inputs)
        {
            var res = new List<string>();
            if (inputs == null || inputs.Length == 0) return res;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var allowed = new HashSet<string>(Setup.Exts, StringComparer.OrdinalIgnoreCase);
            bool singleExplicit = inputs.Length == 1 && File.Exists(inputs[0]);
            foreach (string raw in inputs)
            {
                if (string.IsNullOrWhiteSpace(raw) || raw.StartsWith("--")) continue;
                try
                {
                    if (File.Exists(raw))
                    {
                        string full = Path.GetFullPath(raw);
                        if ((singleExplicit || allowed.Contains(Path.GetExtension(full))) && seen.Add(full)) res.Add(full);
                    }
                    else if (Directory.Exists(raw))
                    {
                        var dirFiles = new List<string>();
                        foreach (string f in Directory.GetFiles(raw))
                            if (allowed.Contains(Path.GetExtension(f))) dirFiles.Add(Path.GetFullPath(f));
                        dirFiles.Sort(StringComparer.OrdinalIgnoreCase);
                        foreach (string f in dirFiles) if (seen.Add(f)) res.Add(f);
                    }
                }
                catch { }
            }
            return res;
        }

        public static List<string> GetClipboardMediaFiles()
        {
            try
            {
                if (Clipboard.ContainsFileDropList())
                {
                    var list = Clipboard.GetFileDropList();
                    if (list != null && list.Count > 0)
                    {
                        var arr = new string[list.Count];
                        list.CopyTo(arr, 0);
                        var files = CollectMediaFiles(arr);
                        if (files.Count > 0) return files;
                    }
                }
                if (Clipboard.ContainsText())
                {
                    string raw = (Clipboard.GetText() ?? "").Trim().Trim('"');
                    if (raw.Length > 2 && raw.Length < 400 && raw.IndexOf('\n') < 0)
                    {
                        var files = CollectMediaFiles(new[] { raw });
                        if (files.Count > 0) return files;
                    }
                }
            }
            catch { }
            return new List<string>();
        }

        public static string GetClipboardMediaFile()
        {
            var files = GetClipboardMediaFiles();
            return files.Count > 0 ? files[0] : null;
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

        public static void ClearRecent()
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(KeyPath))
                    k.SetValue("Recent", "");
            }
            catch { }
        }

        public static void RemoveRecent(string path)
        {
            try
            {
                string full = Path.GetFullPath(path);
                var list = GetRecent();
                list.RemoveAll(x => string.Equals(x, full, StringComparison.OrdinalIgnoreCase));
                using (var k = Registry.CurrentUser.CreateSubKey(KeyPath))
                    k.SetValue("Recent", string.Join("\n", list.ToArray()));
            }
            catch { }
        }

        public static double WindowWidth
        {
            get
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(KeyPath))
                    {
                        if (k == null) return 790;
                        object v = k.GetValue("WindowWidth");
                        double d;
                        if (v != null && double.TryParse(v.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                            return App.Clamp(d, 680, 1600);
                    }
                }
                catch { }
                return 790;
            }
            set
            {
                try { using (var k = Registry.CurrentUser.CreateSubKey(KeyPath)) k.SetValue("WindowWidth", ((int)Math.Round(App.Clamp(value, 680, 1600))).ToString(CultureInfo.InvariantCulture)); }
                catch { }
            }
        }

        public static string LastDirectory
        {
            get
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(KeyPath))
                    {
                        string d = k != null ? k.GetValue("LastDirectory", "") as string : null;
                        if (!string.IsNullOrEmpty(d) && Directory.Exists(d)) return d;
                    }
                }
                catch { }
                return null;
            }
            set
            {
                try
                {
                    if (!string.IsNullOrEmpty(value) && Directory.Exists(value))
                        using (var k = Registry.CurrentUser.CreateSubKey(KeyPath)) k.SetValue("LastDirectory", value);
                }
                catch { }
            }
        }
    }

    // ---------- Trim options & Media info ----------
    class TrimOptions
    {
        public double Volume = 1.0;     // 0.0 (mute) .. 2.0 (200% boost)
        public double Fade = 0.0;       // fade in & out seconds
        public double Speed = 1.0;      // 0.5 .. 2.0 export speed
        public bool Normalize = false;  // auto-level loudness (loudnorm / WAV peak)
        public bool CutOut = false;     // true = remove [start..end] and join the rest
        public int Rotate = 0;          // clockwise video rotation: 0, 90, 180, 270
        public bool FlipH = false;      // horizontal video mirror (hflip)
        public bool FastCopy = false;   // instant lossless stream copy (-c copy, no re-encode)
        public double CropX = 0, CropY = 0, CropW = 1, CropH = 1; // normalized post-rotation crop rect
        public double MaxMB = 0.0;      // optional target file size cap in MB (e.g. 10 for Discord)
        public bool AudioOnly = false;  // extract audio from video
        public bool NoAudio = false;    // strip audio from video
        public string Format = null;    // optional target extension, e.g. ".mp3", ".wav", ".gif"
        public string CustomOut = null; // optional explicit output path (Save As)
        public List<double> Splits = null; // optional split timestamps inside (start, end)
        public int PartIndex = 0;       // 1-based part number when splitting into multiple clips

        public bool HasCrop
        {
            get { return CropX > 0.002 || CropY > 0.002 || CropW < 0.998 || CropH < 0.998; }
        }

        public TrimOptions CloneForPart(int partIndex, string customOut)
        {
            return new TrimOptions
            {
                Volume = Volume, Fade = Fade, Speed = Speed, Normalize = Normalize,
                CutOut = false, Rotate = Rotate, FlipH = FlipH, FastCopy = FastCopy,
                CropX = CropX, CropY = CropY, CropW = CropW, CropH = CropH,
                MaxMB = MaxMB, AudioOnly = AudioOnly, NoAudio = NoAudio,
                Format = Format, CustomOut = customOut, Splits = null, PartIndex = partIndex
            };
        }
    }

    struct MediaInfo
    {
        public double Duration;
        public bool HasVideo;
        public bool HasAudio;
        public int Width;
        public int Height;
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

        // Splits [start..end] at sorted interior split points into N numbered clips (part 1..N).
        public static async Task<List<string>> TrimSplit(string src, double start, double end, TrimOptions opt, Action<double> progress, Action<int, int> onPart, CancellationToken ct)
        {
            if (opt == null) opt = new TrimOptions();
            if (opt.CutOut) throw new Exception("Split mode cannot be combined with Cut out.");
            if (end - start < 0.1) throw new Exception("Selection is too short to split.");
            ct.ThrowIfCancellationRequested();

            var points = new List<double>();
            points.Add(start);
            if (opt.Splits != null)
            {
                var sorted = new List<double>(opt.Splits);
                sorted.Sort();
                for (int i = 0; i < sorted.Count; i++)
                {
                    double t = sorted[i];
                    if (t > points[points.Count - 1] + 0.05 && t < end - 0.05) points.Add(t);
                }
            }
            points.Add(end);

            int total = points.Count - 1;
            var results = new List<string>(total);
            if (total == 1)
            {
                results.Add(await Trim(src, start, end, opt.CloneForPart(0, opt.CustomOut), progress, ct));
                return results;
            }

            try
            {
                for (int i = 0; i < total; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    if (onPart != null) onPart(i + 1, total);
                    string partCustom = null;
                    if (!string.IsNullOrEmpty(opt.CustomOut))
                    {
                        string dir = Path.GetDirectoryName(opt.CustomOut);
                        string stem = Path.GetFileNameWithoutExtension(opt.CustomOut);
                        string cext = Path.GetExtension(opt.CustomOut);
                        partCustom = Path.Combine(dir ?? "", stem + " (part " + (i + 1) + ")" + cext);
                    }
                    var partOpt = opt.CloneForPart(i + 1, partCustom);
                    int segIdx = i;
                    Action<double> segProg = p => { if (progress != null) progress((segIdx + App.Clamp(p, 0, 1)) / total); };
                    string path = await Trim(src, points[i], points[i + 1], partOpt, segProg, ct);
                    results.Add(path);
                }
                return results;
            }
            catch
            {
                if (ct.IsCancellationRequested)
                    for (int i = 0; i < results.Count; i++) { try { File.Delete(results[i]); } catch { } }
                throw;
            }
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
            bool hasSpeed = Math.Abs(opt.Speed - 1.0) > 0.005;
            bool hasLimit = opt.MaxMB > 0.1;
            bool hasRotate = (opt.Rotate == 90 || opt.Rotate == 180 || opt.Rotate == 270);
            bool hasFlip = opt.FlipH;
            bool hasCrop = opt.HasCrop;
            bool hasFormat = !string.IsNullOrEmpty(opt.Format) && !opt.Format.Equals(srcExtLow, StringComparison.OrdinalIgnoreCase);
            bool customDiffExt = !string.IsNullOrEmpty(opt.CustomOut) && !Path.GetExtension(opt.CustomOut).Equals(srcExtLow, StringComparison.OrdinalIgnoreCase);
            string ff = FindFfmpeg();

            if (opt.FastCopy)
            {
                if (hasVol || hasFade || hasSpeed || opt.Normalize || hasLimit || opt.CutOut || hasRotate || hasFlip || hasCrop || hasFormat || customDiffExt || opt.AudioOnly)
                    throw new Exception("Fast stream copy cannot be combined with filters or format conversion.");
                if (ff == null)
                    throw new Exception("Fast stream copy needs ffmpeg.exe next to EasyCutter.exe (or on PATH).");
                return await Ffmpeg(ff, src, start, end, opt, srcExtLow, progress, ct);
            }

            string wantExt = srcExtLow;
            if (!string.IsNullOrEmpty(opt.CustomOut) && Path.GetExtension(opt.CustomOut).Length > 0)
                wantExt = Path.GetExtension(opt.CustomOut).ToLowerInvariant();
            else if (!string.IsNullOrEmpty(opt.Format))
                wantExt = opt.Format.StartsWith(".") ? opt.Format.ToLowerInvariant() : "." + opt.Format.ToLowerInvariant();
            else if (opt.AudioOnly)
                wantExt = ff != null ? ".mp3" : ".m4a";

            bool needsEffects = hasVol || hasFade || hasSpeed || opt.Normalize || hasLimit || opt.CutOut || hasRotate || hasFlip || hasCrop;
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

            // Pure C# WAV fallback for volume/fade/normalize/cut-out without ffmpeg
            if (srcExtLow == ".wav" && !opt.NoAudio && !hasLimit && !hasRotate && !hasFlip && !hasCrop && !hasSpeed && (wantExt == ".wav" || wantExt == ""))
            {
                try { return await TrimWavNative(src, start, end, opt, progress, ct); }
                catch (OperationCanceledException) { throw; }
                catch (Exception) { }
            }

            // Windows native fallback for AudioOnly (m4a/wav) or NoAudio when no gain/fade/cut-out/rotate/flip/crop/speed needed
            if (!needsEffects && (opt.AudioOnly || opt.NoAudio || wantExt == ".mp4" || wantExt == ".m4a" || wantExt == ".wav"))
            {
                try { return await Windows(src, start, end, opt, progress, wantExt != srcExtLow, ct); }
                catch (OperationCanceledException) { throw; }
                catch (Exception) { }
            }

            if (ffErr != null) throw new Exception(ffErr);
            if (opt.CutOut)
                throw new Exception("Cut-out mode on " + srcExt + " needs ffmpeg.exe next to EasyCutter.exe (or on PATH).");
            if (hasCrop)
                throw new Exception("Video cropping needs ffmpeg.exe next to EasyCutter.exe (or on PATH).");
            if (hasRotate || hasFlip)
                throw new Exception("Video rotation and flip need ffmpeg.exe next to EasyCutter.exe (or on PATH).");
            if (hasSpeed)
                throw new Exception("Speed adjustment needs ffmpeg.exe next to EasyCutter.exe (or on PATH).");
            if (hasLimit)
                throw new Exception("Size limit compression needs ffmpeg.exe next to EasyCutter.exe (or on PATH).");
            if (needsEffects)
                throw new Exception("Volume adjustment, normalize, and fades need ffmpeg.exe next to EasyCutter.exe (or on PATH).");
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
            string suffix = opt.PartIndex > 0
                ? "part " + opt.PartIndex
                : (ext == ".gif" ? "clip" : (opt.AudioOnly ? "audio" : (opt.NoAudio ? "muted" : (opt.CutOut ? "cut" : "trim"))));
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
                    {
                        info.HasVideo = true;
                        var dm = Regex.Match(line, @",\s*(\d{2,5})x(\d{2,5})(?:\s|,|\[|$)");
                        if (dm.Success && info.Width == 0)
                        {
                            int.TryParse(dm.Groups[1].Value, out info.Width);
                            int.TryParse(dm.Groups[2].Value, out info.Height);
                        }
                    }
                }
            }
            return info;
        }

        public static double FfmpegDuration(string ff, string src) { return ProbeFfmpeg(ff, src).Duration; }

        public static string RotateFilter(int deg)
        {
            if (deg == 90) return "transpose=1";
            if (deg == 180) return "transpose=1,transpose=1";
            if (deg == 270) return "transpose=2";
            return null;
        }

        public static string CropFilter(TrimOptions opt)
        {
            if (opt == null || !opt.HasCrop) return null;
            var inv = CultureInfo.InvariantCulture;
            double cw = App.Clamp(opt.CropW, 0.05, 1.0);
            double ch = App.Clamp(opt.CropH, 0.05, 1.0);
            double cx = App.Clamp(opt.CropX, 0, 1.0 - cw);
            double cy = App.Clamp(opt.CropY, 0, 1.0 - ch);
            return string.Format(inv, "crop=trunc(iw*{0:0.####}/2)*2:trunc(ih*{1:0.####}/2)*2:trunc(iw*{2:0.####}):trunc(ih*{3:0.####})", cw, ch, cx, cy);
        }

        static Task<string> Ffmpeg(string ff, string src, double start, double end, TrimOptions opt, string wantExt, Action<double> progress, CancellationToken ct)
        {
            return Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                var inv = CultureInfo.InvariantCulture;
                var info = ProbeFfmpeg(ff, src);
                if (opt.AudioOnly && !info.HasAudio) throw new NoAudioException();

                string ext = string.IsNullOrEmpty(wantExt) ? Path.GetExtension(src).ToLowerInvariant() : wantExt.ToLowerInvariant();
                bool isGif = ext == ".gif";
                if (isGif && !info.HasVideo) throw new Exception("GIF export needs a video track.");
                string outPath = ResolveOutPath(src, ext, opt);

                bool keepVideo = info.HasVideo && !opt.AudioOnly && ext != ".mp3" && ext != ".wav" && ext != ".m4a" && ext != ".ogg" && ext != ".opus" && ext != ".flac";
                bool keepAudio = info.HasAudio && !opt.NoAudio && !isGif;

                // Resolve Cut-Out mode: if one side is empty, collapse to a fast single-segment trim
                bool doConcat = false;
                double cutS = start, cutE = end;
                double len = end - start;
                if (opt.CutOut)
                {
                    double dur = info.Duration > 0 ? info.Duration : end;
                    double s1 = App.Clamp(start, 0, dur);
                    double e1 = App.Clamp(end, s1, dur);
                    bool hasLeft = s1 > 0.05;
                    bool hasRight = (dur - e1) > 0.05;
                    if (!hasLeft && !hasRight) throw new Exception("Nothing left to keep — shrink the cut-out range.");
                    if (hasLeft && hasRight) { doConcat = true; cutS = s1; cutE = e1; len = s1 + (dur - e1); }
                    else if (hasLeft) { start = 0; end = s1; len = s1; }
                    else { start = e1; end = dur; len = dur - e1; }
                }

                double speed = App.Clamp(opt.Speed, 0.5, 2.0);
                bool hasSpeed = Math.Abs(speed - 1.0) > 0.005;
                double outLen = Math.Max(0.05, len / speed);
                double fade = opt.Fade > 0.005 ? Math.Min(opt.Fade, outLen / 2.0) : 0;
                double fadeOutStart = Math.Max(0, outLen - fade);
                bool fitSize = keepVideo && !isGif && opt.MaxMB > 0.1;
                int vBitrateKbps = 0, aBitrateKbps = 128;
                if (fitSize)
                {
                    double totalKbps = (opt.MaxMB * 8192.0 * 0.88) / Math.Max(0.5, outLen);
                    aBitrateKbps = !keepAudio ? 0 : (totalKbps > 340 ? 128 : (totalKbps > 180 ? 96 : 64));
                    vBitrateKbps = (int)Math.Max(120, Math.Floor(totalKbps - aBitrateKbps));
                }

                string rotVf = keepVideo ? RotateFilter(opt.Rotate) : null;
                string cropVf = keepVideo ? CropFilter(opt) : null;
                var vfList = new List<string>();
                if (rotVf != null) vfList.Add(rotVf);
                if (keepVideo && opt.FlipH) vfList.Add("hflip");
                if (cropVf != null) vfList.Add(cropVf);
                if (hasSpeed) vfList.Add(string.Format(inv, "setpts=(PTS-STARTPTS)/{0:0.###}", speed));
                if (!isGif)
                {
                    if (fitSize && vBitrateKbps < 350) vfList.Add("scale=-2:'min(480,ih)'");
                    else if (fitSize && vBitrateKbps < 850) vfList.Add("scale=-2:'min(720,ih)'");
                }
                if (fade > 0.005)
                    vfList.Add(string.Format(inv, "fade=t=in:st=0:d={0:0.###},fade=t=out:st={1:0.###}:d={0:0.###}", fade, fadeOutStart));

                var afList = new List<string>();
                if (keepAudio)
                {
                    if (hasSpeed) afList.Add(string.Format(inv, "atempo={0:0.###}", speed));
                    if (opt.Normalize && opt.Volume > 0.005) afList.Add("loudnorm=I=-16:TP=-1.5:LRA=11");
                    if (opt.Volume <= 0.005) afList.Add("volume=0");
                    else if (Math.Abs(opt.Volume - 1.0) > 0.005) afList.Add("volume=" + opt.Volume.ToString("0.###", inv));
                    if (fade > 0.005)
                        afList.Add(string.Format(inv, "afade=t=in:st=0:d={0:0.###},afade=t=out:st={1:0.###}:d={0:0.###}", fade, fadeOutStart));
                }

                var sb = new StringBuilder();
                if (opt.FastCopy)
                {
                    sb.AppendFormat(inv, "-hide_banner -nostdin -y -ss {0:0.###} -i \"{1}\" -t {2:0.###} -c copy -avoid_negative_ts make_zero", start, src, len);
                    if (!keepVideo) sb.Append(" -vn");
                    if (!keepAudio) sb.Append(" -an");
                    if (ext == ".mp4" || ext == ".mov" || ext == ".m4v" || ext == ".m4a") sb.Append(" -movflags +faststart");
                }
                else if (doConcat)
                {
                    sb.AppendFormat(inv, "-hide_banner -nostdin -y -i \"{0}\"", src);
                    var fc = new List<string>();
                    if (keepVideo)
                    {
                        fc.Add(string.Format(inv, "[0:v]trim=0:{0:0.###},setpts=PTS-STARTPTS[v0]", cutS));
                        fc.Add(string.Format(inv, "[0:v]trim={0:0.###},setpts=PTS-STARTPTS[v1]", cutE));
                        fc.Add("[v0][v1]concat=n=2:v=1:a=0[vc]");
                        if (isGif)
                        {
                            string pre = vfList.Count > 0 ? string.Join(",", vfList.ToArray()) + "," : "";
                            fc.Add("[vc]" + pre + "fps=15,scale='min(640,iw)':-2:flags=lanczos,split[s0][s1];[s0]palettegen=stats_mode=diff[p];[s1][p]paletteuse=dither=bayer:bayer_scale=3[vout]");
                        }
                        else if (vfList.Count > 0)
                            fc.Add("[vc]" + string.Join(",", vfList.ToArray()) + "[vout]");
                    }
                    if (keepAudio)
                    {
                        fc.Add(string.Format(inv, "[0:a]atrim=0:{0:0.###},asetpts=PTS-STARTPTS[a0]", cutS));
                        fc.Add(string.Format(inv, "[0:a]atrim={0:0.###},asetpts=PTS-STARTPTS[a1]", cutE));
                        fc.Add("[a0][a1]concat=n=2:v=0:a=1[ac]");
                        if (afList.Count > 0)
                            fc.Add("[ac]" + string.Join(",", afList.ToArray()) + "[aout]");
                    }
                    sb.Append(" -filter_complex \"" + string.Join(";", fc.ToArray()) + "\"");
                    if (keepVideo) sb.Append(isGif || vfList.Count > 0 ? " -map \"[vout]\"" : " -map \"[vc]\"");
                    else sb.Append(" -vn");
                    if (keepAudio) sb.Append(afList.Count > 0 ? " -map \"[aout]\"" : " -map \"[ac]\"");
                    else sb.Append(" -an");
                }
                else
                {
                    if (hasSpeed)
                        sb.AppendFormat(inv, "-hide_banner -nostdin -y -ss {0:0.###} -t {2:0.###} -i \"{1}\"", start, src, len);
                    else
                        sb.AppendFormat(inv, "-hide_banner -nostdin -y -ss {0:0.###} -i \"{1}\" -t {2:0.###}", start, src, len);
                    if (!keepVideo) sb.Append(" -vn");
                    if (!keepAudio) sb.Append(" -an");

                    if (isGif)
                    {
                        string pre = vfList.Count > 0 ? string.Join(",", vfList.ToArray()) + "," : "";
                        sb.AppendFormat(" -vf \"{0}fps=15,scale='min(640,iw)':-2:flags=lanczos,split[s0][s1];[s0]palettegen=stats_mode=diff[p];[s1][p]paletteuse=dither=bayer:bayer_scale=3\"", pre);
                    }
                    else if (keepVideo && vfList.Count > 0)
                        sb.Append(" -vf \"" + string.Join(",", vfList.ToArray()) + "\"");

                    if (keepAudio && afList.Count > 0)
                        sb.Append(" -af \"" + string.Join(",", afList.ToArray()) + "\"");
                }

                if (opt.FastCopy)
                {
                    // Stream copy already configured above
                }
                else if (ext == ".mp3") sb.Append(" -c:a libmp3lame -q:a 2");
                else if (ext == ".m4a") sb.Append(" -c:a aac -b:a 192k -movflags +faststart");
                else if (keepVideo && (ext == ".mp4" || ext == ".mov" || ext == ".m4v"))
                {
                    if (fitSize)
                    {
                        sb.AppendFormat(inv, " -c:v libx264 -b:v {0}k -maxrate {1}k -bufsize {2}k -preset veryfast -pix_fmt yuv420p -movflags +faststart",
                            vBitrateKbps, (int)(vBitrateKbps * 1.2), vBitrateKbps * 2);
                        if (keepAudio) sb.AppendFormat(inv, " -c:a aac -b:a {0}k", aBitrateKbps);
                    }
                    else
                    {
                        sb.Append(" -c:v libx264 -preset veryfast -crf 20 -pix_fmt yuv420p -movflags +faststart");
                    }
                }
                else if (fitSize)
                {
                    sb.AppendFormat(inv, " -b:v {0}k -maxrate {1}k -bufsize {2}k", vBitrateKbps, (int)(vBitrateKbps * 1.2), vBitrateKbps * 2);
                    if (keepAudio) sb.AppendFormat(inv, " -b:a {0}k", aBitrateKbps);
                }

                if (!isGif) sb.Append(" -map_metadata 0");
                sb.AppendFormat(" \"{0}\"", outPath);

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
                            progress(Math.Min(1, (int.Parse(m.Groups[1].Value) * 3600 + int.Parse(m.Groups[2].Value) * 60 + double.Parse(m.Groups[3].Value, inv)) / outLen));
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

        // Instant still frame grab from video at posSec (ffmpeg, optional rotation, flip & crop).
        public static string GrabFrame(string src, double posSec, string customOut, int rotateDeg, bool flipH, TrimOptions cropOpt)
        {
            string ff = FindFfmpeg();
            if (ff == null) throw new Exception("Frame grab needs ffmpeg.exe next to EasyCutter.exe (or on PATH).");
            var info = ProbeFfmpeg(ff, src);
            if (!info.HasVideo) throw new Exception("This file has no video track.");

            var t = TimeSpan.FromSeconds(Math.Max(0, posSec));
            string tag = string.Format("frame {0}m{1:00}s", (int)t.TotalMinutes, t.Seconds);
            string outPath = !string.IsNullOrEmpty(customOut) ? customOut : OutPath(src, ".png", tag);
            string dir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var inv = CultureInfo.InvariantCulture;
            var filters = new List<string>();
            string rot = RotateFilter(rotateDeg);
            if (rot != null) filters.Add(rot);
            if (flipH) filters.Add("hflip");
            string crop = CropFilter(cropOpt);
            if (crop != null) filters.Add(crop);
            string vf = filters.Count > 0 ? " -vf \"" + string.Join(",", filters.ToArray()) + "\"" : "";
            string args = string.Format(inv, "-hide_banner -nostdin -y -ss {0:0.###} -i \"{1}\" -frames:v 1{2} -q:v 2 \"{3}\"", Math.Max(0, posSec), src, vf, outPath);
            var psi = new ProcessStartInfo(ff, args);
            psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.RedirectStandardError = true;
            using (var p = Process.Start(psi))
            {
                string err = p.StandardError.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0 || !File.Exists(outPath) || new FileInfo(outPath).Length == 0)
                {
                    try { File.Delete(outPath); } catch { }
                    throw new Exception("Could not save frame: " + err.Trim());
                }
            }
            return outPath;
        }

        public static string GrabFrame(string src, double posSec, string customOut, int rotateDeg, TrimOptions cropOpt) { return GrabFrame(src, posSec, customOut, rotateDeg, false, cropOpt); }
        public static string GrabFrame(string src, double posSec, string customOut, int rotateDeg) { return GrabFrame(src, posSec, customOut, rotateDeg, false, null); }
        public static string GrabFrame(string src, double posSec, string customOut) { return GrabFrame(src, posSec, customOut, 0, false, null); }

        // Pure C# 16-bit PCM WAV trimmer with exact volume, peak normalize, fade & cut-out (works without ffmpeg.exe).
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
                    var ranges = new List<long[]>();
                    if (opt.CutOut)
                    {
                        if (fStart > 0) ranges.Add(new[] { 0L, fStart });
                        if (totalFrames - fEnd > 0) ranges.Add(new[] { fEnd, totalFrames });
                    }
                    else
                    {
                        if (fEnd - fStart > 0) ranges.Add(new[] { fStart, fEnd });
                    }
                    long outFrames = 0;
                    for (int r = 0; r < ranges.Count; r++) outFrames += (ranges[r][1] - ranges[r][0]);
                    if (outFrames <= 0) throw new Exception(opt.CutOut ? "Nothing left to keep — shrink the cut-out range." : "Selection is too short.");

                    string outPath = ResolveOutPath(src, ".wav", opt);
                    double gain = opt.Volume;
                    int chunkFrames = 8192;
                    byte[] buf = new byte[chunkFrames * blockAlign];

                    // Optional pure-C# peak normalize pass (targets 95% full-scale before user volume)
                    if (opt.Normalize && gain > 0.005)
                    {
                        int maxAbs = 0;
                        for (int r = 0; r < ranges.Count; r++)
                        {
                            long rStart = ranges[r][0], rLen = ranges[r][1] - rStart;
                            fs.Position = dataPos + rStart * blockAlign;
                            long scanned = 0;
                            while (scanned < rLen)
                            {
                                ct.ThrowIfCancellationRequested();
                                int take = (int)Math.Min(chunkFrames, rLen - scanned);
                                int read = fs.Read(buf, 0, take * blockAlign);
                                if (read <= 0) break;
                                int framesRead = read / blockAlign;
                                for (int f = 0; f < framesRead; f++)
                                {
                                    int baseOff = f * blockAlign;
                                    for (int c = 0; c < channels; c++)
                                    {
                                        int off = baseOff + c * 2;
                                        int s = Math.Abs((int)(short)(buf[off] | (buf[off + 1] << 8)));
                                        if (s > maxAbs) maxAbs = s;
                                    }
                                }
                                scanned += framesRead;
                            }
                        }
                        if (maxAbs > 64) gain *= (31128.0 / maxAbs);
                    }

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

                            long done = 0;
                            for (int r = 0; r < ranges.Count; r++)
                            {
                                long rStart = ranges[r][0], rLen = ranges[r][1] - rStart;
                                fs.Position = dataPos + rStart * blockAlign;
                                long segDone = 0;
                                while (segDone < rLen)
                                {
                                    ct.ThrowIfCancellationRequested();
                                    int take = (int)Math.Min(chunkFrames, rLen - segDone);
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
                                    segDone += framesRead;
                                    done += framesRead;
                                    if (progress != null) progress((double)done / outFrames);
                                }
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

        public static bool FindTrimBounds(float[] peaks, double duration, out double start, out double end)
        {
            start = 0; end = duration;
            if (peaks == null || peaks.Length < 4 || duration <= 0.2) return false;
            const float thresh = 0.06f;
            int first = -1, last = -1;
            for (int i = 0; i < peaks.Length; i++)
            {
                if (peaks[i] >= thresh)
                {
                    if (first < 0) first = i;
                    last = i;
                }
            }
            if (first < 0 || last < first) return false;
            double binDur = duration / peaks.Length;
            double pad = Math.Min(0.12, Math.Max(0.05, binDur));
            double ns = Math.Max(0, first * binDur - pad);
            double ne = Math.Min(duration, (last + 1) * binDur + pad);
            if (ne - ns < 0.1) return false;
            start = ns; end = ne;
            return true;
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

    // ---------- Fast async video filmstrip extractor (single ffmpeg pass, frozen BitmapImage) ----------
    static class Filmstrip
    {
        public const int TileCount = 16;
        public const int TileW = 160;
        public const int TileH = 90;

        public static System.Windows.Media.Imaging.BitmapImage Extract(string src, double duration, int rotateDeg, CancellationToken ct)
        {
            return Extract(src, duration, rotateDeg, false, ct);
        }

        public static System.Windows.Media.Imaging.BitmapImage Extract(string src, double duration, int rotateDeg, bool flipH, CancellationToken ct)
        {
            try
            {
                string ff = Trimmer.FindFfmpeg();
                if (ff == null || duration <= 0.1 || ct.IsCancellationRequested) return null;
                var inv = CultureInfo.InvariantCulture;
                const int count = TileCount;
                const int tileW = TileW;
                const int tileH = TileH;

                var sb = new StringBuilder();
                sb.Append("-v error -nostdin");
                var fc = new StringBuilder();
                var joins = new StringBuilder();
                string rot = Trimmer.RotateFilter(rotateDeg);
                string rotPre = (rot != null ? rot + "," : "") + (flipH ? "hflip," : "");
                double maxT = Math.Max(0, duration - 0.06);

                for (int i = 0; i < count; i++)
                {
                    double sec = App.Clamp((i + 0.5) * duration / count, 0, maxT);
                    sb.AppendFormat(inv, " -ss {0:0.###} -i \"{1}\"", sec, src);
                    if (i > 0) fc.Append(';');
                    fc.AppendFormat(inv, "[{0}:v]setpts=PTS-STARTPTS,{1}scale={2}:{3}:force_original_aspect_ratio=increase,crop={2}:{3},setsar=1[v{0}]", i, rotPre, tileW, tileH);
                    joins.AppendFormat("[v{0}]", i);
                }
                fc.AppendFormat(";{0}hstack=inputs={1}[out]", joins.ToString(), count);
                sb.AppendFormat(" -filter_complex \"{0}\" -map \"[out]\" -frames:v 1 -f image2pipe -vcodec png -", fc.ToString());

                var psi = new ProcessStartInfo(ff, sb.ToString());
                psi.UseShellExecute = false; psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;

                byte[] pngBytes;
                using (var p = Process.Start(psi))
                using (ct.Register(() => { try { if (!p.HasExited) p.Kill(); } catch { } }))
                {
                    var errTask = p.StandardError.ReadToEndAsync();
                    using (var ms = new MemoryStream(32768))
                    {
                        p.StandardOutput.BaseStream.CopyTo(ms);
                        p.WaitForExit();
                        if (ct.IsCancellationRequested || p.ExitCode != 0 || ms.Length < 64) return null;
                        pngBytes = ms.ToArray();
                    }
                }

                var bi = new System.Windows.Media.Imaging.BitmapImage();
                using (var ms = new MemoryStream(pngBytes))
                {
                    bi.BeginInit();
                    bi.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                    bi.StreamSource = ms;
                    bi.EndInit();
                }
                bi.Freeze();
                return bi;
            }
            catch { return null; }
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

    // ---------- Crisp frozen monochrome vector micro-icons (consistent 1.45px stroke) ----------
    static class Icons
    {
        public static readonly Geometry Crop = Parse("M3.4,1.2 V8.8 H10.8 M1.2,3.4 H8.8 V10.8");
        public static readonly Geometry Rotate = Parse("M10.4,5.4 A4.4,4.4 0 1,0 9.4,9.6 M10.4,2.2 V5.5 H7.1");
        public static readonly Geometry Flip = Parse("M6.0,1.4 V10.6 M1.4,8.6 L4.2,3.4 V8.6 Z M10.6,8.6 L7.8,3.4 V8.6 Z");
        public static readonly Geometry Bolt = Parse("M6.8,1.2 L2.6,6.6 H5.8 L5.0,10.8 L9.4,5.4 H6.2 Z");
        public static readonly Geometry Frame = Parse("M1.2,2.4 H10.8 V9.6 H1.2 Z M6.0,4.8 A1.2,1.2 0 1,1 5.99,4.8");
        public static readonly Geometry CutOut = Parse("M1.6,2.2 H3.6 V9.8 H1.6 M10.4,2.2 H8.4 V9.8 H10.4 M4.8,8.8 L7.2,3.2");
        public static readonly Geometry Split = Parse("M1.4,2.4 H4.0 V9.6 H1.4 M10.6,2.4 H8.0 V9.6 H10.6 M6.0,1.2 V10.8");
        public static readonly Geometry Loop = Parse("M2.2,5.2 A4.2,4.2 0 0,1 9.6,3.4 M9.6,1.6 V3.8 H7.4 M9.8,6.8 A4.2,4.2 0 0,1 2.4,8.6 M2.4,10.4 V8.2 H4.6");
        public static readonly Geometry Sliders = Parse("M1.4,2.8 H10.6 M1.4,6.0 H10.6 M1.4,9.2 H10.6 M4.0,1.4 V4.2 M7.8,4.6 V7.4 M4.8,7.8 V10.6");
        public static readonly Geometry DropMark = Parse("M4,6 V22 M24,6 V22 M4,9 H24 M4,19 H24 M11,11 V17 M14,9.5 V18.5 M17,12 V16");

        static Geometry Parse(string data)
        {
            var g = Geometry.Parse(data);
            g.Freeze();
            return g;
        }
    }

    class VectorIcon : FrameworkElement
    {
        Geometry geo;
        Brush brush;
        Pen pen;
        double stroke;

        public VectorIcon(Geometry geometry, double size, Brush strokeBrush) : this(geometry, size, strokeBrush, 1.45) { }

        public VectorIcon(Geometry geometry, double size, Brush strokeBrush, double strokeWidth)
        {
            geo = geometry; brush = strokeBrush; stroke = strokeWidth;
            Width = size; Height = size;
            IsHitTestVisible = false;
            VerticalAlignment = VerticalAlignment.Center;
            HorizontalAlignment = HorizontalAlignment.Center;
            RebuildPen();
        }

        void RebuildPen()
        {
            pen = new Pen(brush, stroke) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            pen.Freeze();
        }

        public void SetBrush(Brush b)
        {
            if (brush == b) return;
            brush = b;
            RebuildPen();
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (geo != null) dc.DrawGeometry(null, pen, geo);
        }
    }

    // ---------- Minimal studio audio level visualizer (zero idle CPU, zero per-frame allocs) ----------
    class AudioVisualizer : FrameworkElement
    {
        const int Bars = 37;
        readonly float[] levels = new float[Bars];
        static readonly Brush BarDim = App.Freeze(new SolidColorBrush(Color.FromRgb(0x36, 0x36, 0x36)));
        static readonly Brush BarMid = App.Freeze(new SolidColorBrush(Color.FromRgb(0x6E, 0x6E, 0x6E)));
        static readonly Brush BarAccentSoft = App.Freeze(new SolidColorBrush(Color.FromArgb(0xB8, App.AccentColor.R, App.AccentColor.G, App.AccentColor.B)));
        bool activePlaying;
        bool hasPeaks;

        public AudioVisualizer()
        {
            Width = 340; Height = 34;
            Margin = new Thickness(0, 12, 0, 0);
            HorizontalAlignment = HorizontalAlignment.Center;
            IsHitTestVisible = false;
        }

        public void Reset()
        {
            hasPeaks = false; activePlaying = false;
            for (int i = 0; i < Bars; i++) levels[i] = 0;
            InvalidateVisual();
        }

        public void Update(float[] peaks, double pos, double duration, double gain, bool isPlaying)
        {
            activePlaying = isPlaying;
            if (peaks == null || peaks.Length == 0 || duration <= 0.05)
            {
                if (hasPeaks) { Reset(); }
                return;
            }
            hasPeaks = true;
            int n = peaks.Length;
            int centerBin = (int)Math.Round(App.Clamp(pos / duration, 0, 1) * (n - 1));
            int half = Bars / 2;
            float g = (float)App.Clamp(gain, 0, 2.0);
            for (int i = 0; i < Bars; i++)
            {
                int offset = i - half;
                int b = centerBin + offset;
                float raw = (b >= 0 && b < n) ? peaks[b] : 0f;
                // Gentle Hann taper so edges breathe smoothly into the stage
                double norm = (double)offset / (half + 1);
                float win = (float)(0.28 + 0.72 * Math.Cos(norm * Math.PI * 0.5));
                float target = g <= 0.005f ? 0.04f : Math.Min(1.0f, raw * g * win);
                if (isPlaying)
                    levels[i] += (target - levels[i]) * (target > levels[i] ? 0.58f : 0.24f);
                else
                    levels[i] = target;
            }
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (!hasPeaks) return;
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0) return;
            double cy = h * 0.5;
            double maxHalf = h * 0.46;
            double step = w / Bars;
            double bw = Math.Max(2.5, step * 0.48);
            int mid = Bars / 2;
            for (int i = 0; i < Bars; i++)
            {
                double x = i * step + (step - bw) * 0.5;
                double bh = Math.Max(1.6, levels[i] * maxHalf);
                int dist = Math.Abs(i - mid);
                Brush br;
                if (dist == 0) br = App.Accent;
                else if (activePlaying && dist <= 6) br = BarAccentSoft;
                else if (dist <= 4) br = BarMid;
                else br = BarDim;
                dc.DrawRoundedRectangle(br, null, new Rect(x, cy - bh, bw, bh * 2), bw * 0.5, bw * 0.5);
            }
        }
    }

    // ---------- Interactive Video Crop Overlay (drag corners/edges/box directly on video stage) ----------
    class CropOverlay : FrameworkElement
    {
        public double CropX = 0, CropY = 0, CropW = 1, CropH = 1;
        public int VideoW = 16, VideoH = 9;
        public double AspectLock = 0; // 0 = free, >0 = locked width/height ratio in video pixel space
        public bool Editing;
        public event Action DragStarted;
        public event Action Changed;
        public event Action DoubleReset;

        public bool HasCrop { get { return CropX > 0.002 || CropY > 0.002 || CropW < 0.998 || CropH < 0.998; } }

        // Hit zones: 0 none, 1 NW, 2 NE, 3 SW, 4 SE, 5 N, 6 S, 7 W, 8 E, 9 Move
        int drag, hover;
        double ax, ay, origX, origY, origW, origH;
        double cachedPpd = 1.0;

        static readonly Brush MaskPassive = App.Freeze(new SolidColorBrush(Color.FromArgb(0xA4, 0x00, 0x00, 0x00)));
        static readonly Brush MaskActive = App.Freeze(new SolidColorBrush(Color.FromArgb(0xBE, 0x00, 0x00, 0x00)));
        static readonly Brush BadgeBg = App.Freeze(new SolidColorBrush(Color.FromArgb(0xE0, 0x10, 0x10, 0x10)));
        static readonly Pen PassivePen = MakePen(App.Freeze(new SolidColorBrush(Color.FromArgb(0x88, App.AccentColor.R, App.AccentColor.G, App.AccentColor.B))), 1);
        static readonly Pen ActivePen = MakePen(Brushes.White, 1.2);
        static readonly Pen GridPen = MakePen(App.Freeze(new SolidColorBrush(Color.FromArgb(0x3E, 0xFF, 0xFF, 0xFF))), 1);
        static readonly Pen BracketPen = MakePen(App.Accent, 3.0);
        static readonly Pen PillPen = MakePen(App.Accent, 1);
        static readonly Typeface Font = new Typeface(new FontFamily("Consolas, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

        static Pen MakePen(Brush b, double t)
        {
            var p = new Pen(b, t) { StartLineCap = PenLineCap.Square, EndLineCap = PenLineCap.Square };
            p.Freeze();
            return p;
        }

        public CropOverlay()
        {
            IsHitTestVisible = false;
            Loaded += delegate { cachedPpd = VisualTreeHelper.GetDpi(this).PixelsPerDip; };
        }

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            cachedPpd = newDpi.PixelsPerDip;
            InvalidateVisual();
        }

        public void SetEditing(bool on)
        {
            Editing = on;
            IsHitTestVisible = on;
            if (!on) { drag = 0; hover = 0; Cursor = Cursors.Arrow; }
            InvalidateVisual();
        }

        public void ResetCrop()
        {
            CropX = 0; CropY = 0; CropW = 1; CropH = 1; AspectLock = 0;
            InvalidateVisual();
        }

        public void ApplyAspect(double ratio)
        {
            AspectLock = ratio;
            if (ratio <= 0 || VideoW <= 0 || VideoH <= 0) { InvalidateVisual(); return; }
            double vidRatio = (double)VideoW / VideoH;
            double targetW, targetH;
            if (ratio >= vidRatio)
            {
                targetW = 1.0;
                targetH = App.Clamp(vidRatio / ratio, 0.08, 1.0);
            }
            else
            {
                targetH = 1.0;
                targetW = App.Clamp(ratio / vidRatio, 0.08, 1.0);
            }
            double cx = CropX + CropW * 0.5;
            double cy = CropY + CropH * 0.5;
            CropW = targetW; CropH = targetH;
            CropX = App.Clamp(cx - CropW * 0.5, 0, 1.0 - CropW);
            CropY = App.Clamp(cy - CropH * 0.5, 0, 1.0 - CropH);
            InvalidateVisual();
        }

        public void GetOutputPixels(out int outW, out int outH)
        {
            outW = Math.Max(2, ((int)(VideoW * CropW) / 2) * 2);
            outH = Math.Max(2, ((int)(VideoH * CropH) / 2) * 2);
        }

        Rect GetVideoRect()
        {
            double sw = ActualWidth, sh = ActualHeight;
            if (sw <= 1 || sh <= 1 || VideoW <= 0 || VideoH <= 0) return new Rect(0, 0, Math.Max(1, sw), Math.Max(1, sh));
            double scale = Math.Min(sw / VideoW, sh / VideoH);
            double rw = VideoW * scale, rh = VideoH * scale;
            return new Rect((sw - rw) * 0.5, (sh - rh) * 0.5, rw, rh);
        }

        Rect GetCropScreenRect(Rect vr)
        {
            return new Rect(vr.X + CropX * vr.Width, vr.Y + CropY * vr.Height, CropW * vr.Width, CropH * vr.Height);
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (!Editing && !HasCrop) return;
            double w = ActualWidth, h = ActualHeight;
            if (w <= 2 || h <= 2) return;
            if (Editing) dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));

            Rect vr = GetVideoRect();
            Rect cr = GetCropScreenRect(vr);
            Brush mask = Editing ? MaskActive : MaskPassive;

            // 4 dim strips around crop rect within the video frame
            if (cr.Top > vr.Top) dc.DrawRectangle(mask, null, new Rect(vr.Left, vr.Top, vr.Width, cr.Top - vr.Top));
            if (cr.Bottom < vr.Bottom) dc.DrawRectangle(mask, null, new Rect(vr.Left, cr.Bottom, vr.Width, vr.Bottom - cr.Bottom));
            if (cr.Left > vr.Left) dc.DrawRectangle(mask, null, new Rect(vr.Left, cr.Top, cr.Left - vr.Left, cr.Height));
            if (cr.Right < vr.Right) dc.DrawRectangle(mask, null, new Rect(cr.Right, cr.Top, vr.Right - cr.Right, cr.Height));

            if (!Editing)
            {
                dc.DrawRectangle(null, PassivePen, cr);
                return;
            }

            // Crisp inset so 3px brackets never clip at stage edges
            double cl = cr.Left + 1.5, ct = cr.Top + 1.5, crg = cr.Right - 1.5, cb = cr.Bottom - 1.5;
            if (crg <= cl + 4) { cl = cr.Left; crg = cr.Right; }
            if (cb <= ct + 4) { ct = cr.Top; cb = cr.Bottom; }

            // Rule of thirds hairlines inside crop box
            double x1 = cl + (crg - cl) / 3.0, x2 = cl + (crg - cl) * 2.0 / 3.0;
            double y1 = ct + (cb - ct) / 3.0, y2 = ct + (cb - ct) * 2.0 / 3.0;
            dc.DrawLine(GridPen, new Point(x1, ct), new Point(x1, cb));
            dc.DrawLine(GridPen, new Point(x2, ct), new Point(x2, cb));
            dc.DrawLine(GridPen, new Point(cl, y1), new Point(crg, y1));
            dc.DrawLine(GridPen, new Point(cl, y2), new Point(crg, y2));

            dc.DrawRectangle(null, ActivePen, new Rect(cl, ct, Math.Max(1, crg - cl), Math.Max(1, cb - ct)));

            // Bold gold L-brackets at 4 corners
            double arm = Math.Min(16, Math.Min(crg - cl, cb - ct) * 0.28);
            // NW
            dc.DrawLine(BracketPen, new Point(cl, ct), new Point(cl + arm, ct));
            dc.DrawLine(BracketPen, new Point(cl, ct), new Point(cl, ct + arm));
            // NE
            dc.DrawLine(BracketPen, new Point(crg, ct), new Point(crg - arm, ct));
            dc.DrawLine(BracketPen, new Point(crg, ct), new Point(crg, ct + arm));
            // SW
            dc.DrawLine(BracketPen, new Point(cl, cb), new Point(cl + arm, cb));
            dc.DrawLine(BracketPen, new Point(cl, cb), new Point(cl, cb - arm));
            // SE
            dc.DrawLine(BracketPen, new Point(crg, cb), new Point(crg - arm, cb));
            dc.DrawLine(BracketPen, new Point(crg, cb), new Point(crg, cb - arm));

            // Midpoint edge grab ticks
            double mx = (cl + crg) * 0.5, my = (ct + cb) * 0.5;
            double tick = Math.Min(10, Math.Min(crg - cl, cb - ct) * 0.16);
            dc.DrawLine(BracketPen, new Point(mx - tick, ct), new Point(mx + tick, ct));
            dc.DrawLine(BracketPen, new Point(mx - tick, cb), new Point(mx + tick, cb));
            dc.DrawLine(BracketPen, new Point(cl, my - tick), new Point(cl, my + tick));
            dc.DrawLine(BracketPen, new Point(crg, my - tick), new Point(crg, my + tick));

            // Live pixel size badge
            int pw, ph;
            GetOutputPixels(out pw, out ph);
            string lbl = pw + " × " + ph;
            var ft = new FormattedText(lbl, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Font, 11, App.Accent, cachedPpd);
            double bw = ft.Width + 14, bh = 20;
            double bx = App.Clamp(mx - bw * 0.5, 6, Math.Max(6, w - bw - 6));
            double by = ct > bh + 12 ? ct - bh - 6 : ct + 10;
            dc.DrawRoundedRectangle(BadgeBg, PillPen, new Rect(bx, by, bw, bh), 5, 5);
            dc.DrawText(ft, new Point(bx + 7, by + 3));
        }

        int Hit(double x, double y)
        {
            Rect vr = GetVideoRect();
            Rect cr = GetCropScreenRect(vr);
            const double tol = 12;
            bool nearL = Math.Abs(x - cr.Left) <= tol, nearR = Math.Abs(x - cr.Right) <= tol;
            bool nearT = Math.Abs(y - cr.Top) <= tol, nearB = Math.Abs(y - cr.Bottom) <= tol;
            if (nearL && nearT) return 1;
            if (nearR && nearT) return 2;
            if (nearL && nearB) return 3;
            if (nearR && nearB) return 4;
            if (nearT && x > cr.Left && x < cr.Right) return 5;
            if (nearB && x > cr.Left && x < cr.Right) return 6;
            if (nearL && y > cr.Top && y < cr.Bottom) return 7;
            if (nearR && y > cr.Top && y < cr.Bottom) return 8;
            if (cr.Contains(new Point(x, y))) return 9;
            return 0;
        }

        static Cursor CursorFor(int zone)
        {
            if (zone == 1 || zone == 4) return Cursors.SizeNWSE;
            if (zone == 2 || zone == 3) return Cursors.SizeNESW;
            if (zone == 5 || zone == 6) return Cursors.SizeNS;
            if (zone == 7 || zone == 8) return Cursors.SizeWE;
            if (zone == 9) return Cursors.SizeAll;
            return Cursors.Arrow;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (!Editing) return;
            var pt = e.GetPosition(this);
            if (e.ClickCount == 2 && Hit(pt.X, pt.Y) == 9)
            {
                if (DoubleReset != null) DoubleReset();
                e.Handled = true;
                return;
            }
            CaptureMouse();
            Press(pt.X, pt.Y);
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!Editing) return;
            var pt = e.GetPosition(this);
            if (drag == 0)
            {
                int nh = Hit(pt.X, pt.Y);
                if (nh != hover) { hover = nh; Cursor = CursorFor(nh); }
                return;
            }
            Move(pt.X, pt.Y);
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!Editing) return;
            Release();
            ReleaseMouseCapture();
            e.Handled = true;
        }

        protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); if (drag != 0) Release(); }

        internal void Press(double x, double y)
        {
            drag = Hit(x, y);
            if (drag == 0) return;
            if (DragStarted != null) DragStarted();
            ax = x; ay = y;
            origX = CropX; origY = CropY; origW = CropW; origH = CropH;
        }

        internal void Release() { drag = 0; InvalidateVisual(); }

        internal void Move(double x, double y)
        {
            if (drag == 0) return;
            Rect vr = GetVideoRect();
            double dx = (x - ax) / Math.Max(1, vr.Width);
            double dy = (y - ay) / Math.Max(1, vr.Height);
            const double minS = 0.08;

            if (drag == 9)
            {
                CropX = App.Clamp(origX + dx, 0, 1.0 - origW);
                CropY = App.Clamp(origY + dy, 0, 1.0 - origH);
            }
            else
            {
                double l = origX, t = origY, r = origX + origW, b = origY + origH;
                if (drag == 1 || drag == 3 || drag == 7) l = App.Clamp(origX + dx, 0, r - minS);
                if (drag == 2 || drag == 4 || drag == 8) r = App.Clamp(origX + origW + dx, l + minS, 1.0);
                if (drag == 1 || drag == 2 || drag == 5) t = App.Clamp(origY + dy, 0, b - minS);
                if (drag == 3 || drag == 4 || drag == 6) b = App.Clamp(origY + origH + dy, t + minS, 1.0);

                // Respect locked aspect ratio on corner drags
                if (AspectLock > 0 && (drag >= 1 && drag <= 4) && VideoW > 0 && VideoH > 0)
                {
                    double vidRatio = (double)VideoW / VideoH;
                    double nw = r - l;
                    double nh = (nw * vidRatio) / AspectLock;
                    if (drag == 1 || drag == 2)
                    {
                        double nt = b - nh;
                        if (nt < 0) { nt = 0; nh = b; nw = (nh * AspectLock) / vidRatio; if (drag == 1) l = Math.Max(0, r - nw); else r = Math.Min(1.0, l + nw); }
                        t = nt;
                    }
                    else
                    {
                        double nb = t + nh;
                        if (nb > 1.0) { nb = 1.0; nh = 1.0 - t; nw = (nh * AspectLock) / vidRatio; if (drag == 3) l = Math.Max(0, r - nw); else r = Math.Min(1.0, l + nw); }
                        b = nb;
                    }
                }
                else if (drag >= 5 && drag <= 8)
                {
                    AspectLock = 0; // dragging a single edge switches cleanly to freeform
                }

                CropX = App.Clamp(l, 0, 1.0 - minS);
                CropY = App.Clamp(t, 0, 1.0 - minS);
                CropW = App.Clamp(r - CropX, minS, 1.0 - CropX);
                CropH = App.Clamp(b - CropY, minS, 1.0 - CropY);
            }
            InvalidateVisual();
            if (Changed != null) Changed();
        }
    }

    // ---------- Crisp monochrome vector play / pause icon (frozen geometry) ----------
    class PlayPauseIcon : FrameworkElement
    {
        bool isPlaying;
        static readonly StreamGeometry PlayGeo = BuildPlay();
        static readonly StreamGeometry PauseGeo = BuildPause();

        static StreamGeometry BuildPlay()
        {
            var geo = new StreamGeometry();
            using (var g = geo.Open())
            {
                g.BeginFigure(new Point(4.2, 2.2), true, true);
                g.LineTo(new Point(13.8, 8.0), false, false);
                g.LineTo(new Point(4.2, 13.8), false, false);
            }
            geo.Freeze();
            return geo;
        }

        static StreamGeometry BuildPause()
        {
            var geo = new StreamGeometry();
            using (var g = geo.Open())
            {
                g.BeginFigure(new Point(3.5, 2.4), true, true);
                g.LineTo(new Point(6.6, 2.4), false, false);
                g.LineTo(new Point(6.6, 13.6), false, false);
                g.LineTo(new Point(3.5, 13.6), false, false);

                g.BeginFigure(new Point(9.4, 2.4), true, true);
                g.LineTo(new Point(12.5, 2.4), false, false);
                g.LineTo(new Point(12.5, 13.6), false, false);
                g.LineTo(new Point(9.4, 13.6), false, false);
            }
            geo.Freeze();
            return geo;
        }

        public PlayPauseIcon() { Width = 16; Height = 16; IsHitTestVisible = false; VerticalAlignment = VerticalAlignment.Center; HorizontalAlignment = HorizontalAlignment.Center; }

        public void SetPlaying(bool playing)
        {
            if (isPlaying == playing) return;
            isPlaying = playing;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawGeometry(Brushes.White, null, isPlaying ? PauseGeo : PlayGeo);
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
        public event Action DragEnded;

        bool dragging, hover;
        const double Pad = 7;
        static readonly Brush Halo = App.Freeze(new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)));

        public MiniSlider(double width)
        {
            Width = width; Height = 26; Cursor = Cursors.Hand; Focusable = false;
            VerticalAlignment = VerticalAlignment.Center;
        }

        double X(double v) { return Pad + Math.Max(1, ActualWidth - 2 * Pad) * ((v - Min) / Math.Max(0.0001, Max - Min)); }
        double V(double x) { double r = (x - Pad) / Math.Max(1, ActualWidth - 2 * Pad); return App.Clamp(Min + r * (Max - Min), Min, Max); }

        public void SetValue(double v)
        {
            double nv = App.Clamp(v, Min, Max);
            if (Math.Abs(nv - Value) < 0.0001) return;
            Value = nv;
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
            if (hover || dragging) dc.DrawEllipse(Halo, null, new Point(vx, cy), 9.5, 9.5);
            double r = dragging ? 6.4 : (hover ? 5.8 : 4.8);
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
                if (DragEnded != null) DragEnded();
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
            if (DragEnded != null) DragEnded();
        }

        internal void Press(double x) { dragging = true; Move(x); }
        internal void Release()
        {
            bool wasDragging = dragging;
            dragging = false;
            InvalidateVisual();
            if (wasDragging && DragEnded != null) DragEnded();
        }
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

    // ---------- Timeline: filmstrip + cached waveform geometry, live fade/gain preview, zoom/pan, slide, snap ----------
    class Timeline : FrameworkElement
    {
        public double Duration = 1, Start, End = 1, Pos;
        public double ExportGain = 1.0, FadeSec = 0.0;
        public bool CutOut = false;
        public float[] Peaks;
        public ImageSource Filmstrip;
        public readonly List<double> Splits = new List<double>();
        public event Action<double> Seek;
        public event Action Changed;
        public event Action DragStarted;
        public event Action DragEnded;
        public event Action ZoomChanged;
        public event Action<bool, double, double> HoverChanged;

        struct TickLabel { public double X; public double LabelX; public FormattedText Text; }

        int drag;          // 0 none, 1 start, 2 end, 3 playhead, 4 slide selection, 5 grab pan, 6 scrollbar drag, 7 drag split marker
        double zoom = 1.0; // 1..40
        double viewStart;
        double snapAnchor = double.NaN;
        double slideAnchorT, slideOrigStart, slideOrigEnd;
        double[] slideOrigSplits;
        double panAnchorX, panOrigViewStart;
        double hoverX = -1, lastHoverX = -999;
        bool hovering;
        int hoverHit;
        int dragSplitIdx = -1, hoverSplitIdx = -1;

        // Cached geometries & text (zero allocations on playback ticks)
        RectangleGeometry cachedClip, cachedSelClip;
        double cachedW = -1, cachedH = -1;
        double selClipX1 = -1, selClipX2 = -1, selClipTop = -1, selClipTh = -1;
        StreamGeometry waveGeoOut, waveGeoIn, cachedFadeInGeo, cachedFadeOutGeo;
        double fadeCacheStart = -1, fadeCacheEnd = -1, fadeCacheSec = -1, fadeCacheVs = -1, fadeCacheZoom = -1, fadeCacheW = -1, fadeCacheH = -1;
        bool fadeCacheCutOut;
        double fadeInEndX, fadeOutStartX;
        float[] cachedPeaksRef;
        bool waveHadFilm;
        double waveW = -1, waveH = -1, waveZoom = -1, waveVs = -1, waveDur = -1, waveGain = -1;
        double cachedPpd = 1.0;
        string cachedPillText; bool cachedPillAccent; FormattedText cachedPillFt;
        string cachedLeftLbl, cachedRightLbl; FormattedText cachedLeftFt, cachedRightFt;
        readonly List<TickLabel> cachedTicks = new List<TickLabel>();
        FormattedText[] cachedSliceNums;
        double tickCacheW = -1, tickCacheZoom = -1, tickCacheVs = -1, tickCacheDur = -1;

        const double Pad = 12;
        const double RulerH = 22;
        const double ScrollH = 11;
        static readonly Brush Sel = App.Freeze(new SolidColorBrush(Color.FromArgb(0x2E, App.AccentColor.R, App.AccentColor.G, App.AccentColor.B)));
        static readonly Brush FilmSel = App.Freeze(new SolidColorBrush(Color.FromArgb(0x18, App.AccentColor.R, App.AccentColor.G, App.AccentColor.B)));
        static readonly Brush FilmScrim = App.Freeze(new SolidColorBrush(Color.FromArgb(0x34, 0x00, 0x00, 0x00)));
        static readonly Brush FilmDimOut = App.Freeze(new SolidColorBrush(Color.FromArgb(0xC2, 0x00, 0x00, 0x00)));
        static readonly Brush WaveOut = App.Freeze(new SolidColorBrush(Color.FromRgb(0x34, 0x34, 0x34)));
        static readonly Brush WaveFilmOut = App.Freeze(new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)));
        static readonly Brush WaveIn = App.Freeze(new SolidColorBrush(Color.FromArgb(0xC4, App.AccentColor.R, App.AccentColor.G, App.AccentColor.B)));
        static readonly Brush FadeShade = App.Freeze(new SolidColorBrush(Color.FromArgb(0x70, 0x0B, 0x0B, 0x0B)));
        static readonly Brush HandleHot = App.Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xE0, 0x52)));
        static readonly Brush Grip = App.Freeze(new SolidColorBrush(Color.FromArgb(0x96, 0x0B, 0x0B, 0x0B)));
        static readonly Brush PlayheadHalo = App.Freeze(new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)));
        static readonly Brush SliceBadgeBg = App.Freeze(new SolidColorBrush(Color.FromArgb(0xB8, 0x0B, 0x0B, 0x0B)));
        static readonly Pen TrackBorderPen = MakePen(App.LineSoft, 1);
        static readonly Pen CenterLinePen = MakePen(App.Freeze(new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x26))), 1);
        static readonly Pen EdgePen = MakePen(App.Accent, 2);
        static readonly Pen SplitPen = MakeDashPen(App.Freeze(new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF))), 1.4);
        static readonly Pen SplitHotPen = MakeDashPen(App.Accent, 1.8);
        static readonly Pen FadePen = MakePen(App.Freeze(new SolidColorBrush(Color.FromArgb(0xB0, App.AccentColor.R, App.AccentColor.G, App.AccentColor.B))), 1.3);
        static readonly Pen TickPen = MakePen(App.Subtle, 1);
        static readonly Pen HoverPen = MakePen(App.Freeze(new SolidColorBrush(Color.FromArgb(0x48, 0xFF, 0xFF, 0xFF))), 1);
        static readonly Pen PillPen = MakePen(App.Line, 1);
        static readonly Pen PillHotPen = MakePen(App.Accent, 1);
        static readonly Typeface Font = new Typeface(new FontFamily("Consolas, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        static readonly Typeface RulerFont = new Typeface(new FontFamily("Consolas, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        static Pen MakePen(Brush b, double t) { var p = new Pen(b, t); p.Freeze(); return p; }
        static Pen MakeDashPen(Brush b, double t) { var p = new Pen(b, t) { DashStyle = new DashStyle(new double[] { 3.5, 2.5 }, 0) }; p.Freeze(); return p; }

        public Timeline()
        {
            Height = 84; Cursor = Cursors.Hand; Focusable = false;
            Loaded += delegate { cachedPpd = VisualTreeHelper.GetDpi(this).PixelsPerDip; };
        }

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            cachedPpd = newDpi.PixelsPerDip;
            cachedPillText = null; cachedLeftLbl = null; cachedRightLbl = null;
            cachedSliceNums = null;
            tickCacheW = -1;
            InvalidateVisual();
        }

        public double AddSplit(double preferredT)
        {
            if (End - Start < 0.25) return -1;
            ClampSplits();
            double t = preferredT;
            bool valid = t > Start + 0.12 && t < End - 0.12;
            if (valid)
            {
                for (int i = 0; i < Splits.Count; i++)
                    if (Math.Abs(Splits[i] - t) < 0.15) { valid = false; break; }
            }
            if (!valid)
            {
                // Pick the midpoint of the largest current slice so Split always works on first click.
                var segs = GetSegments();
                double bestLen = 0, bestMid = -1;
                for (int i = 0; i < segs.Count; i++)
                {
                    double len = segs[i][1] - segs[i][0];
                    if (len > bestLen) { bestLen = len; bestMid = (segs[i][0] + segs[i][1]) * 0.5; }
                }
                if (bestLen < 0.25 || bestMid <= Start + 0.1 || bestMid >= End - 0.1) return -1;
                t = bestMid;
            }
            Splits.Add(t);
            Splits.Sort();
            InvalidateVisual();
            return t;
        }

        public bool RemoveSplitAt(int idx)
        {
            if (idx < 0 || idx >= Splits.Count) return false;
            Splits.RemoveAt(idx);
            if (hoverSplitIdx == idx) hoverSplitIdx = -1;
            if (dragSplitIdx == idx) dragSplitIdx = -1;
            InvalidateVisual();
            return true;
        }

        public void ClearSplits()
        {
            Splits.Clear();
            hoverSplitIdx = -1; dragSplitIdx = -1;
            InvalidateVisual();
        }

        public void ClampSplits()
        {
            if (Splits.Count == 0) return;
            Splits.Sort();
            for (int i = Splits.Count - 1; i >= 0; i--)
            {
                if (Splits[i] <= Start + 0.08 || Splits[i] >= End - 0.08) Splits.RemoveAt(i);
                else if (i < Splits.Count - 1 && Splits[i + 1] - Splits[i] < 0.08) Splits.RemoveAt(i);
            }
        }

        public List<double[]> GetSegments()
        {
            var segs = new List<double[]>();
            double prev = Start;
            for (int i = 0; i < Splits.Count; i++)
            {
                double s = Splits[i];
                if (s > prev + 0.05 && s < End - 0.05) { segs.Add(new[] { prev, s }); prev = s; }
            }
            if (End > prev + 0.05) segs.Add(new[] { prev, End });
            return segs;
        }

        public double Zoom { get { return zoom; } }
        public double ViewSpan { get { return Math.Max(0.05, Duration / Math.Max(1.0, zoom)); } }
        public double ViewStart { get { return App.Clamp(viewStart, 0, Math.Max(0, Duration - ViewSpan)); } }
        public double ViewEnd { get { return Math.Min(Duration, ViewStart + ViewSpan); } }

        double TrackW { get { return Math.Max(1, ActualWidth - 2 * Pad); } }
        double X(double t) { return Pad + TrackW * ((t - ViewStart) / Math.Max(0.0001, ViewSpan)); }
        double T(double x) { double v = ViewStart + ((x - Pad) / TrackW) * ViewSpan; return App.Clamp(v, 0, Duration); }

        public void InvalidateWave() { waveW = -1; InvalidateVisual(); }

        public void ResetZoom()
        {
            zoom = 1.0; viewStart = 0;
            waveW = -1;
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
            waveW = -1;
            InvalidateVisual();
            if (ZoomChanged != null) ZoomChanged();
        }

        public void PanBySeconds(double deltaSec)
        {
            if (zoom <= 1.001) return;
            viewStart = App.Clamp(ViewStart + deltaSec, 0, Math.Max(0, Duration - ViewSpan));
            waveW = -1;
            InvalidateVisual();
        }

        public void EnsureVisible(double t)
        {
            if (zoom <= 1.001) return;
            double vs = ViewStart, ve = ViewEnd;
            if (t < vs || t > ve)
            {
                viewStart = App.Clamp(t - ViewSpan * 0.2, 0, Math.Max(0, Duration - ViewSpan));
                waveW = -1;
                InvalidateVisual();
            }
        }

        StreamGeometry BuildWaveGeometry(double top, double th, double gainScale, bool bottomAnchored)
        {
            var geo = new StreamGeometry();
            double midY = top + th / 2.0;
            double maxHalf = th * 0.42;
            double botY = top + th - 2.0;
            double maxBot = th * 0.36;
            double vs = ViewStart, ve = ViewEnd;
            int len = Peaks.Length;
            int i0 = Math.Max(0, (int)Math.Floor((vs / Duration) * len));
            int i1 = Math.Min(len - 1, (int)Math.Ceiling((ve / Duration) * len));
            double barSpan = (TrackW / len) * zoom;
            double bw = App.Clamp(barSpan * 0.62, 1.4, 4.4);
            double halfW = bw * 0.5;
            using (var g = geo.Open())
            {
                for (int i = i0; i <= i1; i++)
                {
                    double bt = (i + 0.5) * Duration / len;
                    double bx = X(bt);
                    double x0 = bx - halfW, x1 = bx + halfW;
                    double y0, y1;
                    if (bottomAnchored)
                    {
                        double bh = gainScale <= 0.005 ? 1.0 : Math.Max(1.8, Math.Min(maxBot, Peaks[i] * gainScale * maxBot));
                        y0 = botY - bh; y1 = botY;
                    }
                    else
                    {
                        double bh = gainScale <= 0.005 ? 1.0 : Math.Max(1.8, Math.Min(maxHalf, Peaks[i] * gainScale * maxHalf));
                        y0 = midY - bh; y1 = midY + bh;
                    }
                    g.BeginFigure(new Point(x0, y0), true, true);
                    g.LineTo(new Point(x1, y0), false, false);
                    g.LineTo(new Point(x1, y1), false, false);
                    g.LineTo(new Point(x0, y1), false, false);
                }
            }
            geo.Freeze();
            return geo;
        }

        void EnsureWaveCache(double w, double h, double top, double th)
        {
            if (Peaks == null || Peaks.Length == 0 || Duration <= 0)
            {
                waveGeoOut = null; waveGeoIn = null; cachedPeaksRef = null;
                return;
            }
            double vs = ViewStart;
            double gScale = App.Clamp(ExportGain, 0, 2);
            bool hasFilm = Filmstrip != null;
            bool baseDirty = cachedPeaksRef != Peaks || waveHadFilm != hasFilm || Math.Abs(waveW - w) > 0.5 || Math.Abs(waveH - h) > 0.5
                || Math.Abs(waveZoom - zoom) > 0.0001 || Math.Abs(waveVs - vs) > 0.0001 || Math.Abs(waveDur - Duration) > 0.0001;
            if (baseDirty)
            {
                waveGeoOut = BuildWaveGeometry(top, th, 1.0, hasFilm);
                waveGeoIn = Math.Abs(gScale - 1.0) <= 0.005 ? waveGeoOut : BuildWaveGeometry(top, th, gScale, hasFilm);
                cachedPeaksRef = Peaks; waveHadFilm = hasFilm; waveW = w; waveH = h; waveZoom = zoom; waveVs = vs; waveDur = Duration; waveGain = gScale;
            }
            else if (Math.Abs(waveGain - gScale) > 0.005)
            {
                waveGeoIn = Math.Abs(gScale - 1.0) <= 0.005 ? waveGeoOut : BuildWaveGeometry(top, th, gScale, hasFilm);
                waveGain = gScale;
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            double top = RulerH, th = Math.Max(22, h - RulerH - ScrollH);
            double bot = top + th;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));

            var trackRect = new Rect(Pad, top, Math.Max(0, w - 2 * Pad), th);
            if (cachedClip == null || Math.Abs(cachedW - w) > 0.5 || Math.Abs(cachedH - h) > 0.5)
            {
                cachedClip = new RectangleGeometry(trackRect, 7, 7);
                cachedClip.Freeze();
                cachedW = w; cachedH = h;
            }
            dc.DrawRoundedRectangle(App.Panel, TrackBorderPen, trackRect, 7, 7);

            // Ruler ticks + edge labels when no pill is open
            bool showPill = hovering || drag == 1 || drag == 2 || drag == 3 || drag == 4 || drag == 7;
            DrawTicks(dc, top, !showPill && Duration > 0.1);
            if (!showPill && Duration > 0.1) DrawEdgeTimes(dc, w);

            // Clipped track contents: filmstrip (when video) + cached waveform + selection + fade curves + dim outside
            EnsureWaveCache(w, h, top, th);
            dc.PushClip(cachedClip);
            double xs = X(Start), xe = X(End);
            double sx1 = App.Clamp(xs, Pad, w - Pad), sx2 = App.Clamp(xe, Pad, w - Pad);
            bool hasFilm = Filmstrip != null && Duration > 0.05;

            if (hasFilm)
            {
                double x0 = X(0), xEnd = X(Duration);
                dc.DrawImage(Filmstrip, new Rect(x0, top, Math.Max(1, xEnd - x0), th));
                dc.DrawRectangle(FilmScrim, null, trackRect);
            }

            if (waveGeoOut != null)
            {
                Brush wOutBrush = hasFilm ? WaveFilmOut : WaveOut;
                if (!CutOut)
                {
                    dc.DrawGeometry(wOutBrush, null, waveGeoOut);
                    if (sx2 > sx1)
                    {
                        if (cachedSelClip == null || Math.Abs(selClipX1 - sx1) > 0.25 || Math.Abs(selClipX2 - sx2) > 0.25 || Math.Abs(selClipTop - top) > 0.25 || Math.Abs(selClipTh - th) > 0.25)
                        {
                            cachedSelClip = new RectangleGeometry(new Rect(sx1, top, sx2 - sx1, th));
                            cachedSelClip.Freeze();
                            selClipX1 = sx1; selClipX2 = sx2; selClipTop = top; selClipTh = th;
                        }
                        dc.PushClip(cachedSelClip);
                        dc.DrawGeometry(WaveIn, null, waveGeoIn);
                        dc.Pop();
                    }
                }
                else
                {
                    // Cut-out mode: outside is gold (kept), inside [Start..End] is dimmed (removed)
                    dc.DrawGeometry(WaveIn, null, waveGeoIn);
                    if (sx2 > sx1)
                    {
                        if (cachedSelClip == null || Math.Abs(selClipX1 - sx1) > 0.25 || Math.Abs(selClipX2 - sx2) > 0.25 || Math.Abs(selClipTop - top) > 0.25 || Math.Abs(selClipTh - th) > 0.25)
                        {
                            cachedSelClip = new RectangleGeometry(new Rect(sx1, top, sx2 - sx1, th));
                            cachedSelClip.Freeze();
                            selClipX1 = sx1; selClipX2 = sx2; selClipTop = top; selClipTh = th;
                        }
                        dc.PushClip(cachedSelClip);
                        if (!hasFilm) dc.DrawRectangle(App.Panel, null, new Rect(sx1, top, sx2 - sx1, th));
                        dc.DrawGeometry(wOutBrush, null, waveGeoOut);
                        dc.Pop();
                    }
                }
            }
            else if (!hasFilm)
            {
                double midY = top + th / 2.0;
                dc.DrawLine(CenterLinePen, new Point(Pad + 6, midY), new Point(w - Pad - 6, midY));
            }

            Brush dimBrush = hasFilm ? FilmDimOut : App.DimOverlay;
            Brush selBrush = hasFilm ? FilmSel : Sel;
            if (!CutOut)
            {
                if (xs > Pad) dc.DrawRectangle(dimBrush, null, new Rect(Pad, top, Math.Max(0, Math.Min(w - Pad, xs) - Pad), th));
                if (xe < w - Pad) dc.DrawRectangle(dimBrush, null, new Rect(Math.Max(Pad, xe), top, Math.Max(0, (w - Pad) - Math.Max(Pad, xe)), th));
                if (sx2 > sx1)
                {
                    dc.DrawRectangle(selBrush, null, new Rect(sx1, top, sx2 - sx1, th));

                    // Cached visual fade-in / fade-out curves inside the selection (zero per-frame allocs)
                    if (FadeSec > 0.005 && End - Start > 0.05)
                    {
                        EnsureFadeCache(w, h, top, bot, xs, xe);
                        if (cachedFadeInGeo != null)
                        {
                            dc.DrawGeometry(FadeShade, null, cachedFadeInGeo);
                            dc.DrawLine(FadePen, new Point(xs, bot), new Point(fadeInEndX, top + 1));
                        }
                        if (cachedFadeOutGeo != null)
                        {
                            dc.DrawGeometry(FadeShade, null, cachedFadeOutGeo);
                            dc.DrawLine(FadePen, new Point(fadeOutStartX, top + 1), new Point(xe, bot));
                        }
                    }

                    dc.DrawLine(EdgePen, new Point(sx1, top + 1), new Point(sx2, top + 1));
                    dc.DrawLine(EdgePen, new Point(sx1, bot - 1), new Point(sx2, bot - 1));

                    // Split markers + clean numbered slice badges inside [Start..End]
                    if (Splits.Count > 0)
                    {
                        var segs = GetSegments();
                        EnsureSliceNumCache();
                        for (int i = 0; i < segs.Count && i < cachedSliceNums.Length; i++)
                        {
                            double ax = Math.Max(Pad, X(segs[i][0]));
                            double bx = Math.Min(w - Pad, X(segs[i][1]));
                            if (bx - ax >= 22)
                            {
                                var ft = cachedSliceNums[i];
                                double bw = ft.Width + 8, bh = 14;
                                dc.DrawRoundedRectangle(SliceBadgeBg, null, new Rect(ax + 5, top + 4, bw, bh), 3.5, 3.5);
                                dc.DrawText(ft, new Point(ax + 9, top + 4.5));
                            }
                        }
                        for (int i = 0; i < Splits.Count; i++)
                        {
                            double xsp = X(Splits[i]);
                            if (xsp < Pad || xsp > w - Pad) continue;
                            bool hotSp = (hoverHit == 7 && hoverSplitIdx == i) || (drag == 7 && dragSplitIdx == i);
                            dc.DrawLine(hotSp ? SplitHotPen : SplitPen, new Point(xsp, top + 2), new Point(xsp, bot - 2));
                        }
                    }
                }
            }
            else
            {
                // Cut-out mode: highlight kept outer parts, dim removed middle with clean center strike
                if (sx1 > Pad)
                {
                    dc.DrawRectangle(selBrush, null, new Rect(Pad, top, sx1 - Pad, th));
                    dc.DrawLine(EdgePen, new Point(Pad, top + 1), new Point(sx1, top + 1));
                    dc.DrawLine(EdgePen, new Point(Pad, bot - 1), new Point(sx1, bot - 1));
                }
                if (sx2 < w - Pad)
                {
                    dc.DrawRectangle(selBrush, null, new Rect(sx2, top, (w - Pad) - sx2, th));
                    dc.DrawLine(EdgePen, new Point(sx2, top + 1), new Point(w - Pad, top + 1));
                    dc.DrawLine(EdgePen, new Point(sx2, bot - 1), new Point(w - Pad, bot - 1));
                }
                if (FadeSec > 0.005 && Duration - (End - Start) > 0.05)
                {
                    double x0 = X(0), xDur = X(Duration);
                    EnsureFadeCache(w, h, top, bot, x0, xDur);
                    if (cachedFadeInGeo != null)
                    {
                        dc.DrawGeometry(FadeShade, null, cachedFadeInGeo);
                        dc.DrawLine(FadePen, new Point(x0, bot), new Point(fadeInEndX, top + 1));
                    }
                    if (cachedFadeOutGeo != null)
                    {
                        dc.DrawGeometry(FadeShade, null, cachedFadeOutGeo);
                        dc.DrawLine(FadePen, new Point(fadeOutStartX, top + 1), new Point(xDur, bot));
                    }
                }
                if (sx2 > sx1)
                {
                    dc.DrawRectangle(dimBrush, null, new Rect(sx1, top, sx2 - sx1, th));
                    double midY = top + th / 2.0;
                    dc.DrawLine(TickPen, new Point(sx1 + 4, midY), new Point(sx2 - 4, midY));
                }
            }
            dc.Pop();

            // Comfortable 14px handles + top diamonds for split markers
            DrawHandle(dc, xs, top - 3, th + 6, hoverHit == 1 || drag == 1);
            DrawHandle(dc, xe, top - 3, th + 6, hoverHit == 2 || drag == 2);
            if (!CutOut && Splits.Count > 0)
            {
                for (int i = 0; i < Splits.Count; i++)
                {
                    double xsp = X(Splits[i]);
                    if (xsp < Pad - 4 || xsp > w - Pad + 4) continue;
                    bool hotSp = (hoverHit == 7 && hoverSplitIdx == i) || (drag == 7 && dragSplitIdx == i);
                    DrawSplitDiamond(dc, xsp, top, hotSp);
                }
            }

            // Snap guide line while dragging handle or split marker near saved playhead
            if ((drag == 1 || drag == 2 || drag == 7) && !double.IsNaN(snapAnchor))
            {
                double xa = X(snapAnchor);
                if (xa >= Pad && xa <= w - Pad)
                    dc.DrawLine(TickPen, new Point(xa, top), new Point(xa, bot));
            }

            // Precision vertical hover hairline inside track (helps line up clicks & right-click snaps)
            if (drag == 0 && hovering && hoverHit != 6 && hoverX >= Pad && hoverX <= w - Pad)
                dc.DrawLine(HoverPen, new Point(hoverX, top + 1), new Point(hoverX, bot - 1));

            // Playhead with subtle halo
            double xp = X(Pos);
            if (xp >= Pad - 2 && xp <= w - Pad + 2)
            {
                dc.DrawRectangle(PlayheadHalo, null, new Rect(xp - 2.5, top, 5, th));
                dc.DrawRectangle(Brushes.White, null, new Rect(xp - 1, top - 1, 2, th + 2));
                dc.DrawEllipse(Brushes.White, null, new Point(xp, top - 1.5), 3.6, 3.6);
            }

            // Mini scrollbar when zoomed in (natural drag + click to jump)
            if (zoom > 1.01 && Duration > 0)
            {
                double sy = bot + 4.5;
                dc.DrawRoundedRectangle(App.Panel, null, new Rect(Pad, sy, TrackW, 4.5), 2.25, 2.25);
                double bx = Pad + TrackW * (ViewStart / Duration);
                double bw = Math.Max(22, TrackW * (ViewSpan / Duration));
                double clampedBx = Math.Min(bx, Pad + TrackW - bw);
                Brush thumb = (hoverHit == 6 || drag == 6) ? App.Accent : App.Muted;
                dc.DrawRoundedRectangle(thumb, null, new Rect(clampedBx, sy, Math.Min(bw, Pad + TrackW - clampedBx), 4.5), 2.25, 2.25);
            }

            // Hover / drag time pill in top ruler area
            if (showPill)
            {
                string label;
                double px;
                bool accent = drag == 1 || drag == 2 || drag == 4 || drag == 7 || (drag == 0 && hoverHit == 7);
                if (drag == 1) { label = "In " + App.Fmt(Start) + "  (" + (End - Start).ToString("0.00", CultureInfo.InvariantCulture) + "s)"; px = xs; }
                else if (drag == 2) { label = "Out " + App.Fmt(End) + "  (" + (End - Start).ToString("0.00", CultureInfo.InvariantCulture) + "s)"; px = xe; }
                else if (drag == 7 && dragSplitIdx >= 0 && dragSplitIdx < Splits.Count)
                {
                    double st = Splits[dragSplitIdx];
                    double lo = dragSplitIdx > 0 ? Splits[dragSplitIdx - 1] : Start;
                    double hi = dragSplitIdx + 1 < Splits.Count ? Splits[dragSplitIdx + 1] : End;
                    label = "Split " + (dragSplitIdx + 1) + "  " + App.Fmt(st) + "  (" + (st - lo).ToString("0.0", CultureInfo.InvariantCulture) + "s | " + (hi - st).ToString("0.0", CultureInfo.InvariantCulture) + "s)";
                    px = X(st);
                }
                else if (drag == 4) { label = App.Fmt(Start) + " → " + App.Fmt(End); px = (xs + xe) / 2; }
                else if (drag == 3) { label = App.Fmt(Pos); px = xp; }
                else if (hoverHit == 7 && hoverSplitIdx >= 0 && hoverSplitIdx < Splits.Count) { label = "Split " + (hoverSplitIdx + 1) + "  " + App.Fmt(Splits[hoverSplitIdx]) + "  (right-click remove)"; px = X(Splits[hoverSplitIdx]); }
                else { label = App.Fmt(T(hoverX)); px = hoverX; }
                DrawPill(dc, label, px, accent);
            }
        }

        void EnsureFadeCache(double w, double h, double top, double bot, double xs, double xe)
        {
            double vs = ViewStart;
            if (fadeCacheCutOut == CutOut && Math.Abs(fadeCacheStart - Start) < 0.0005 && Math.Abs(fadeCacheEnd - End) < 0.0005 && Math.Abs(fadeCacheSec - FadeSec) < 0.0005
                && Math.Abs(fadeCacheVs - vs) < 0.0005 && Math.Abs(fadeCacheZoom - zoom) < 0.0005 && Math.Abs(fadeCacheW - w) < 0.5 && Math.Abs(fadeCacheH - h) < 0.5)
                return;
            fadeCacheCutOut = CutOut; fadeCacheStart = Start; fadeCacheEnd = End; fadeCacheSec = FadeSec; fadeCacheVs = vs; fadeCacheZoom = zoom; fadeCacheW = w; fadeCacheH = h;
            double kept = CutOut ? Math.Max(0.05, Duration - (End - Start)) : Math.Max(0.05, End - Start);
            double effFade = Math.Min(FadeSec, kept / 2.0);
            double tStart = CutOut ? 0 : Start;
            double tEnd = CutOut ? Duration : End;
            double inLim = CutOut ? Math.Min(Start, effFade) : effFade;
            double outLim = CutOut ? Math.Min(Duration - End, effFade) : effFade;
            fadeInEndX = X(tStart + inLim);
            fadeOutStartX = X(tEnd - outLim);
            cachedFadeInGeo = fadeInEndX > xs + 1 ? BuildFadeWedge(xs, fadeInEndX, top, bot, true) : null;
            cachedFadeOutGeo = fadeOutStartX < xe - 1 ? BuildFadeWedge(fadeOutStartX, xe, top, bot, false) : null;
        }

        static StreamGeometry BuildFadeWedge(double x1, double x2, double top, double bot, bool fadeIn)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                if (fadeIn)
                {
                    ctx.BeginFigure(new Point(x1, top), true, true);
                    ctx.LineTo(new Point(x2, top), false, false);
                    ctx.LineTo(new Point(x1, bot), false, false);
                }
                else
                {
                    ctx.BeginFigure(new Point(x1, top), true, true);
                    ctx.LineTo(new Point(x2, top), false, false);
                    ctx.LineTo(new Point(x2, bot), false, false);
                }
            }
            g.Freeze();
            return g;
        }

        void DrawEdgeTimes(DrawingContext dc, double w)
        {
            string ls = App.FmtShort(ViewStart), rs = App.FmtShort(ViewEnd);
            if (cachedLeftLbl != ls)
            {
                cachedLeftLbl = ls;
                cachedLeftFt = new FormattedText(ls, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, RulerFont, 10, App.Subtle, cachedPpd);
            }
            if (cachedRightLbl != rs)
            {
                cachedRightLbl = rs;
                cachedRightFt = new FormattedText(rs, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, RulerFont, 10, App.Subtle, cachedPpd);
            }
            dc.DrawText(cachedLeftFt, new Point(Pad, 2));
            dc.DrawText(cachedRightFt, new Point(Math.Max(Pad, w - Pad - cachedRightFt.Width), 2));
        }

        void EnsureSliceNumCache()
        {
            if (cachedSliceNums != null) return;
            cachedSliceNums = new FormattedText[32];
            for (int i = 0; i < cachedSliceNums.Length; i++)
                cachedSliceNums[i] = new FormattedText((i + 1).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Font, 9.5, App.Accent, cachedPpd);
        }

        static void DrawSplitDiamond(DrawingContext dc, double cx, double top, bool hot)
        {
            double r = hot ? 5.2 : 4.2;
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(cx, top - r), true, true);
                ctx.LineTo(new Point(cx + r, top), false, false);
                ctx.LineTo(new Point(cx, top + r), false, false);
                ctx.LineTo(new Point(cx - r, top), false, false);
            }
            g.Freeze();
            dc.DrawGeometry(hot ? App.Accent : Brushes.White, PillPen, g);
        }

        void DrawHandle(DrawingContext dc, double cx, double y, double h, bool hot)
        {
            if (cx < Pad - 12 || cx > ActualWidth - Pad + 12) return;
            dc.DrawRoundedRectangle(hot ? HandleHot : App.Accent, null, new Rect(cx - 7, y, 14, h), 4.5, 4.5);
            double gy = y + h / 2 - 7;
            dc.DrawRectangle(Grip, null, new Rect(cx - 2.2, gy, 1.5, 14));
            dc.DrawRectangle(Grip, null, new Rect(cx + 0.8, gy, 1.5, 14));
        }

        void DrawTicks(DrawingContext dc, double trackTop, bool showMidLabels)
        {
            double span = ViewSpan;
            if (span <= 0) return;
            double w = ActualWidth, vs = ViewStart;
            if (Math.Abs(tickCacheW - w) > 0.5 || Math.Abs(tickCacheZoom - zoom) > 0.0001 || Math.Abs(tickCacheVs - vs) > 0.0001 || Math.Abs(tickCacheDur - Duration) > 0.0001)
            {
                tickCacheW = w; tickCacheZoom = zoom; tickCacheVs = vs; tickCacheDur = Duration;
                cachedTicks.Clear();
                double[] steps = { 0.1, 0.25, 0.5, 1, 2, 5, 10, 15, 30, 60, 120, 300, 600, 1800, 3600 };
                double step = steps[steps.Length - 1];
                double target = span / Math.Max(3, TrackW / 80.0);
                for (int i = 0; i < steps.Length; i++) if (steps[i] >= target) { step = steps[i]; break; }

                double t0 = Math.Ceiling(vs / step) * step;
                double lastLabelEnd = Pad + 44;
                double rightLimit = w - Pad - 44;
                for (double t = t0; t <= ViewEnd + 0.0001; t += step)
                {
                    double x = X(t);
                    if (x < Pad + 24 || x > w - Pad - 24) continue;
                    FormattedText ft = null;
                    double lx = 0;
                    if (x > lastLabelEnd + 28 && x < rightLimit)
                    {
                        string lbl = step < 1 ? App.Fmt(t) : App.FmtShort(t);
                        var cand = new FormattedText(lbl, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, RulerFont, 9.5, App.Subtle, cachedPpd);
                        lx = x - cand.Width / 2;
                        if (lx > lastLabelEnd && lx + cand.Width < rightLimit)
                        {
                            ft = cand;
                            lastLabelEnd = lx + cand.Width + 16;
                        }
                    }
                    cachedTicks.Add(new TickLabel { X = x, LabelX = lx, Text = ft });
                }
            }
            for (int i = 0; i < cachedTicks.Count; i++)
            {
                var tk = cachedTicks[i];
                dc.DrawLine(TickPen, new Point(tk.X, trackTop - 5), new Point(tk.X, trackTop - 1));
                if (showMidLabels && tk.Text != null) dc.DrawText(tk.Text, new Point(tk.LabelX, 2.5));
            }
        }

        void DrawPill(DrawingContext dc, string text, double cx, bool accent)
        {
            if (cachedPillText != text || cachedPillAccent != accent || cachedPillFt == null)
            {
                cachedPillText = text; cachedPillAccent = accent;
                cachedPillFt = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Font, 11, accent ? App.Accent : Brushes.White, cachedPpd);
            }
            double pw = cachedPillFt.Width + 14, ph = 18;
            double left = App.Clamp(cx - pw / 2, 2, Math.Max(2, ActualWidth - pw - 2));
            dc.DrawRoundedRectangle(App.Surface, accent ? PillHotPen : PillPen, new Rect(left, 1, pw, ph), 5, 5);
            dc.DrawText(cachedPillFt, new Point(left + 7, 2.5));
        }

        int FindSplitHit(double x)
        {
            if (CutOut || Splits.Count == 0) return -1;
            int best = -1;
            double bestD = 9.0;
            for (int i = 0; i < Splits.Count; i++)
            {
                double d = Math.Abs(x - X(Splits[i]));
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        int Hit(double x, double y, bool alt)
        {
            double top = RulerH, bot = Math.Max(top + 22, ActualHeight - ScrollH);
            if (zoom > 1.01 && y > bot) return 6;
            double xs = X(Start), xe = X(End);
            double ds = Math.Abs(x - xs), de = Math.Abs(x - xe);
            if (Math.Min(ds, de) <= 13)
            {
                if (ds < de) return 1;
                if (de < ds) return 2;
                return x <= xs ? 1 : 2;
            }
            if (FindSplitHit(x) >= 0) return 7;
            bool insideSel = x > xs + 10 && x < xe - 10;
            bool onEdge = Math.Abs(y - top) <= 6 || Math.Abs(y - bot) <= 6;
            if (insideSel && (alt || onEdge)) return 4;
            return 3;
        }

        void NotifyHover(bool show, double x)
        {
            if (HoverChanged == null) return;
            if (!show || Duration <= 0.1 || x < Pad || x > ActualWidth - Pad) HoverChanged(false, 0, x);
            else HoverChanged(true, T(x), x);
        }

        protected override void OnMouseEnter(MouseEventArgs e)
        {
            hovering = true; hoverX = e.GetPosition(this).X; lastHoverX = hoverX;
            NotifyHover(true, hoverX);
            InvalidateVisual();
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            hovering = false; hoverHit = 0; hoverSplitIdx = -1; lastHoverX = -999;
            NotifyHover(false, -1);
            InvalidateVisual();
        }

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
            // Double-click a handle to snap it to playhead, or double-click a split marker to remove it.
            if (e.ClickCount == 2)
            {
                int h = Hit(pt.X, pt.Y, alt);
                if (h == 1 || h == 2)
                {
                    if (DragStarted != null) DragStarted();
                    if (h == 1) Start = App.Clamp(Pos, 0, Math.Max(0, End - 0.05));
                    else End = App.Clamp(Pos, Math.Min(Duration, Start + 0.05), Duration);
                    ClampSplits();
                    if (Changed != null) Changed();
                    InvalidateVisual();
                    e.Handled = true;
                    return;
                }
                if (h == 7)
                {
                    int si = FindSplitHit(pt.X);
                    if (si >= 0)
                    {
                        if (DragStarted != null) DragStarted();
                        RemoveSplitAt(si);
                        if (Changed != null) Changed();
                        e.Handled = true;
                        return;
                    }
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
                int nh = Hit(pt.X, pt.Y, alt);
                int nsi = nh == 7 ? FindSplitHit(pt.X) : -1;
                if (nh == hoverHit && nsi == hoverSplitIdx && Math.Abs(hoverX - lastHoverX) < 0.6) return;
                hoverHit = nh; hoverSplitIdx = nsi; lastHoverX = hoverX;
                Cursor = (hoverHit == 1 || hoverHit == 2 || hoverHit == 7) ? Cursors.SizeWE : (hoverHit == 4 || hoverHit == 5 || hoverHit == 6 ? Cursors.SizeAll : Cursors.Hand);
                NotifyHover(hoverHit != 6, pt.X);
                InvalidateVisual();
                return;
            }
            bool snap = (Keyboard.Modifiers & ModifierKeys.Shift) == 0;
            Move(pt.X, snap);
            if (drag != 5 && drag != 6) NotifyHover(true, pt.X);
        }

        protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
        {
            var pt = e.GetPosition(this);
            int si = FindSplitHit(pt.X);
            if (si >= 0)
            {
                if (DragStarted != null) DragStarted();
                RemoveSplitAt(si);
                if (Changed != null) Changed();
                e.Handled = true;
                return;
            }
            RightSnap(pt.X);
            e.Handled = true;
        }

        internal void RightSnap(double x)
        {
            if (Duration <= 0.1) return;
            double t = T(x);
            bool toStart = Math.Abs(t - Start) <= Math.Abs(t - End);
            if (DragStarted != null) DragStarted();
            if (toStart) Start = App.Clamp(t, 0, Math.Max(0, End - 0.05));
            else End = App.Clamp(t, Math.Min(Duration, Start + 0.05), Duration);
            ClampSplits();
            Pos = toStart ? Start : End;
            if (Changed != null) Changed();
            if (Seek != null) Seek(Pos);
            InvalidateVisual();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { Release(); ReleaseMouseCapture(); }

        protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); if (drag != 0) Release(); }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            e.Handled = true;
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0 && zoom > 1.01)
            {
                PanBySeconds((e.Delta > 0 ? -0.18 : 0.18) * ViewSpan);
                return;
            }
            double factor = e.Delta > 0 ? 1.35 : (1.0 / 1.35);
            ZoomAt(factor, e.GetPosition(this).X);
        }

        // Pointer logic, separate from WPF events so tests can drive it.
        internal void Press(double x) { Press(x, RulerH + 18, false); }
        internal void Press(double x, double y, bool alt)
        {
            drag = Hit(x, y, alt);
            if (drag == 7) dragSplitIdx = FindSplitHit(x);
            else dragSplitIdx = -1;
            if (drag == 1 || drag == 2 || drag == 4 || drag == 7) { if (DragStarted != null) DragStarted(); }
            if (drag == 1 || drag == 2 || drag == 7) snapAnchor = Pos;
            else snapAnchor = double.NaN;
            if (drag == 4)
            {
                slideAnchorT = T(x); slideOrigStart = Start; slideOrigEnd = End;
                slideOrigSplits = Splits.Count > 0 ? Splits.ToArray() : null;
                InvalidateVisual(); return;
            }
            if (drag == 5) { panAnchorX = x; panOrigViewStart = ViewStart; Cursor = Cursors.SizeAll; return; }
            if (drag == 6)
            {
                // Scrollbar: if clicking outside thumb, jump viewport center to click; then drag naturally
                double bx = Pad + TrackW * (ViewStart / Duration);
                double bw = Math.Max(22, TrackW * (ViewSpan / Duration));
                if (x < bx || x > bx + bw)
                {
                    double frac = App.Clamp((x - Pad) / TrackW, 0, 1);
                    viewStart = App.Clamp(frac * Duration - ViewSpan * 0.5, 0, Math.Max(0, Duration - ViewSpan));
                    waveW = -1;
                }
                panAnchorX = x;
                panOrigViewStart = ViewStart;
                Cursor = Cursors.SizeAll;
                InvalidateVisual();
                return;
            }
            Move(x, false);
        }

        internal void Release()
        {
            bool wasDragging = drag != 0;
            drag = 0; dragSplitIdx = -1; slideOrigSplits = null; snapAnchor = double.NaN; Cursor = Cursors.Hand; InvalidateVisual();
            if (wasDragging && DragEnded != null) DragEnded();
        }

        internal void Move(double x) { Move(x, false); }
        internal void Move(double x, bool snapToPlayhead)
        {
            if (drag == 5)
            {
                double dt = -(x - panAnchorX) / TrackW * ViewSpan;
                viewStart = App.Clamp(panOrigViewStart + dt, 0, Math.Max(0, Duration - ViewSpan));
                waveW = -1;
                InvalidateVisual();
                return;
            }
            if (drag == 6)
            {
                double dt = (x - panAnchorX) / TrackW * Duration;
                viewStart = App.Clamp(panOrigViewStart + dt, 0, Math.Max(0, Duration - ViewSpan));
                waveW = -1;
                InvalidateVisual();
                return;
            }
            if (drag == 4)
            {
                double dt = T(x) - slideAnchorT;
                double span = slideOrigEnd - slideOrigStart;
                double ns = App.Clamp(slideOrigStart + dt, 0, Math.Max(0, Duration - span));
                double appliedDt = ns - slideOrigStart;
                Start = ns;
                End = Math.Min(Duration, ns + span);
                if (slideOrigSplits != null && slideOrigSplits.Length == Splits.Count)
                    for (int i = 0; i < Splits.Count; i++) Splits[i] = slideOrigSplits[i] + appliedDt;
                Pos = App.Clamp(Pos, Start, End);
                if (Changed != null) Changed();
                if (Seek != null) Seek(Start);
                InvalidateVisual();
                return;
            }
            double t = T(x);
            if (snapToPlayhead && (drag == 1 || drag == 2 || drag == 7) && !double.IsNaN(snapAnchor) && Math.Abs(x - X(snapAnchor)) <= 6) t = snapAnchor;
            if (drag == 7 && dragSplitIdx >= 0 && dragSplitIdx < Splits.Count)
            {
                double lo = (dragSplitIdx > 0 ? Splits[dragSplitIdx - 1] : Start) + 0.1;
                double hi = (dragSplitIdx + 1 < Splits.Count ? Splits[dragSplitIdx + 1] : End) - 0.1;
                if (hi >= lo) Splits[dragSplitIdx] = App.Clamp(t, lo, hi);
                t = Splits[dragSplitIdx];
                if (Changed != null) Changed();
            }
            else if (drag == 1) { Start = Math.Min(t, End - 0.05); if (Start < 0) Start = 0; ClampSplits(); t = Start; if (Changed != null) Changed(); }
            else if (drag == 2) { End = Math.Max(t, Start + 0.05); if (End > Duration) End = Duration; ClampSplits(); t = End; if (Changed != null) Changed(); }
            Pos = t;
            if (Seek != null) Seek(t);
            InvalidateVisual();
        }
    }

    // ---------- Undo snapshot ----------
    struct EditState
    {
        public double Start, End, ClipVol, Fade, MaxMB;
        public double CropX, CropY, CropW, CropH;
        public int OutputMode, RotateDeg, SpeedIdx;
        public bool Normalize, CutOut, FlipH, FastCopy;
        public double[] Splits;
    }

    // ---------- Editor ----------
    class EditorWindow : Window
    {
        string src;
        readonly MediaPlayer me = new MediaPlayer();   // MediaElement never opens audio-only files
        readonly Border video = new Border { Visibility = Visibility.Hidden };
        readonly AudioVisualizer audioViz = new AudioVisualizer();
        readonly CropOverlay cropOverlay = new CropOverlay();
        readonly Timeline tl = new Timeline();
        readonly TextBlock stageBadgeTxt, stageName, stageSub, stagePlayhead, infoBadge, queueLbl, hoverThumbTime, startLbl, endLbl, durLbl, sizeLbl, clipVolLbl, hudText, statusMain, copyImgLink, copyImgSep, copyFileLink, openTrimLink, openTrimSep;
        readonly Border stageBorder, stageBadge, startChip, endChip, durChip, cropMini, rotateMini, flipMini, frameMini, cropBar, cropFreeBtn, crop169Btn, crop916Btn, crop11Btn, crop45Btn, optionsPill, optionsDrawer, loopPill, speedPill, cutOutPill, splitPill, fastPill, muteBtn, clipMuteBtn, fadePill, outPill, normPill, limitPill, autoTrimPill, setInPill, setOutPill, undoPill, redoPill, resetPill, saveAsPill, saveBtn, zoomPill, infoPill, queuePill, hoverThumbCard, hudBadge, dropOverlay, helpOverlay, progTrack, progFill;
        readonly ImageBrush hoverThumbBrush = new ImageBrush { Stretch = Stretch.UniformToFill, ViewboxUnits = BrushMappingMode.RelativeToBoundingBox };
        readonly TranslateTransform hoverThumbXform = new TranslateTransform();
        readonly PlayPauseIcon playIcon = new PlayPauseIcon();
        readonly SpeakerIcon prevVolIcon = new SpeakerIcon(), clipVolIcon = new SpeakerIcon();
        readonly StackPanel timePanel, statusActions, topRight, topLeft;
        readonly MiniSlider prevVolSlider, clipVolSlider;
        readonly Grid stage = new Grid();
        readonly TextBox inlineBox;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        readonly DispatcherTimer hudTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };

        bool playing, busy, broken, canPreview, muted, loop, hasVideo, editingTime, ffmpegPresent, optionsOpen, normalizeAudio, cutOutMode, cropEditing, flipH, fastCopy;
        FrameworkElement stageAudio;
        Border activeEditChip;
        double previewVol = 0.85, clipVol = 1.0, fadeSec = 0.0, maxMB = 0.0, lastTickPos = -1, currentFadeMul = 1.0;
        long lastScrubMs;
        int speedIdx = 2;   // 1.0x
        int outputMode = 0; // Video: 0=Original, 1=Audio only, 2=Mute video, 3=GIF (if ffmpeg); Audio: 0=Original, 1..N=targets
        int rotateDeg = 0;  // 0, 90, 180, 270 clockwise
        int editTarget = 0; // 1=Start, 2=End, 3=Duration
        long fileBytes;
        string lastSaved;
        readonly List<string> lastSavedFiles = new List<string>();
        List<string> sessionQueue;
        int queueIdx = -1;
        Point dragStartPt;
        bool dragStatusArmed;
        Process workerProc;
        bool workerCanceled;
        CancellationTokenSource waveCts, filmCts;

        const double AudioBaseHeight = 342;
        const double DrawerExtraHeight = 84;
        static readonly double[] Speeds = { 0.5, 0.75, 1.0, 1.25, 1.5, 2.0 };
        static readonly double[] Fades = { 0.0, 0.5, 1.0, 2.0, 3.0 };
        static readonly double[] Limits = { 0.0, 10.0, 25.0 };
        readonly List<EditState> undo = new List<EditState>();
        readonly List<EditState> redo = new List<EditState>();

        public EditorWindow(string file) : this(file, null) { }

        public EditorWindow(string file, List<string> queue)
        {
            ffmpegPresent = Trimmer.FindFfmpeg() != null;
            previewVol = Prefs.PreviewVolume;
            muted = Prefs.Muted;
            loop = Prefs.Loop;
            if (queue != null && queue.Count > 1)
            {
                sessionQueue = new List<string>(queue);
                queueIdx = sessionQueue.FindIndex(f => string.Equals(f, Path.GetFullPath(file), StringComparison.OrdinalIgnoreCase));
                if (queueIdx < 0) queueIdx = 0;
            }

            var initWa = SystemParameters.WorkArea;
            Width = Math.Min(initWa.Width * 0.92, Prefs.WindowWidth);
            Height = AudioBaseHeight; MinWidth = 680; MinHeight = 276;
            Background = App.Bg; FontFamily = new FontFamily("Segoe UI");
            UseLayoutRounding = true;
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

            // ---- Stage (video or elevated audio card, smooth hover chrome, HUD) ----
            var audioCenter = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(28, 0, 28, 0) };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            stageBadgeTxt = App.Text("AUDIO", 10.5, App.Accent);
            stageBadgeTxt.FontWeight = FontWeights.Bold;
            stageBadge = new Border
            {
                Background = App.AccentSubtle, BorderBrush = App.AccentDim, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(0, 1, 9, 0), VerticalAlignment = VerticalAlignment.Center, Child = stageBadgeTxt
            };
            stageName = App.Text("", 18, Brushes.White);
            stageName.FontWeight = FontWeights.SemiBold;
            titleRow.Children.Add(stageBadge);
            titleRow.Children.Add(stageName);

            var metaRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 0) };
            stageSub = App.Text("", 12, App.Muted);
            stagePlayhead = App.Text("", 12, Brushes.White);
            stagePlayhead.FontFamily = new FontFamily("Consolas, Segoe UI");
            stagePlayhead.Margin = new Thickness(10, 0, 0, 0);
            metaRow.Children.Add(stageSub);
            metaRow.Children.Add(stagePlayhead);

            audioCenter.Children.Add(titleRow);
            audioCenter.Children.Add(metaRow);
            audioCenter.Children.Add(audioViz);
            stage.Children.Add(audioCenter);
            stageAudio = audioCenter;
            stage.Children.Add(video);
            stage.Children.Add(cropOverlay);
            stage.Background = App.StageBg;
            stage.Cursor = Cursors.Hand;
            stage.MouseLeftButtonDown += (s, e) =>
            {
                if (cropEditing) return;
                if (e.ClickCount == 2) WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                else Toggle();
            };

            topLeft = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(10), Opacity = 0.78 };
            infoBadge = App.Text("", 11.5, App.Muted);
            infoPill = new Border { Background = App.BadgeBg, BorderBrush = App.LineSoft, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 6, 0), Child = infoBadge, Visibility = Visibility.Collapsed, IsHitTestVisible = false };

            // Multi-file drop queue navigator (‹  1 / N  ›), visible only when 2+ files were dropped
            var qRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var qPrev = MakeMiniArrow("‹", () => OpenSiblingFile(-1), "Previous queued file (PgUp)");
            queueLbl = App.Text("1 / 1", 11, App.Accent);
            queueLbl.FontFamily = new FontFamily("Consolas, Segoe UI");
            queueLbl.FontWeight = FontWeights.SemiBold;
            queueLbl.Margin = new Thickness(4, 0, 4, 0);
            var qNext = MakeMiniArrow("›", () => OpenSiblingFile(1), "Next queued file (PgDn)");
            qRow.Children.Add(qPrev); qRow.Children.Add(queueLbl); qRow.Children.Add(qNext);
            queuePill = new Border
            {
                Background = App.BadgeBg, BorderBrush = App.AccentDim, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6), Padding = new Thickness(4, 2, 4, 2), Height = 25,
                Child = qRow, Visibility = Visibility.Collapsed
            };
            queuePill.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            topLeft.Children.Add(infoPill);
            topLeft.Children.Add(queuePill);
            stage.Children.Add(topLeft);

            topRight = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(10), Opacity = 0.62 };
            cropMini = App.Pill(Icons.Crop, "Crop", ToggleCropEdit, ResetCropAction, "Crop video frame (C · right-click reset)");
            cropMini.Background = App.BadgeBg; cropMini.Height = 25; cropMini.Padding = new Thickness(9, 0, 9, 0); cropMini.Margin = new Thickness(0, 0, 6, 0); cropMini.Visibility = Visibility.Collapsed;
            rotateMini = App.Pill(Icons.Rotate, "Rot", CycleRotate, () => SetRotate(0, true), "Rotate video 90° clockwise (V · right-click reset)");
            rotateMini.Background = App.BadgeBg; rotateMini.Height = 25; rotateMini.Padding = new Thickness(9, 0, 9, 0); rotateMini.Margin = new Thickness(0, 0, 6, 0); rotateMini.Visibility = Visibility.Collapsed;
            flipMini = App.Pill(Icons.Flip, "Flip", ToggleFlipH, () => { if (flipH) ToggleFlipH(); }, "Mirror video horizontally (H · right-click reset)");
            flipMini.Background = App.BadgeBg; flipMini.Height = 25; flipMini.Padding = new Thickness(9, 0, 9, 0); flipMini.Margin = new Thickness(0, 0, 6, 0); flipMini.Visibility = Visibility.Collapsed;
            frameMini = App.Pill(Icons.Frame, "Frame", SaveCurrentFrame, CopyCurrentFrameToClipboard, "Save current frame PNG (G · right-click or Ctrl+Shift+C to copy image)");
            frameMini.Background = App.BadgeBg; frameMini.Height = 25; frameMini.Padding = new Thickness(9, 0, 9, 0); frameMini.Margin = new Thickness(0, 0, 6, 0); frameMini.Visibility = Visibility.Collapsed;
            var openMini = App.Pill("Open", OpenAnotherFile, null, "Open another file (Ctrl+O · Ctrl+V paste)");
            openMini.Background = App.BadgeBg; openMini.Height = 25; openMini.Padding = new Thickness(10, 0, 10, 0);
            var helpMini = App.Pill("?", ToggleHelp, null, "Keyboard shortcuts (F1)");
            helpMini.Background = App.BadgeBg; helpMini.Height = 25; helpMini.Padding = new Thickness(9, 0, 9, 0); helpMini.Margin = new Thickness(6, 0, 0, 0);
            topRight.Children.Add(cropMini);
            topRight.Children.Add(rotateMini);
            topRight.Children.Add(flipMini);
            topRight.Children.Add(frameMini);
            topRight.Children.Add(openMini);
            topRight.Children.Add(helpMini);
            stage.Children.Add(topRight);
            stage.MouseEnter += delegate { AnimateOpacity(topRight, 1.0, 130); AnimateOpacity(topLeft, 1.0, 130); };
            stage.MouseLeave += delegate { AnimateOpacity(topRight, cropEditing ? 1.0 : 0.62, 180); AnimateOpacity(topLeft, 0.78, 180); };

            // Floating Crop Preset Bar (only visible while editing video crop)
            var cropRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            cropFreeBtn = MakeCropPresetBtn("Free", 0);
            crop169Btn = MakeCropPresetBtn("16:9", 16.0 / 9.0);
            crop916Btn = MakeCropPresetBtn("9:16", 9.0 / 16.0);
            crop11Btn = MakeCropPresetBtn("1:1", 1.0);
            crop45Btn = MakeCropPresetBtn("4:5", 4.0 / 5.0);
            var cropResetBtn = App.Pill("Reset", ResetCropAction, null, "Reset to full frame");
            cropResetBtn.Height = 24; cropResetBtn.Padding = new Thickness(8, 0, 8, 0); cropResetBtn.Margin = new Thickness(6, 0, 0, 0);
            var cropDoneBtn = App.Button("Done", App.Accent, Brushes.Black, () => SetCropEditing(false), "Finish crop (C or Esc)");
            cropDoneBtn.Height = 24; cropDoneBtn.CornerRadius = new CornerRadius(6); cropDoneBtn.Padding = new Thickness(11, 0, 11, 0); cropDoneBtn.Margin = new Thickness(6, 0, 0, 0);
            ((TextBlock)cropDoneBtn.Child).FontSize = 11.8;
            cropRow.Children.Add(cropFreeBtn);
            cropRow.Children.Add(crop169Btn);
            cropRow.Children.Add(crop916Btn);
            cropRow.Children.Add(crop11Btn);
            cropRow.Children.Add(crop45Btn);
            cropRow.Children.Add(cropResetBtn);
            cropRow.Children.Add(cropDoneBtn);
            cropBar = new Border
            {
                Background = App.BadgeBg, BorderBrush = App.Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9), Padding = new Thickness(7, 5, 7, 5),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 10), Child = cropRow, Visibility = Visibility.Collapsed
            };
            cropBar.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            stage.Children.Add(cropBar);

            cropOverlay.DragStarted += PushUndo;
            cropOverlay.Changed += () => { ClearFastIfNeeded(); UpdateCropUi(); UpdateVideoInfoBadge(); UpdateOutputPills(); };
            cropOverlay.DoubleReset += ResetCropAction;

            // YouTube-style hover thumbnail preview card (reuses cached 16-frame Filmstrip with zero allocs)
            var thumbGrid = new Grid { Width = 152, Height = 86 };
            thumbGrid.Children.Add(new Border { CornerRadius = new CornerRadius(6), Background = hoverThumbBrush });
            hoverThumbTime = App.Text("0:00.00", 10.5, Brushes.White);
            hoverThumbTime.FontFamily = new FontFamily("Consolas, Segoe UI");
            hoverThumbTime.FontWeight = FontWeights.SemiBold;
            var thumbTimeBadge = new Border
            {
                Background = App.Freeze(new SolidColorBrush(Color.FromArgb(0xD8, 0x0B, 0x0B, 0x0B))),
                CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 1.5, 6, 1.5),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 5), Child = hoverThumbTime
            };
            thumbGrid.Children.Add(thumbTimeBadge);
            hoverThumbCard = new Border
            {
                Background = App.Surface, BorderBrush = App.Line, BorderThickness = new Thickness(1.2),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(2),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 10), RenderTransform = hoverThumbXform,
                Child = thumbGrid, Visibility = Visibility.Collapsed, IsHitTestVisible = false
            };
            stage.Children.Add(hoverThumbCard);

            hudText = App.Text("", 12.5, Brushes.White); hudText.FontWeight = FontWeights.SemiBold;
            hudBadge = new Border { Background = App.BadgeBg, BorderBrush = App.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 5, 12, 5), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 10), Child = hudText, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
            stage.Children.Add(hudBadge);

            zoomPill = App.Pill("1×", () => { tl.ResetZoom(); ShowHud("Zoom 1×"); }, null, "Reset timeline zoom (Ctrl+0)");
            zoomPill.Background = App.BadgeBg;
            zoomPill.HorizontalAlignment = HorizontalAlignment.Right;
            zoomPill.VerticalAlignment = VerticalAlignment.Bottom;
            zoomPill.Height = 24;
            zoomPill.Padding = new Thickness(9, 0, 9, 0);
            zoomPill.Margin = new Thickness(10);
            zoomPill.Visibility = Visibility.Collapsed;
            stage.Children.Add(zoomPill);

            stageBorder = new Border { CornerRadius = new CornerRadius(12), BorderBrush = App.LineSoft, BorderThickness = new Thickness(1), Background = App.StageBg, Child = stage, ClipToBounds = true };
            root.Children.Add(stageBorder);

            // ---- Timeline ----
            tl.Margin = new Thickness(0, 10, 0, 4);
            Grid.SetRow(tl, 1);
            root.Children.Add(tl);

            // ---- Main Control Bar (uniform 34px rhythm: Play · Timecodes · Listening Vol · Options · Save trim) ----
            var mainBar = new Grid { Margin = new Thickness(0, 5, 0, 0) };
            mainBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            mainBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            mainBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var playBtn = MakeIconButton(playIcon, Toggle, "Play / Pause (Space)", App.Panel);
            playBtn.BorderBrush = App.Line; playBtn.BorderThickness = new Thickness(1);
            playBtn.CornerRadius = new CornerRadius(8); playBtn.Width = 46; playBtn.Height = 34; playBtn.Padding = new Thickness(0);
            mainBar.Children.Add(playBtn);

            timePanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 0, 6, 0) };
            startChip = MakeTimeChip("Start time — click to type · right-click = set to playhead (I)", Brushes.White, () => BeginInlineEdit(1), () => SetHandleAtPlayhead(true), out startLbl);
            var arrowLbl = App.Text("→", 12.5, App.Subtle); arrowLbl.FontFamily = new FontFamily("Consolas, Segoe UI"); arrowLbl.Margin = new Thickness(2, 0, 2, 0);
            endChip = MakeTimeChip("End time — click to type · right-click = set to playhead (O)", Brushes.White, () => BeginInlineEdit(2), () => SetHandleAtPlayhead(false), out endLbl);
            durChip = MakeTimeChip("Selection length — click to type exact duration", App.Accent, () => BeginInlineEdit(3), null, out durLbl);
            durChip.Margin = new Thickness(4, 0, 0, 0);
            durLbl.FontWeight = FontWeights.SemiBold;
            sizeLbl = App.Text("", 11.5, App.Muted); sizeLbl.Margin = new Thickness(4, 0, 0, 0);

            inlineBox = new TextBox
            {
                Width = 84, Height = 26, FontSize = 13, FontFamily = new FontFamily("Consolas, Segoe UI"),
                Background = App.Surface, Foreground = App.Accent, CaretBrush = App.Accent,
                BorderBrush = App.Accent, BorderThickness = new Thickness(1),
                Padding = new Thickness(5, 2, 5, 2), VerticalContentAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            inlineBox.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) { CommitInlineEdit(); e.Handled = true; }
                else if (e.Key == Key.Escape) { CancelInlineEdit(); e.Handled = true; }
            };
            inlineBox.LostFocus += delegate { if (editingTime) CancelInlineEdit(); };

            timePanel.Children.Add(startChip);
            timePanel.Children.Add(arrowLbl);
            timePanel.Children.Add(endChip);
            timePanel.Children.Add(durChip);
            timePanel.Children.Add(sizeLbl);
            Grid.SetColumn(timePanel, 1);
            mainBar.Children.Add(timePanel);

            var rightCtrl = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            muteBtn = MakeIconButton(prevVolIcon, ToggleMute, "Listening volume — click to mute (M)");
            prevVolSlider = new MiniSlider(64) { Min = 0, Max = 1, Value = previewVol, DefaultValue = 0.85, FillBrush = Brushes.White, ToolTip = "Listening volume (↑/↓ or scroll)" };
            prevVolSlider.ValueChanged += v =>
            {
                previewVol = v;
                if (muted && v > 0) muted = false;
                ApplyAudioVolume();
                ShowHud(muted ? "Muted" : "Volume " + ((int)Math.Round(previewVol * 100)) + "%");
            };
            prevVolSlider.DragEnded += () =>
            {
                Prefs.PreviewVolume = previewVol;
                Prefs.Muted = muted;
            };
            optionsPill = App.Pill(Icons.Sliders, "Options", ToggleOptions, null, "Export volume, fade, speed, format, GIF, cut out & tools (E)");
            optionsPill.Height = 34;
            optionsPill.CornerRadius = new CornerRadius(8);
            optionsPill.Margin = new Thickness(7, 0, 7, 0);
            optionsPill.Padding = new Thickness(11, 0, 11, 0);
            saveBtn = App.Button("Save trim", App.Accent, Brushes.Black, OnSaveClick, "Save trimmed file (Enter or Ctrl+S)");
            saveBtn.Padding = new Thickness(14, 0, 14, 0);
            rightCtrl.Children.Add(muteBtn);
            rightCtrl.Children.Add(prevVolSlider);
            rightCtrl.Children.Add(optionsPill);
            rightCtrl.Children.Add(saveBtn);
            Grid.SetColumn(rightCtrl, 2);
            mainBar.Children.Add(rightCtrl);

            Grid.SetRow(mainBar, 2);
            root.Children.Add(mainBar);

            // ---- Collapsible 2-Row Options Drawer (zero overflow at MinWidth=680) ----
            optionsDrawer = new Border
            {
                Background = App.Surface, BorderBrush = App.Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed
            };
            var drawerStack = new StackPanel();

            // Row 1: Export (Volume, Fade, Output mode/format, Norm, Size cap, Auto-trim)
            var row1 = new DockPanel { LastChildFill = true };
            var expTag = MakeSectionTag("EXPORT");
            DockPanel.SetDock(expTag, Dock.Left);
            row1.Children.Add(expTag);

            autoTrimPill = App.Pill("Auto-trim", AutoTrimSilence, null, "Auto-trim leading & trailing silence from waveform (T)");
            autoTrimPill.Padding = new Thickness(8, 0, 8, 0);
            DockPanel.SetDock(autoTrimPill, Dock.Right);
            row1.Children.Add(autoTrimPill);

            var expControls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var cvTitle = App.Text("Vol", 11.5, App.Muted); cvTitle.Margin = new Thickness(0, 0, 2, 0);
            clipMuteBtn = MakeIconButton(clipVolIcon, ToggleClipMute, "Mute / restore exported clip volume");
            clipVolSlider = new MiniSlider(56)
            {
                Min = 0, Max = 2, Value = 1.0, DefaultValue = 1.0, SnapValue = 1.0, SnapThreshold = 0.08, WheelStep = 0.05,
                FillBrush = Brushes.White,
                ToolTip = "Exported clip volume (0% Mute to 200% Boost · double-click to reset to 100%)"
            };
            clipVolSlider.DragStarted += PushUndo;
            clipVolSlider.ValueChanged += v =>
            {
                clipVol = Math.Round(v * 20) / 20.0;
                ClearFastIfNeeded();
                UpdateClipVolUi();
                UpdateOutputPills();
                ApplyAudioVolume();
                ShowHud((clipVol <= 0.005 ? "Export vol: Muted" : "Export vol: " + ((int)Math.Round(clipVol * 100)) + "%") + EffectsWarning());
            };
            clipVolLbl = App.Text("100%", 11, App.Muted); clipVolLbl.Width = 30; clipVolLbl.FontFamily = new FontFamily("Consolas, Segoe UI");

            fadePill = App.Pill("Fade: Off", CycleFade, () => { PushUndo(); fadeSec = 0; UpdateOutputPills(); ShowHud("Fade: Off"); }, "Fade in & out on export + live preview (F · right-click off)");
            fadePill.Margin = new Thickness(4, 0, 0, 0); fadePill.Padding = new Thickness(7, 0, 7, 0);

            outPill = App.Pill("Original", CycleOutputMode, () => { PushUndo(); outputMode = 0; UpdateOutputPills(); ApplyAudioVolume(); UpdateTimes(); ShowHud("Output: Original"); }, "Export mode / format (right-click to reset)");
            outPill.Margin = new Thickness(4, 0, 0, 0); outPill.Padding = new Thickness(7, 0, 7, 0);

            normPill = App.Pill("Norm", ToggleNormalize, null, "Auto-level loudness on export (N)");
            normPill.Margin = new Thickness(4, 0, 0, 0); normPill.Padding = new Thickness(7, 0, 7, 0);

            limitPill = App.Pill("Limit", CycleSizeLimit, () => { PushUndo(); maxMB = 0; UpdateOutputPills(); UpdateTimes(); ShowHud("Size limit: Off"); }, "Compress video to fit Discord 10 MB or 25 MB limit (D · right-click off)");
            limitPill.Margin = new Thickness(4, 0, 0, 0); limitPill.Padding = new Thickness(7, 0, 7, 0);
            limitPill.Visibility = Visibility.Collapsed;

            fastPill = App.Pill(Icons.Bolt, "Fast", ToggleFastCopy, null, "Instant lossless stream copy — zero re-encode, snaps to keyframe (K)");
            fastPill.Margin = new Thickness(4, 0, 0, 0); fastPill.Padding = new Thickness(7, 0, 7, 0);

            expControls.Children.Add(cvTitle);
            expControls.Children.Add(clipMuteBtn);
            expControls.Children.Add(clipVolSlider);
            expControls.Children.Add(clipVolLbl);
            expControls.Children.Add(fadePill);
            expControls.Children.Add(outPill);
            expControls.Children.Add(normPill);
            expControls.Children.Add(limitPill);
            expControls.Children.Add(fastPill);
            row1.Children.Add(expControls);

            // Divider between Row 1 and Row 2
            var divider = new Border { Height = 1, Background = App.LineSoft, Margin = new Thickness(0, 7, 0, 7) };

            // Row 2: Playback & Quick Edit tools
            var row2 = new Grid();
            row2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row2.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var row2Left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row2Left.Children.Add(MakeSectionTag("TOOLS"));
            cutOutPill = App.Pill(Icons.CutOut, "Cut out", ToggleCutOut, () => { if (cutOutMode) ToggleCutOut(); }, "Remove middle selection and join the rest (X · right-click Keep)");
            cutOutPill.Padding = new Thickness(7, 0, 7, 0);
            splitPill = App.Pill(Icons.Split, "Split", AddSplitMarker, ClearSplitMarkers, "Split into multiple clips at playhead (B · right-click or Shift+B to clear)");
            splitPill.Margin = new Thickness(4, 0, 0, 0); splitPill.Padding = new Thickness(7, 0, 7, 0);
            loopPill = App.Pill(Icons.Loop, "Loop", ToggleLoop, null, "Loop selection (L)");
            loopPill.Margin = new Thickness(4, 0, 0, 0); loopPill.Padding = new Thickness(7, 0, 7, 0);
            speedPill = App.Pill("1×", CycleSpeed, () => SetSpeed(2, true), "Clip speed for preview & export (right-click for 1×)");
            speedPill.Margin = new Thickness(4, 0, 0, 0); speedPill.Padding = new Thickness(7, 0, 7, 0);
            var sep = new Border { Width = 1, Height = 16, Background = App.Line, Margin = new Thickness(5, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center };
            setInPill = App.Pill("In [", () => SetHandleAtPlayhead(true), null, "Set start handle to playhead (I)");
            setInPill.Padding = new Thickness(7, 0, 7, 0);
            setOutPill = App.Pill("Out ]", () => SetHandleAtPlayhead(false), null, "Set end handle to playhead (O)");
            setOutPill.Margin = new Thickness(4, 0, 0, 0); setOutPill.Padding = new Thickness(7, 0, 7, 0);
            undoPill = App.Pill("Undo", Undo, null, "Undo (Ctrl+Z)");
            undoPill.Margin = new Thickness(4, 0, 0, 0); undoPill.Padding = new Thickness(7, 0, 7, 0);
            redoPill = App.Pill("Redo", Redo, null, "Redo (Ctrl+Y)");
            redoPill.Margin = new Thickness(4, 0, 0, 0); redoPill.Padding = new Thickness(7, 0, 7, 0);

            row2Left.Children.Add(cutOutPill);
            row2Left.Children.Add(splitPill);
            row2Left.Children.Add(loopPill);
            row2Left.Children.Add(speedPill);
            row2Left.Children.Add(sep);
            row2Left.Children.Add(setInPill);
            row2Left.Children.Add(setOutPill);
            row2Left.Children.Add(undoPill);
            row2Left.Children.Add(redoPill);
            row2.Children.Add(row2Left);

            var row2Right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            resetPill = App.Pill("Reset", ResetEdits, null, "Reset trim & options (R)");
            resetPill.Padding = new Thickness(7, 0, 7, 0);
            resetPill.Visibility = Visibility.Collapsed;
            saveAsPill = App.Pill("Save as…", SaveAs, null, "Choose output folder & filename (Ctrl+Shift+S)");
            saveAsPill.Margin = new Thickness(4, 0, 0, 0); saveAsPill.Padding = new Thickness(7, 0, 7, 0);
            row2Right.Children.Add(resetPill);
            row2Right.Children.Add(saveAsPill);
            Grid.SetColumn(row2Right, 1);
            row2.Children.Add(row2Right);

            drawerStack.Children.Add(row1);
            drawerStack.Children.Add(divider);
            drawerStack.Children.Add(row2);
            optionsDrawer.Child = drawerStack;
            Grid.SetRow(optionsDrawer, 3);
            root.Children.Add(optionsDrawer);

            // ---- Progress bar + Status bar (with drag-out saved file!) ----
            var footer = new StackPanel { Margin = new Thickness(2, 9, 2, 0) };
            progFill = new Border { Background = App.Accent, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            progTrack = new Border { Height = 3, Background = App.Panel, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 0, 6), Child = progFill, Visibility = Visibility.Collapsed };
            footer.Children.Add(progTrack);

            var statusRow = new DockPanel();
            statusActions = new StackPanel { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed };
            DockPanel.SetDock(statusActions, Dock.Right);
            copyImgLink = MakeActionLink("Copy image", CopySavedImage);
            copyImgSep = App.Text("  ·  ", 12, App.Subtle);
            statusActions.Children.Add(copyImgLink);
            statusActions.Children.Add(copyImgSep);
            copyFileLink = MakeActionLink("Copy file", CopySavedFile);
            statusActions.Children.Add(copyFileLink);
            statusActions.Children.Add(App.Text("  ·  ", 12, App.Subtle));
            statusActions.Children.Add(MakeActionLink("Show in folder", ShowInFolder));
            openTrimSep = App.Text("  ·  ", 12, App.Subtle);
            openTrimLink = MakeActionLink("Open trim", OpenSavedFile);
            statusActions.Children.Add(openTrimSep);
            statusActions.Children.Add(openTrimLink);
            statusRow.Children.Add(statusActions);

            statusMain = App.Text("", 12, App.Muted);
            statusMain.MouseLeftButtonDown += (s, e) =>
            {
                if (lastSaved != null && File.Exists(lastSaved))
                {
                    dragStartPt = e.GetPosition(this);
                    dragStatusArmed = true;
                }
            };
            statusMain.MouseMove += (s, e) =>
            {
                if (!dragStatusArmed || e.LeftButton != MouseButtonState.Pressed || lastSaved == null || !File.Exists(lastSaved)) return;
                var cur = e.GetPosition(this);
                if (Math.Abs(cur.X - dragStartPt.X) > 6 || Math.Abs(cur.Y - dragStartPt.Y) > 6)
                {
                    dragStatusArmed = false;
                    try
                    {
                        string[] dropFiles = lastSavedFiles.Count > 0 ? lastSavedFiles.ToArray() : new[] { lastSaved };
                        var data = new DataObject(DataFormats.FileDrop, dropFiles);
                        DragDrop.DoDragDrop(statusMain, data, DragDropEffects.Copy);
                    }
                    catch { }
                }
            };
            statusMain.MouseLeftButtonUp += delegate { dragStatusArmed = false; };
            statusRow.Children.Add(statusMain);
            footer.Children.Add(statusRow);
            Grid.SetRow(footer, 4);
            root.Children.Add(footer);

            // ---- Drag & drop overlay ----
            var dropText = App.Text("Drop audio or video file to open", 18, App.Accent);
            dropText.FontWeight = FontWeights.SemiBold; dropText.HorizontalAlignment = HorizontalAlignment.Center; dropText.VerticalAlignment = VerticalAlignment.Center;
            dropOverlay = new Border { Background = App.Freeze(new SolidColorBrush(Color.FromArgb(0xDC, 0x0B, 0x0B, 0x0B))), BorderBrush = App.Accent, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(12), Margin = new Thickness(12), Child = dropText, Visibility = Visibility.Collapsed, IsHitTestVisible = false };

            // ---- Shortcuts Help overlay ----
            helpOverlay = BuildHelpOverlay();

            outer.Children.Add(root);
            outer.Children.Add(dropOverlay);
            outer.Children.Add(helpOverlay);
            Content = outer;

            // Events
            tl.DragStarted += PushUndo;
            tl.Seek += OnTimelineSeek;
            tl.DragEnded += FlushScrubSeek;
            tl.Changed += () => { UpdateTimes(); UpdateOutputPills(); };
            tl.ZoomChanged += UpdateZoomBadge;
            tl.HoverChanged += OnTimelineHover;
            me.MediaOpened += OnOpened;
            me.MediaFailed += OnFailed;
            me.MediaEnded += OnMediaEnded;
            timer.Tick += Tick;
            hudTimer.Tick += delegate
            {
                hudTimer.Stop();
                var anim = new DoubleAnimation(0, TimeSpan.FromMilliseconds(220));
                anim.Completed += delegate { if (hudBadge.Opacity <= 0.05) hudBadge.Visibility = Visibility.Collapsed; };
                hudBadge.BeginAnimation(OpacityProperty, anim);
            };
            Loaded += delegate { LoadFile(file); };
            Closed += OnWindowClosed;
            PreviewKeyDown += OnKey;

            DragEnter += OnDragOver;
            DragOver += OnDragOver;
            DragLeave += delegate { dropOverlay.Visibility = Visibility.Collapsed; };
            Drop += (s, e) =>
            {
                dropOverlay.Visibility = Visibility.Collapsed;
                var files = App.CollectMediaFiles(e.Data.GetData(DataFormats.FileDrop) as string[]);
                if (files.Count > 0) LoadBatch(files);
            };

            App.SetPillActive(loopPill, loop, null);
            ApplyAudioVolume();
            UpdateClipVolUi();
            UpdateOutputPills();
            UpdateUndoButtons();
        }

        static void AnimateOpacity(UIElement el, double to, int ms)
        {
            el.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)));
        }

        static TextBlock MakeSectionTag(string label)
        {
            var t = App.Text(label, 9.5, App.Subtle);
            t.FontWeight = FontWeights.Bold;
            t.Width = 42;
            t.Margin = new Thickness(0, 0, 6, 0);
            return t;
        }

        void OnDragOver(object s, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effects = DragDropEffects.Copy; dropOverlay.Visibility = Visibility.Visible; }
            else e.Effects = DragDropEffects.None;
            e.Handled = true;
        }

        static Border MakeMiniArrow(string glyph, Action click, string tip)
        {
            var t = App.Text(glyph, 13, Brushes.White); t.FontWeight = FontWeights.Bold;
            var b = new Border { Background = Brushes.Transparent, CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 0, 5, 1), Child = t, Cursor = Cursors.Hand, ToolTip = tip, VerticalAlignment = VerticalAlignment.Center };
            bool down = false;
            b.MouseEnter += delegate { b.Background = App.PanelHover; };
            b.MouseLeave += delegate { down = false; b.Background = Brushes.Transparent; };
            b.MouseLeftButtonDown += (s, e) => { down = true; e.Handled = true; };
            b.MouseLeftButtonUp += (s, e) => { bool fire = down; down = false; e.Handled = true; if (fire && click != null) click(); };
            return b;
        }

        Border MakeIconButton(FrameworkElement icon, Action onClick, string tip) { return MakeIconButton(icon, onClick, tip, Brushes.Transparent); }

        Border MakeIconButton(FrameworkElement icon, Action onClick, string tip, Brush normalBg)
        {
            var b = new Border { Background = normalBg, CornerRadius = new CornerRadius(6), Padding = new Thickness(5, 4, 5, 4), Child = icon, Cursor = Cursors.Hand, ToolTip = tip, VerticalAlignment = VerticalAlignment.Center };
            bool down = false;
            b.MouseEnter += delegate { b.Background = App.PanelHover; };
            b.MouseLeave += delegate { down = false; b.Background = normalBg; };
            b.MouseLeftButtonDown += (s, e) => { down = true; b.Background = App.PanelPress; e.Handled = true; };
            b.MouseLeftButtonUp += (s, e) =>
            {
                bool fire = down; down = false;
                b.Background = b.IsMouseOver ? App.PanelHover : normalBg;
                e.Handled = true;
                if (fire && onClick != null) onClick();
            };
            return b;
        }

        Border MakeTimeChip(string tip, Brush fg, Action onClick, Action onRightClick, out TextBlock lbl)
        {
            lbl = App.Text("0:00.00", 13.5, fg);
            lbl.FontFamily = new FontFamily("Consolas, Segoe UI");
            var b = new Border
            {
                Background = Brushes.Transparent, CornerRadius = new CornerRadius(6),
                Padding = new Thickness(6, 3, 6, 3), Child = lbl,
                Cursor = Cursors.Hand, ToolTip = tip, VerticalAlignment = VerticalAlignment.Center
            };
            bool downL = false, downR = false;
            b.MouseEnter += delegate { b.Background = App.Panel; };
            b.MouseLeave += delegate { downL = false; downR = false; b.Background = Brushes.Transparent; };
            b.MouseLeftButtonDown += (s, e) => { downL = true; b.Background = App.PanelHover; e.Handled = true; };
            b.MouseLeftButtonUp += (s, e) =>
            {
                bool fire = downL; downL = false;
                b.Background = b.IsMouseOver ? App.Panel : Brushes.Transparent;
                e.Handled = true;
                if (fire && onClick != null) onClick();
            };
            if (onRightClick != null)
            {
                b.MouseRightButtonDown += (s, e) => { downR = true; e.Handled = true; };
                b.MouseRightButtonUp += (s, e) => { bool fire = downR; downR = false; e.Handled = true; if (fire) onRightClick(); };
            }
            return b;
        }

        TextBlock MakeActionLink(string label, Action onClick)
        {
            var t = App.Text(label, 12, App.Accent);
            t.Cursor = Cursors.Hand; t.FontWeight = FontWeights.SemiBold;
            bool down = false;
            t.MouseEnter += delegate { t.TextDecorations = TextDecorations.Underline; };
            t.MouseLeave += delegate { down = false; t.TextDecorations = null; };
            t.MouseLeftButtonDown += (s, e) => { down = true; e.Handled = true; };
            t.MouseLeftButtonUp += (s, e) => { bool fire = down; down = false; e.Handled = true; if (fire && onClick != null) onClick(); };
            return t;
        }

        static FrameworkElement MakeKeyRow(string key, string desc)
        {
            var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var kt = App.Text(key, 10.8, App.Accent);
            kt.FontFamily = new FontFamily("Consolas, Segoe UI"); kt.FontWeight = FontWeights.SemiBold;
            var cap = new Border
            {
                Background = App.Panel, BorderBrush = App.Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 1.5, 6, 1.5),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Child = kt
            };
            var d = App.Text(desc, 11.5, Brushes.White);
            Grid.SetColumn(d, 1);
            g.Children.Add(cap);
            g.Children.Add(d);
            return g;
        }

        Border BuildHelpOverlay()
        {
            var card = new Border { Background = App.Surface, BorderBrush = App.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(20, 14, 20, 12), MaxWidth = 620, Margin = new Thickness(16, 10, 16, 10), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            var sp = new StackPanel();
            var hdr = App.Text("Keyboard shortcuts", 15, Brushes.White); hdr.FontWeight = FontWeights.Bold; hdr.Margin = new Thickness(0, 0, 0, 10);
            sp.Children.Add(hdr);

            var cols = new Grid();
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var left = new StackPanel();
            var lh = App.Text("PLAYBACK & TIMELINE", 9.5, App.Muted); lh.FontWeight = FontWeights.Bold; lh.Margin = new Thickness(0, 0, 0, 4);
            left.Children.Add(lh);
            string[,] leftRows = {
                { "Space", "Play / pause selection" },
                { "← / → · , / .", "Nudge 0.1s (Shift 1s) · 1 frame" },
                { "0 – 9 · Tab", "Jump 0%–90% · Next/prev cut point" },
                { "↑ / ↓ · M", "Listening volume · Mute" },
                { "P · Shift+P", "Preview start · last 2s" },
                { "Right-click bar", "Snap handle (or remove split)" },
                { "Wheel / Shift+", "Zoom · Pan timeline" }
            };
            for (int i = 0; i < leftRows.GetLength(0); i++) left.Children.Add(MakeKeyRow(leftRows[i, 0], leftRows[i, 1]));

            var right = new StackPanel();
            var rh = App.Text("TRIMMING & EXPORT", 9.5, App.Muted); rh.FontWeight = FontWeights.Bold; rh.Margin = new Thickness(0, 0, 0, 4);
            right.Children.Add(rh);
            string[,] rightRows = {
                { "I / O · B", "Set start / end · Split at playhead" },
                { "X · K · T · N · D", "Cut · Fast copy · Auto · Norm · Cap" },
                { "C · V · H · G", "Crop · Rotate · Flip · Frame PNG" },
                { "E · F · L", "Options · Fade · Loop" },
                { "PgUp / PgDn", "Prev / next file  (Ctrl+V paste)" },
                { "Ctrl+Z / Y", "Undo / Redo  (R = Reset)" },
                { "Enter / Ctrl+S", "Save  (Ctrl+Shift+C copy img)" }
            };
            for (int i = 0; i < rightRows.GetLength(0); i++) right.Children.Add(MakeKeyRow(rightRows[i, 0], rightRows[i, 1]));

            cols.Children.Add(left);
            Grid.SetColumn(right, 2);
            cols.Children.Add(right);
            sp.Children.Add(cols);

            var hint = App.Text("Click anywhere or press Esc to close", 10.5, App.Muted); hint.Margin = new Thickness(0, 10, 0, 0);
            sp.Children.Add(hint);

            var sv = new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            card.Child = sv;

            var bg = new Border { Background = App.Freeze(new SolidColorBrush(Color.FromArgb(0xCC, 0x00, 0x00, 0x00))), Child = card, Visibility = Visibility.Collapsed };
            bg.MouseLeftButtonUp += (s, e) => { bg.Visibility = Visibility.Collapsed; e.Handled = true; };
            return bg;
        }

        void SetHandleAtPlayhead(bool isStart)
        {
            PushUndo();
            if (isStart)
            {
                tl.Start = Math.Max(0, Math.Min(tl.Pos, tl.End - 0.05));
                tl.ClampSplits();
                ShowHud("Start " + App.Fmt(tl.Start));
            }
            else
            {
                tl.End = Math.Min(tl.Duration, Math.Max(tl.Pos, tl.Start + 0.05));
                tl.ClampSplits();
                ShowHud("End " + App.Fmt(tl.End));
            }
            UpdateTimes();
            UpdateOutputPills();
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
            if (cutOutMode) active.Add("Cut out");
            if (tl.Splits.Count > 0) active.Add("Split (" + (tl.Splits.Count + 1) + " clips)");
            if (fastCopy) active.Add("Fast copy");
            if (Math.Abs(clipVol - 1.0) > 0.005) active.Add("Vol " + (clipVol <= 0.005 ? "Mute" : ((int)Math.Round(clipVol * 100)) + "%"));
            if (fadeSec > 0.005) active.Add("Fade " + fadeSec.ToString("0.#", CultureInfo.InvariantCulture) + "s");
            if (outputMode != 0) active.Add(App.GetPillText(outPill));
            if (normalizeAudio) active.Add("Norm");
            if (hasVideo && cropOverlay.HasCrop) active.Add("Crop");
            if (hasVideo && rotateDeg != 0) active.Add(rotateDeg + "°");
            if (hasVideo && flipH) active.Add("Flip");
            if (hasVideo && maxMB > 0.1 && outputMode != 1 && outputMode != 3) active.Add("≤" + ((int)maxMB) + " MB");
            if (loop) active.Add("Loop");
            if (speedIdx != 2) active.Add(Speeds[speedIdx].ToString("0.##", CultureInfo.InvariantCulture) + "×");

            string lbl = active.Count > 0 ? "Options (" + active.Count + ")" : "Options";
            App.SetPillActive(optionsPill, optionsOpen || active.Count > 0, lbl);
            optionsPill.ToolTip = active.Count > 0
                ? "Active: " + string.Join(" · ", active.ToArray()) + " (E to toggle)"
                : "Cut out, export volume, fade, speed, format, GIF, normalize, size cap & tools (E)";
        }

        Border MakeCropPresetBtn(string label, double ratio)
        {
            var b = App.Pill(label, () =>
            {
                PushUndo();
                cropOverlay.ApplyAspect(ratio);
                ClearFastIfNeeded();
                UpdateCropUi(); UpdateVideoInfoBadge(); UpdateOutputPills();
                ShowHud("Crop: " + label);
            }, null, "Crop aspect ratio " + label);
            b.Height = 24; b.Padding = new Thickness(8, 0, 8, 0);
            b.Margin = new Thickness(ratio == 0 ? 0 : 4, 0, 0, 0);
            return b;
        }

        void ToggleCropEdit() { if (hasVideo) SetCropEditing(!cropEditing); }

        void SetCropEditing(bool on)
        {
            if (!hasVideo) on = false;
            cropEditing = on;
            if (on) { Pause(); hoverThumbCard.Visibility = Visibility.Collapsed; }
            cropOverlay.SetEditing(on);
            cropBar.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            hudBadge.Margin = new Thickness(0, 0, 0, on ? 54 : 10);
            stage.Cursor = on ? Cursors.Arrow : Cursors.Hand;
            if (on) AnimateOpacity(topRight, 1.0, 100);
            UpdateCropUi();
        }

        void ResetCropAction()
        {
            if (!hasVideo) return;
            if (cropOverlay.HasCrop || cropOverlay.AspectLock > 0) PushUndo();
            cropOverlay.ResetCrop();
            UpdateCropUi(); UpdateVideoInfoBadge(); UpdateResetVisibility(); UpdateOptionsPill();
            ShowHud("Crop reset");
        }

        void UpdateCropUi()
        {
            bool active = cropEditing || cropOverlay.HasCrop;
            string lbl = "Crop";
            if (cropOverlay.HasCrop && !cropEditing)
            {
                if (Math.Abs(cropOverlay.AspectLock - 16.0 / 9.0) < 0.02) lbl = "16:9";
                else if (Math.Abs(cropOverlay.AspectLock - 9.0 / 16.0) < 0.02) lbl = "9:16";
                else if (Math.Abs(cropOverlay.AspectLock - 1.0) < 0.02) lbl = "1:1";
                else if (Math.Abs(cropOverlay.AspectLock - 0.8) < 0.02) lbl = "4:5";
            }
            App.SetPillActive(cropMini, active, lbl);
            if (!active) cropMini.Background = App.BadgeBg;
            App.SetPillActive(cropFreeBtn, cropOverlay.AspectLock <= 0.001, null);
            App.SetPillActive(crop169Btn, Math.Abs(cropOverlay.AspectLock - 16.0 / 9.0) < 0.02, null);
            App.SetPillActive(crop916Btn, Math.Abs(cropOverlay.AspectLock - 9.0 / 16.0) < 0.02, null);
            App.SetPillActive(crop11Btn, Math.Abs(cropOverlay.AspectLock - 1.0) < 0.02, null);
            App.SetPillActive(crop45Btn, Math.Abs(cropOverlay.AspectLock - 0.8) < 0.02, null);
        }

        void UpdateVideoInfoBadge()
        {
            if (!hasVideo || me.NaturalVideoWidth <= 0) return;
            string ext = Path.GetExtension(src).TrimStart('.').ToUpperInvariant();
            bool swap = (rotateDeg == 90 || rotateDeg == 270);
            int vw = swap ? me.NaturalVideoHeight : me.NaturalVideoWidth;
            int vh = swap ? me.NaturalVideoWidth : me.NaturalVideoHeight;
            cropOverlay.VideoW = vw; cropOverlay.VideoH = vh;
            if (cropOverlay.HasCrop)
            {
                int cw, ch; cropOverlay.GetOutputPixels(out cw, out ch);
                infoBadge.Text = string.Format("{0} · {1}×{2} (crop) · {3}", ext, cw, ch, App.FmtBytes(fileBytes));
            }
            else
                infoBadge.Text = string.Format("{0} · {1}×{2} · {3}", ext, vw, vh, App.FmtBytes(fileBytes));
        }

        void OnTimelineHover(bool visible, double t, double cx)
        {
            if (!visible || !hasVideo || tl.Filmstrip == null || cropEditing || tl.Duration <= 0.1)
            {
                if (hoverThumbCard.Visibility != Visibility.Collapsed) hoverThumbCard.Visibility = Visibility.Collapsed;
                return;
            }
            if (hoverThumbBrush.ImageSource != tl.Filmstrip) hoverThumbBrush.ImageSource = tl.Filmstrip;
            int count = Filmstrip.TileCount;
            int idx = (int)App.Clamp(Math.Floor((t / tl.Duration) * count), 0, count - 1);
            hoverThumbBrush.Viewbox = new Rect((double)idx / count, 0, 1.0 / count, 1.0);
            hoverThumbTime.Text = App.Fmt(t);
            double maxW = Math.Max(10, stage.ActualWidth - 168);
            hoverThumbXform.X = App.Clamp(cx - 78, 10, maxW);
            if (hoverThumbCard.Visibility != Visibility.Visible) hoverThumbCard.Visibility = Visibility.Visible;
        }

        void UpdateQueueUi()
        {
            if (sessionQueue != null && sessionQueue.Count > 1 && queueIdx >= 0)
            {
                queueLbl.Text = (queueIdx + 1) + " / " + sessionQueue.Count;
                queuePill.Visibility = Visibility.Visible;
            }
            else queuePill.Visibility = Visibility.Collapsed;
        }

        void LoadBatch(List<string> files)
        {
            if (files == null || files.Count == 0) return;
            if (busy) { ShowHud("Saving… wait or press Esc to cancel"); return; }
            if (files.Count > 1)
            {
                sessionQueue = new List<string>(files);
                queueIdx = 0;
                LoadFile(files[0]);
                ShowHud("Queued " + files.Count + " files  ·  PgUp / PgDn to switch");
            }
            else
            {
                sessionQueue = null; queueIdx = -1;
                LoadFile(files[0]);
            }
        }

        void LoadFile(string file)
        {
            if (busy) { ShowHud("Saving… wait or press Esc to cancel"); return; }
            CancelWaveform();
            CancelFilmstrip();
            CancelInlineEdit();
            Pause();
            me.Close();
            me.ScrubbingEnabled = false;

            src = Path.GetFullPath(file);
            Prefs.AddRecent(src);
            Prefs.LastDirectory = Path.GetDirectoryName(src);
            canPreview = false; hasVideo = false; lastSaved = null; lastSavedFiles.Clear(); lastTickPos = -1; currentFadeMul = 1.0;
            hoverThumbCard.Visibility = Visibility.Collapsed; hoverThumbBrush.ImageSource = null;
            cropEditing = false; cropOverlay.SetEditing(false); cropOverlay.ResetCrop(); cropBar.Visibility = Visibility.Collapsed;
            video.Visibility = Visibility.Hidden; video.Background = null; video.LayoutTransform = Transform.Identity;
            cropMini.Visibility = Visibility.Collapsed;
            rotateMini.Visibility = Visibility.Collapsed;
            flipMini.Visibility = Visibility.Collapsed;
            frameMini.Visibility = Visibility.Collapsed;
            stage.Background = App.StageBg; stageBorder.Background = App.StageBg;
            stage.Cursor = Cursors.Hand;
            clipVol = 1.0; fadeSec = 0.0; outputMode = 0; normalizeAudio = false; cutOutMode = false; rotateDeg = 0; flipH = false; fastCopy = false; maxMB = 0.0; speedIdx = 2;
            undo.Clear(); redo.Clear();
            clipVolSlider.SetValue(1.0);
            tl.Peaks = null;
            tl.Filmstrip = null;
            tl.Height = 84;
            tl.ExportGain = 1.0;
            tl.FadeSec = 0.0;
            tl.CutOut = false;
            tl.ClearSplits();
            tl.ResetZoom();
            UpdateClipVolUi();
            UpdateCropUi();
            UpdateOutputPills();
            UpdateUndoButtons();
            UpdateQueueUi();
            SetSpeed(2, false);
            audioViz.Reset();
            App.SetPillEnabled(autoTrimPill, false);

            Title = Path.GetFileName(src) + " - EasyCutter";
            string ext = Path.GetExtension(src).TrimStart('.').ToUpperInvariant();
            stageBadgeTxt.Text = string.IsNullOrEmpty(ext) ? "MEDIA" : ext;
            stageName.Text = Path.GetFileName(src);
            try { fileBytes = new FileInfo(src).Length; } catch { fileBytes = 0; }
            infoBadge.Text = ext + (fileBytes > 0 ? " · " + App.FmtBytes(fileBytes) : "");
            infoPill.Visibility = Visibility.Collapsed;
            stageSub.Text = "Loading…";
            stagePlayhead.Text = "";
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
                    tl.InvalidateWave();
                    App.SetPillEnabled(autoTrimPill, true);
                    UpdateAudioViz();
                }));
            });
        }

        void CancelWaveform()
        {
            if (waveCts != null) { try { waveCts.Cancel(); waveCts.Dispose(); } catch { } waveCts = null; }
        }

        void StartFilmstripLoad(string file, double dur, int rot, bool flip)
        {
            CancelFilmstrip();
            if (!ffmpegPresent || dur <= 0.1) return;
            filmCts = new CancellationTokenSource();
            var token = filmCts.Token;
            Task.Run(() =>
            {
                var strip = Filmstrip.Extract(file, dur, rot, flip, token);
                if (strip == null || token.IsCancellationRequested) return;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (token.IsCancellationRequested || !string.Equals(src, file, StringComparison.OrdinalIgnoreCase)) return;
                    tl.Filmstrip = strip;
                    tl.Height = 92;
                    tl.InvalidateWave();
                }));
            });
        }

        void CancelFilmstrip()
        {
            if (filmCts != null) { try { filmCts.Cancel(); filmCts.Dispose(); } catch { } filmCts = null; }
        }

        void UpdateAudioViz()
        {
            if (hasVideo) return;
            double gain = clipVol * (playing && fadeSec > 0.005 ? currentFadeMul : 1.0);
            audioViz.Update(tl.Peaks, tl.Pos, tl.Duration, gain, playing);
        }

        void OnOpened(object s, EventArgs e)
        {
            canPreview = true;
            double dur = me.NaturalDuration.HasTimeSpan ? me.NaturalDuration.TimeSpan.TotalSeconds : 0;
            Begin(dur);
            hasVideo = me.HasVideo && me.NaturalVideoWidth > 0;
            double extra = optionsOpen ? DrawerExtraHeight : 0;
            if (hasVideo)
            {
                me.ScrubbingEnabled = true;   // video only: on audio-only files it stops them opening
                ShowVideo();
                stage.Background = Brushes.Black; stageBorder.Background = Brushes.Black;
                video.Visibility = Visibility.Visible;
                stageAudio.Visibility = Visibility.Collapsed;
                me.Position = TimeSpan.Zero;
                me.Pause();
                UpdateVideoInfoBadge();
                infoPill.Visibility = Visibility.Visible;
                cropMini.Visibility = Visibility.Visible;
                rotateMini.Visibility = Visibility.Visible;
                flipMini.Visibility = Visibility.Visible;
                frameMini.Visibility = Visibility.Visible;
                StartFilmstripLoad(src, dur, rotateDeg, flipH);
                if (WindowState == WindowState.Normal)
                {
                    var wa = SystemParameters.WorkArea;
                    double h = Math.Min(wa.Height * 0.85, Math.Max(384, (Width - 32) * me.NaturalVideoHeight / me.NaturalVideoWidth + 212 + extra));
                    Top = App.Clamp(Top - (h - Height) / 2, wa.Top, Math.Max(wa.Top, wa.Bottom - h));
                    Height = h;
                }
            }
            else
            {
                stageSub.Text = App.Fmt(dur) + (fileBytes > 0 ? "  ·  " + App.FmtBytes(fileBytes) : "");
                UpdatePlayheadReadout();
                UpdateAudioViz();
                if (WindowState == WindowState.Normal && Height > AudioBaseHeight + extra + 40)
                {
                    var wa = SystemParameters.WorkArea;
                    double h = AudioBaseHeight + extra;
                    Top = App.Clamp(Top + (Height - h) / 2, wa.Top, Math.Max(wa.Top, wa.Bottom - h));
                    Height = h;
                }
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
                    stageSub.Text = App.Fmt(info.Duration) + "  ·  preview unavailable";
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
            if (loop && canPreview) { SeekTo(cutOutMode ? (tl.Start > 0.05 ? 0 : tl.End) : tl.Start); StartPlayback(); }
            else Pause();
        }

        void Begin(double dur)
        {
            tl.Duration = Math.Max(0.1, dur); tl.Start = 0; tl.End = tl.Duration; tl.Pos = 0;
            tl.ResetZoom();
            UpdateTimes();
            UpdatePlayheadReadout();
        }

        double ComputeFadeEnvelope(double pos)
        {
            if (fadeSec <= 0.005) return 1.0;
            double sp = Speeds[speedIdx];
            double keptTotal, keptPos;
            if (cutOutMode)
            {
                keptTotal = tl.Start + Math.Max(0, tl.Duration - tl.End);
                if (pos >= tl.Start && pos < tl.End) return 0.0;
                keptPos = pos < tl.Start ? pos : tl.Start + (pos - tl.End);
            }
            else
            {
                keptTotal = tl.End - tl.Start;
                if (pos < tl.Start || pos > tl.End) return 0.0;
                keptPos = pos - tl.Start;
            }
            double outTotal = keptTotal / sp;
            double outPos = keptPos / sp;
            if (outTotal <= 0.05) return 1.0;
            double eff = Math.Min(fadeSec, outTotal / 2.0);
            if (outPos < eff) return App.Clamp(outPos / eff, 0, 1);
            if (outPos > outTotal - eff) return App.Clamp((outTotal - outPos) / eff, 0, 1);
            return 1.0;
        }

        void Tick(object s, EventArgs e)
        {
            if (!playing) { timer.Stop(); return; }
            double p = me.Position.TotalSeconds;
            if (cutOutMode)
            {
                // Skip right over the cut-out middle section during live preview!
                if (p >= tl.Start && p < tl.End - 0.03)
                {
                    if (tl.Duration - tl.End > 0.05) { p = tl.End; me.Position = TimeSpan.FromSeconds(p); }
                    else if (loop) { p = 0; me.Position = TimeSpan.Zero; }
                    else { Pause(); p = tl.Start; me.Position = TimeSpan.FromSeconds(p); }
                }
                else if (p >= tl.Duration - 0.02)
                {
                    if (loop) { p = tl.Start > 0.05 ? 0 : tl.End; me.Position = TimeSpan.FromSeconds(p); }
                    else { Pause(); p = tl.Duration; }
                }
            }
            else if (p >= tl.End)
            {
                if (loop) { p = tl.Start; me.Position = TimeSpan.FromSeconds(p); }
                else { Pause(); p = tl.End; me.Position = TimeSpan.FromSeconds(p); }
            }
            // Live audio fade-in / fade-out preview
            if (fadeSec > 0.005)
            {
                double fMul = ComputeFadeEnvelope(p);
                if (Math.Abs(fMul - currentFadeMul) > 0.015)
                {
                    currentFadeMul = fMul;
                    ApplyAudioVolume();
                }
            }
            if (Math.Abs(p - lastTickPos) < 0.005) return;
            lastTickPos = p;
            tl.Pos = p;
            tl.EnsureVisible(p);
            tl.InvalidateVisual();
            UpdatePlayheadReadout();
            UpdateAudioViz();
        }

        void UpdatePlayheadReadout()
        {
            if (!hasVideo && canPreview)
                stagePlayhead.Text = "·  " + App.Fmt(tl.Pos);
            else
                stagePlayhead.Text = "";
        }

        void OnTimelineSeek(double t)
        {
            tl.Pos = App.Clamp(t, 0, tl.Duration);
            lastTickPos = tl.Pos;
            if (canPreview)
            {
                long now = Environment.TickCount;
                // Throttle heavy video decoder seeks during continuous drag (~25Hz); audio seeks immediately
                if (!hasVideo || unchecked(now - lastScrubMs) >= 40)
                {
                    lastScrubMs = now;
                    me.Position = TimeSpan.FromSeconds(tl.Pos);
                }
            }
            if (fadeSec > 0.005) { currentFadeMul = playing ? ComputeFadeEnvelope(tl.Pos) : 1.0; ApplyAudioVolume(); }
            tl.InvalidateVisual();
            UpdatePlayheadReadout();
            UpdateAudioViz();
        }

        void FlushScrubSeek()
        {
            if (canPreview && hasVideo) me.Position = TimeSpan.FromSeconds(tl.Pos);
        }

        void SeekTo(double t)
        {
            tl.Pos = App.Clamp(t, 0, tl.Duration);
            lastTickPos = tl.Pos;
            if (canPreview) me.Position = TimeSpan.FromSeconds(tl.Pos);
            if (fadeSec > 0.005) { currentFadeMul = playing ? ComputeFadeEnvelope(tl.Pos) : 1.0; ApplyAudioVolume(); }
            tl.InvalidateVisual();
            UpdatePlayheadReadout();
            UpdateAudioViz();
        }

        void StartPlayback()
        {
            if (cropEditing) SetCropEditing(false);
            currentFadeMul = fadeSec > 0.005 ? ComputeFadeEnvelope(tl.Pos) : 1.0;
            ApplyAudioVolume();
            me.Play();
            me.SpeedRatio = Speeds[speedIdx];
            playing = true;
            playIcon.SetPlaying(true);
            timer.Start();
            UpdateAudioViz();
        }

        void Toggle()
        {
            if (!canPreview) return;
            if (playing) { Pause(); ShowHud("Paused"); return; }
            if (cutOutMode)
            {
                if ((tl.Pos >= tl.Start && tl.Pos < tl.End) || tl.Pos >= tl.Duration - 0.05)
                    SeekTo(tl.Start > 0.05 ? 0 : tl.End);
            }
            else if (tl.Pos < tl.Start || tl.Pos >= tl.End - 0.05) SeekTo(tl.Start);
            StartPlayback();
            ShowHud("Playing");
        }

        void Pause()
        {
            timer.Stop(); me.Pause(); playing = false;
            currentFadeMul = 1.0;
            playIcon.SetPlaying(false);
            UpdateAudioViz();
        }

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
            if (announce) PushUndo();
            speedIdx = idx;
            ClearFastIfNeeded();
            double sp = Speeds[speedIdx];
            if (canPreview) me.SpeedRatio = sp;
            string lbl = sp.ToString("0.##", CultureInfo.InvariantCulture) + "×";
            App.SetPillActive(speedPill, speedIdx != 2, lbl);
            UpdateOutputPills();
            UpdateTimes();
            if (announce) ShowHud("Speed " + lbl + (speedIdx != 2 && !ffmpegPresent ? "  ·  needs ffmpeg.exe to export" : ""));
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
            ClearFastIfNeeded();
            clipVolSlider.SetValue(clipVol);
            UpdateClipVolUi();
            UpdateOutputPills();
            ApplyAudioVolume();
            ShowHud((clipVol <= 0.005 ? "Export vol: Muted" : "Export vol: 100%") + EffectsWarning());
        }

        void ApplyAudioVolume()
        {
            bool stripSound = hasVideo && (outputMode == 2 || outputMode == 3);
            bool effectiveMute = muted || previewVol <= 0.005 || clipVol <= 0.005 || stripSound;
            me.IsMuted = effectiveMute;
            double fadeMul = playing && fadeSec > 0.005 ? currentFadeMul : 1.0;
            me.Volume = effectiveMute ? 0 : Math.Min(1.0, previewVol * clipVol * fadeMul);
            prevVolSlider.SetValue(muted ? 0 : previewVol);
            int lvl = (muted || previewVol <= 0.005) ? 0 : (previewVol < 0.5 ? 1 : 2);
            prevVolIcon.Set(lvl, lvl == 0 ? App.Muted : Brushes.White);
            prevVolSlider.ToolTip = "Listening volume: " + (muted ? "Muted" : ((int)Math.Round(previewVol * 100)) + "%") + " (↑/↓ or scroll)";

            double visualGain = stripSound ? 0.0 : clipVol;
            if (Math.Abs(tl.ExportGain - visualGain) > 0.005)
            {
                tl.ExportGain = visualGain;
                tl.InvalidateVisual();
            }
            UpdateAudioViz();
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
            ClearFastIfNeeded();
            UpdateOutputPills();
            ShowHud((fadeSec > 0 ? "Fade " + fadeSec.ToString("0.#", CultureInfo.InvariantCulture) + "s" : "Fade: Off") + (fadeSec > 0 ? EffectsWarning() : ""));
        }

        void ToggleCutOut()
        {
            PushUndo();
            cutOutMode = !cutOutMode;
            if (cutOutMode && tl.Splits.Count > 0) tl.ClearSplits();
            ClearFastIfNeeded();
            // If user turns on Cut out while full file is selected, create a handy middle range automatically
            if (cutOutMode && tl.Start < 0.02 && Math.Abs(tl.End - tl.Duration) < 0.02 && tl.Duration > 0.4)
            {
                tl.Start = tl.Duration * 0.25;
                tl.End = tl.Duration * 0.75;
            }
            UpdateOutputPills();
            UpdateTimes();
            ShowHud(cutOutMode ? "Cut out middle (removes selection)" + EffectsWarning() : "Keep selection");
        }

        void AddSplitMarker()
        {
            if (broken || tl.Duration < 0.3) return;
            PushUndo();
            if (cutOutMode) cutOutMode = false;
            double placed = tl.AddSplit(tl.Pos);
            if (placed < 0) { ShowHud("Selection is too short to split further"); return; }
            UpdateOutputPills();
            UpdateTimes();
            ShowHud("Split at " + App.Fmt(placed) + "  (" + (tl.Splits.Count + 1) + " clips)");
        }

        void ClearSplitMarkers()
        {
            if (tl.Splits.Count == 0) return;
            PushUndo();
            tl.ClearSplits();
            UpdateOutputPills();
            UpdateTimes();
            ShowHud("Splits cleared");
        }

        void JumpCutPoint(int dir)
        {
            var pts = new List<double>();
            pts.Add(0);
            pts.Add(tl.Start);
            for (int i = 0; i < tl.Splits.Count; i++) pts.Add(tl.Splits[i]);
            pts.Add(tl.End);
            pts.Add(tl.Duration);
            pts.Sort();
            var uniq = new List<double>();
            for (int i = 0; i < pts.Count; i++)
                if (uniq.Count == 0 || pts[i] - uniq[uniq.Count - 1] > 0.03) uniq.Add(pts[i]);
            if (uniq.Count == 0) return;

            double target = uniq[0];
            if (dir > 0)
            {
                bool found = false;
                for (int i = 0; i < uniq.Count; i++)
                    if (uniq[i] > tl.Pos + 0.03) { target = uniq[i]; found = true; break; }
                if (!found) target = uniq[0];
            }
            else
            {
                bool found = false;
                for (int i = uniq.Count - 1; i >= 0; i--)
                    if (uniq[i] < tl.Pos - 0.03) { target = uniq[i]; found = true; break; }
                if (!found) target = uniq[uniq.Count - 1];
            }
            SeekTo(target);
            string tag = Math.Abs(target - tl.Start) < 0.03 ? "Start" : (Math.Abs(target - tl.End) < 0.03 ? "End" : (target < 0.03 ? "0:00" : (Math.Abs(target - tl.Duration) < 0.03 ? "File end" : "Split")));
            ShowHud(tag + "  " + App.Fmt(target));
        }

        bool HasReencodeFilter()
        {
            if (Math.Abs(clipVol - 1.0) > 0.005 || fadeSec > 0.005 || speedIdx != 2 || normalizeAudio || cutOutMode) return true;
            if (hasVideo)
            {
                if (rotateDeg != 0 || flipH || cropOverlay.HasCrop || maxMB > 0.1 || outputMode == 1 || outputMode == 3) return true;
            }
            else if (outputMode != 0) return true;
            return false;
        }

        void ClearFastIfNeeded()
        {
            if (fastCopy && HasReencodeFilter()) fastCopy = false;
        }

        void ToggleFastCopy()
        {
            if (!fastCopy)
            {
                if (HasReencodeFilter())
                {
                    ShowHud("Fast copy needs no filters (press R to reset)");
                    return;
                }
                PushUndo();
                fastCopy = true;
                UpdateOutputPills();
                ShowHud("Fast copy: On (lossless, keyframe snap)" + (ffmpegPresent ? "" : "  ·  needs ffmpeg.exe"));
            }
            else
            {
                PushUndo();
                fastCopy = false;
                UpdateOutputPills();
                ShowHud("Fast copy: Off (frame-exact re-encode)");
            }
        }

        void ApplyVideoTransform()
        {
            if (rotateDeg == 0 && !flipH) { video.LayoutTransform = Transform.Identity; return; }
            var tg = new TransformGroup();
            if (rotateDeg != 0) tg.Children.Add(new RotateTransform(rotateDeg));
            if (flipH) tg.Children.Add(new ScaleTransform(-1, 1));
            video.LayoutTransform = tg;
        }

        void ToggleFlipH()
        {
            if (!hasVideo) return;
            PushUndo();
            flipH = !flipH;
            ClearFastIfNeeded();
            ApplyVideoTransform();
            UpdateOutputPills();
            StartFilmstripLoad(src, tl.Duration, rotateDeg, flipH);
            ShowHud((flipH ? "Flipped horizontally" : "Flip: Off") + (flipH && !ffmpegPresent ? "  ·  needs ffmpeg.exe to export" : ""));
        }

        void CycleRotate() { SetRotate((rotateDeg + 90) % 360, true); }

        void SetRotate(int deg, bool announce)
        {
            if (!hasVideo) return;
            if (announce) PushUndo();
            rotateDeg = ((deg % 360) + 360) % 360;
            ClearFastIfNeeded();
            ApplyVideoTransform();
            if (announce && cropOverlay.HasCrop) cropOverlay.ResetCrop();
            UpdateVideoInfoBadge();
            UpdateCropUi();
            UpdateOutputPills();
            StartFilmstripLoad(src, tl.Duration, rotateDeg, flipH);
            if (announce) ShowHud((rotateDeg == 0 ? "Rotation: 0°" : "Rotate " + rotateDeg + "°") + (rotateDeg != 0 && !ffmpegPresent ? "  ·  needs ffmpeg.exe to export" : ""));
        }

        void OpenSiblingFile(int dir)
        {
            if (busy || string.IsNullOrEmpty(src)) return;
            if (sessionQueue != null && sessionQueue.Count > 1)
            {
                queueIdx = (queueIdx + dir + sessionQueue.Count) % sessionQueue.Count;
                string nextFile = sessionQueue[queueIdx];
                if (File.Exists(nextFile))
                {
                    LoadFile(nextFile);
                    ShowHud((queueIdx + 1) + " / " + sessionQueue.Count + "  ·  " + Path.GetFileName(nextFile));
                }
                return;
            }
            try
            {
                string folder = Path.GetDirectoryName(src);
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
                var allowed = new HashSet<string>(Setup.Exts, StringComparer.OrdinalIgnoreCase);
                var files = new List<string>();
                foreach (string f in Directory.GetFiles(folder))
                    if (allowed.Contains(Path.GetExtension(f))) files.Add(f);
                if (files.Count < 2) { ShowHud("No other media files in folder"); return; }
                files.Sort(StringComparer.OrdinalIgnoreCase);
                int idx = files.FindIndex(f => string.Equals(f, src, StringComparison.OrdinalIgnoreCase));
                int next = idx < 0 ? 0 : (idx + dir + files.Count) % files.Count;
                LoadFile(files[next]);
                ShowHud((next + 1) + " / " + files.Count + "  ·  " + Path.GetFileName(files[next]));
            }
            catch { }
        }

        string EffectsWarning()
        {
            if (ffmpegPresent || (Math.Abs(clipVol - 1.0) <= 0.005 && fadeSec <= 0.005 && !normalizeAudio && !cutOutMode && speedIdx == 2 && !cropOverlay.HasCrop)) return "";
            bool wavOnly = src != null && Path.GetExtension(src).Equals(".wav", StringComparison.OrdinalIgnoreCase) && outputMode == 0 && speedIdx == 2;
            return wavOnly ? "" : "  ·  needs ffmpeg.exe to export";
        }

        void ToggleNormalize()
        {
            PushUndo();
            normalizeAudio = !normalizeAudio;
            ClearFastIfNeeded();
            UpdateOutputPills();
            ShowHud((normalizeAudio ? "Normalize: On" : "Normalize: Off") + (normalizeAudio ? EffectsWarning() : ""));
        }

        void CycleSizeLimit()
        {
            if (!hasVideo) return;
            PushUndo();
            int idx = 0;
            for (int i = 0; i < Limits.Length; i++) if (Math.Abs(Limits[i] - maxMB) < 0.1) { idx = i; break; }
            maxMB = Limits[(idx + 1) % Limits.Length];
            ClearFastIfNeeded();
            UpdateOutputPills();
            UpdateTimes();
            ShowHud(maxMB > 0.1 ? "Fit under " + ((int)maxMB) + " MB (Discord)" + (ffmpegPresent ? "" : "  ·  needs ffmpeg.exe") : "Size limit: Off");
        }

        void AutoTrimSilence()
        {
            if (tl.Peaks == null) { ShowHud("Waveform still loading…"); return; }
            double ns, ne;
            if (!Waveform.FindTrimBounds(tl.Peaks, tl.Duration, out ns, out ne))
            {
                ShowHud("No silence detected");
                return;
            }
            if (Math.Abs(ns - tl.Start) < 0.08 && Math.Abs(ne - tl.End) < 0.08)
            {
                ShowHud("Already trimmed tight");
                return;
            }
            PushUndo();
            tl.Start = ns;
            tl.End = ne;
            if (tl.Pos < tl.Start || tl.Pos > tl.End) SeekTo(tl.Start);
            UpdateTimes();
            ShowHud("Trimmed silence → " + App.Fmt(tl.Start) + " – " + App.Fmt(tl.End));
        }

        System.Windows.Media.Imaging.BitmapSource CaptureStageFrameWpf()
        {
            int w = me.NaturalVideoWidth, h = me.NaturalVideoHeight;
            if (w <= 0 || h <= 0) throw new Exception("Video frame not ready.");
            bool swap = (rotateDeg == 90 || rotateDeg == 270);
            int rw = swap ? h : w, rh = swap ? w : h;
            var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(rw, rh, 96, 96, PixelFormats.Pbgra32);
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                if (rotateDeg != 0 || flipH)
                {
                    var tg = new TransformGroup();
                    tg.Children.Add(new TranslateTransform(-w / 2.0, -h / 2.0));
                    if (rotateDeg != 0) tg.Children.Add(new RotateTransform(rotateDeg));
                    if (flipH) tg.Children.Add(new ScaleTransform(-1, 1));
                    tg.Children.Add(new TranslateTransform(rw / 2.0, rh / 2.0));
                    dc.PushTransform(tg);
                }
                dc.DrawVideo(me, new Rect(0, 0, w, h));
                if (rotateDeg != 0 || flipH) dc.Pop();
            }
            rtb.Render(dv);
            if (cropOverlay.HasCrop)
            {
                int cx = (int)Math.Floor(rw * cropOverlay.CropX);
                int cy = (int)Math.Floor(rh * cropOverlay.CropY);
                int cw = Math.Max(2, Math.Min(rw - cx, (int)Math.Round(rw * cropOverlay.CropW)));
                int ch = Math.Max(2, Math.Min(rh - cy, (int)Math.Round(rh * cropOverlay.CropH)));
                return new System.Windows.Media.Imaging.CroppedBitmap(rtb, new Int32Rect(cx, cy, cw, ch));
            }
            return rtb;
        }

        async void SaveCurrentFrame()
        {
            if (!hasVideo || broken || busy) return;
            double pos = tl.Pos;
            string file = src;
            ShowHud("Saving frame…");
            try
            {
                string outp;
                if (ffmpegPresent)
                {
                    int rot = rotateDeg;
                    bool fh = flipH;
                    var cropOpt = cropOverlay.HasCrop ? new TrimOptions { CropX = cropOverlay.CropX, CropY = cropOverlay.CropY, CropW = cropOverlay.CropW, CropH = cropOverlay.CropH } : null;
                    outp = await Task.Run(() => Trimmer.GrabFrame(file, pos, null, rot, fh, cropOpt));
                }
                else
                {
                    // Pure WPF fallback when ffmpeg.exe is not installed
                    var bmp = CaptureStageFrameWpf();
                    var t = TimeSpan.FromSeconds(Math.Max(0, pos));
                    outp = Trimmer.OutPath(file, ".png", string.Format("frame {0}m{1:00}s", (int)t.TotalMinutes, t.Seconds));
                    var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                    using (var fs = File.Create(outp)) enc.Save(fs);
                }
                lastSavedFiles.Clear();
                lastSavedFiles.Add(outp);
                lastSaved = outp;
                SetStatus(FormatSavedSummary(outp), true);
                ShowHud("Frame saved!");
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message, false);
                ShowHud("Frame save failed");
            }
        }

        void CopyCurrentFrameToClipboard()
        {
            if (!hasVideo || broken) return;
            try
            {
                var bmp = CaptureStageFrameWpf();
                Clipboard.SetImage(bmp);
                ShowHud("Frame image copied — Ctrl+V anywhere!");
            }
            catch (Exception ex) { ShowHud("Copy failed: " + ex.Message); }
        }

        void CopySavedImage()
        {
            if (lastSaved == null || !File.Exists(lastSaved)) return;
            try
            {
                var bi = new System.Windows.Media.Imaging.BitmapImage();
                bi.BeginInit();
                bi.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                bi.UriSource = new Uri(lastSaved);
                bi.EndInit();
                bi.Freeze();
                Clipboard.SetImage(bi);
                ShowHud("Image copied — Ctrl+V anywhere!");
            }
            catch { CopySavedFile(); }
        }

        string FormatSavedSummary(string path)
        {
            string name = Path.GetFileName(path);
            try
            {
                long outBytes = new FileInfo(path).Length;
                if (outBytes <= 0) return "Saved " + name;
                string sz = App.FmtBytes(outBytes);
                bool sameKind = !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase);
                if (sameKind && fileBytes > 0 && outBytes < fileBytes * 0.96)
                {
                    int pct = (int)Math.Round((1.0 - (double)outBytes / fileBytes) * 100.0);
                    if (pct >= 4 && pct <= 99) return "Saved " + name + "  ·  " + sz + " (" + pct + "% smaller)";
                }
                return "Saved " + name + "  ·  " + sz;
            }
            catch { return "Saved " + name; }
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
            int maxModes = hasVideo ? (ffmpegPresent ? 4 : 3) : (1 + AudioConvertTargets().Length);
            outputMode = (outputMode + 1) % maxModes;
            ClearFastIfNeeded();
            UpdateOutputPills();
            ApplyAudioVolume();
            UpdateTimes();
            ShowHud("Output: " + App.GetPillText(outPill));
        }

        void UpdateOutputPills()
        {
            bool fadeOn = fadeSec > 0.005;
            App.SetPillActive(fadePill, fadeOn, fadeOn ? "Fade: " + fadeSec.ToString("0.#", CultureInfo.InvariantCulture) + "s" : "Fade: Off");
            tl.FadeSec = fadeSec;
            tl.InvalidateVisual();

            string outLabel;
            if (hasVideo)
                outLabel = outputMode == 1 ? "Audio only" : (outputMode == 2 ? "Mute video" : (outputMode == 3 ? "→ GIF" : "Original"));
            else
            {
                string[] targets = AudioConvertTargets();
                outLabel = (outputMode >= 1 && outputMode <= targets.Length) ? "→ " + targets[outputMode - 1].TrimStart('.').ToUpperInvariant() : "Original";
            }
            App.SetPillActive(outPill, outputMode != 0, outLabel);
            App.SetPillActive(normPill, normalizeAudio, "Norm");
            App.SetPillActive(cutOutPill, cutOutMode, "Cut out");
            int splitClips = !cutOutMode && tl.Splits.Count > 0 ? tl.Splits.Count + 1 : 0;
            App.SetPillActive(splitPill, splitClips > 0, splitClips > 0 ? "Split (" + splitClips + ")" : "Split");
            App.SetPillActive(fastPill, fastCopy, "Fast");
            tl.CutOut = cutOutMode;
            if (!busy)
            {
                if (splitClips > 0) ((TextBlock)saveBtn.Child).Text = fastCopy ? "Fast save " + splitClips : "Save " + splitClips + " clips";
                else ((TextBlock)saveBtn.Child).Text = fastCopy ? "Fast save" : (cutOutMode ? "Save cut" : "Save trim");
            }
            App.SetPillActive(rotateMini, rotateDeg != 0, rotateDeg == 0 ? "Rot" : rotateDeg + "°");
            if (rotateDeg == 0) rotateMini.Background = App.BadgeBg;
            App.SetPillActive(flipMini, flipH, "Flip");
            if (!flipH) flipMini.Background = App.BadgeBg;
            bool showLimit = hasVideo && outputMode != 1 && outputMode != 3;
            limitPill.Visibility = showLimit ? Visibility.Visible : Visibility.Collapsed;
            bool limitOn = showLimit && maxMB > 0.1;
            App.SetPillActive(limitPill, limitOn, limitOn ? "≤" + ((int)maxMB) + " MB" : "Limit");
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
            double kept = cutOutMode ? Math.Max(0, tl.Duration - sel) : sel;
            double sp = Speeds[speedIdx];
            double outDur = kept / sp;
            durLbl.Text = (cutOutMode ? "Keep " : "") + (outDur >= 60 ? App.Fmt(outDur) : outDur.ToString("0.00", CultureInfo.InvariantCulture) + "s") + (speedIdx != 2 ? " (" + sp.ToString("0.##", CultureInfo.InvariantCulture) + "×)" : "");

            if (hasVideo && outputMode == 3) sizeLbl.Text = "GIF";
            else if (hasVideo && outputMode == 1) sizeLbl.Text = "~" + App.FmtBytes((long)Math.Max(1024, outDur * 24576));
            else if (hasVideo && maxMB > 0.1 && outputMode != 1 && outputMode != 3) sizeLbl.Text = "≤" + ((int)maxMB) + " MB";
            else if (!hasVideo && outputMode > 0)
            {
                string[] targets = AudioConvertTargets();
                string fmt = outputMode <= targets.Length ? targets[outputMode - 1] : "";
                double bps = fmt == ".wav" ? 176400 : 24576;
                sizeLbl.Text = "~" + App.FmtBytes((long)Math.Max(1024, outDur * bps));
            }
            else if (fileBytes > 0 && tl.Duration > 0.1)
            {
                double areaMul = (hasVideo && cropOverlay.HasCrop) ? (cropOverlay.CropW * cropOverlay.CropH) : 1.0;
                long est = (long)Math.Max(1024, fileBytes * (outDur / tl.Duration) * (0.25 + 0.75 * areaMul));
                sizeLbl.Text = "~" + App.FmtBytes(est);
            }
            else sizeLbl.Text = "";

            UpdateResetVisibility();
            tl.InvalidateVisual();
        }

        void UpdateResetVisibility()
        {
            bool modified = tl.Start > 0.01 || Math.Abs(tl.End - tl.Duration) > 0.01 || tl.Splits.Count > 0 || Math.Abs(clipVol - 1.0) > 0.005 || fadeSec > 0.005 || outputMode != 0 || normalizeAudio || cutOutMode || fastCopy || rotateDeg != 0 || flipH || cropOverlay.HasCrop || speedIdx != 2 || maxMB > 0.1;
            resetPill.Visibility = modified ? Visibility.Visible : Visibility.Collapsed;
        }

        void UpdateUndoButtons()
        {
            App.SetPillEnabled(undoPill, undo.Count > 0);
            App.SetPillEnabled(redoPill, redo.Count > 0);
        }

        // ---- In-place inline timestamp editing ----
        void BeginInlineEdit(int target)
        {
            if (editingTime) CancelInlineEdit();
            editTarget = target;
            editingTime = true;
            activeEditChip = target == 1 ? startChip : (target == 2 ? endChip : durChip);
            int idx = timePanel.Children.IndexOf(activeEditChip);
            if (idx >= 0)
            {
                activeEditChip.Visibility = Visibility.Collapsed;
                if (timePanel.Children.Contains(inlineBox)) timePanel.Children.Remove(inlineBox);
                timePanel.Children.Insert(idx, inlineBox);
            }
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
            if (timePanel.Children.Contains(inlineBox)) timePanel.Children.Remove(inlineBox);
            if (activeEditChip != null) { activeEditChip.Visibility = Visibility.Visible; activeEditChip = null; }
            Keyboard.ClearFocus();
        }

        // ---- Undo / Redo ----
        EditState CaptureState()
        {
            return new EditState
            {
                Start = tl.Start, End = tl.End, ClipVol = clipVol, Fade = fadeSec,
                CropX = cropOverlay.CropX, CropY = cropOverlay.CropY, CropW = cropOverlay.CropW, CropH = cropOverlay.CropH,
                OutputMode = outputMode, Normalize = normalizeAudio, CutOut = cutOutMode,
                RotateDeg = rotateDeg, FlipH = flipH, FastCopy = fastCopy, SpeedIdx = speedIdx, MaxMB = maxMB,
                Splits = tl.Splits.Count > 0 ? tl.Splits.ToArray() : null
            };
        }

        void RestoreState(EditState st)
        {
            int prevRot = rotateDeg;
            bool prevFlip = flipH;
            tl.Start = App.Clamp(st.Start, 0, tl.Duration);
            tl.End = App.Clamp(st.End, Math.Min(tl.Duration, tl.Start + 0.05), tl.Duration);
            tl.Splits.Clear();
            if (st.Splits != null) tl.Splits.AddRange(st.Splits);
            tl.ClampSplits();
            clipVol = st.ClipVol;
            fadeSec = st.Fade;
            outputMode = st.OutputMode;
            normalizeAudio = st.Normalize;
            cutOutMode = st.CutOut;
            rotateDeg = st.RotateDeg;
            flipH = st.FlipH;
            fastCopy = st.FastCopy;
            speedIdx = st.SpeedIdx >= 0 && st.SpeedIdx < Speeds.Length ? st.SpeedIdx : 2;
            maxMB = st.MaxMB;
            cropOverlay.CropX = st.CropX; cropOverlay.CropY = st.CropY;
            cropOverlay.CropW = st.CropW > 0.05 ? st.CropW : 1.0;
            cropOverlay.CropH = st.CropH > 0.05 ? st.CropH : 1.0;
            cropOverlay.InvalidateVisual();
            ApplyVideoTransform();
            if (hasVideo && (rotateDeg != prevRot || flipH != prevFlip)) StartFilmstripLoad(src, tl.Duration, rotateDeg, flipH);
            clipVolSlider.SetValue(clipVol);
            if (canPreview) me.SpeedRatio = Speeds[speedIdx];
            App.SetPillActive(speedPill, speedIdx != 2, Speeds[speedIdx].ToString("0.##", CultureInfo.InvariantCulture) + "×");
            UpdateClipVolUi();
            UpdateCropUi();
            UpdateVideoInfoBadge();
            UpdateOutputPills();
            ApplyAudioVolume();
            UpdateTimes();
            UpdateUndoButtons();
        }

        static bool SplitsEqual(double[] a, double[] b)
        {
            int la = a == null ? 0 : a.Length, lb = b == null ? 0 : b.Length;
            if (la != lb) return false;
            for (int i = 0; i < la; i++) if (Math.Abs(a[i] - b[i]) > 0.001) return false;
            return true;
        }

        void PushUndo()
        {
            var cur = CaptureState();
            if (undo.Count > 0)
            {
                var prev = undo[undo.Count - 1];
                if (Math.Abs(prev.Start - cur.Start) < 0.001 && Math.Abs(prev.End - cur.End) < 0.001
                    && Math.Abs(prev.ClipVol - cur.ClipVol) < 0.001 && Math.Abs(prev.Fade - cur.Fade) < 0.001
                    && Math.Abs(prev.CropX - cur.CropX) < 0.001 && Math.Abs(prev.CropY - cur.CropY) < 0.001
                    && Math.Abs(prev.CropW - cur.CropW) < 0.001 && Math.Abs(prev.CropH - cur.CropH) < 0.001
                    && prev.OutputMode == cur.OutputMode && prev.Normalize == cur.Normalize && prev.CutOut == cur.CutOut
                    && prev.RotateDeg == cur.RotateDeg && prev.FlipH == cur.FlipH && prev.FastCopy == cur.FastCopy
                    && prev.SpeedIdx == cur.SpeedIdx && Math.Abs(prev.MaxMB - cur.MaxMB) < 0.01
                    && SplitsEqual(prev.Splits, cur.Splits))
                    return;
            }
            undo.Add(cur);
            if (undo.Count > 50) undo.RemoveAt(0);
            redo.Clear();
            UpdateUndoButtons();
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
            int prevRot = rotateDeg;
            bool prevFlip = flipH;
            tl.Start = 0; tl.End = tl.Duration;
            tl.ClearSplits();
            clipVol = 1.0; fadeSec = 0.0; outputMode = 0; normalizeAudio = false; cutOutMode = false; rotateDeg = 0; flipH = false; fastCopy = false; speedIdx = 2; maxMB = 0.0;
            if (cropEditing) SetCropEditing(false);
            cropOverlay.ResetCrop();
            ApplyVideoTransform();
            if (hasVideo && (prevRot != 0 || prevFlip)) StartFilmstripLoad(src, tl.Duration, 0, false);
            if (canPreview) me.SpeedRatio = 1.0;
            App.SetPillActive(speedPill, false, "1×");
            clipVolSlider.SetValue(1.0);
            UpdateClipVolUi();
            UpdateCropUi();
            UpdateVideoInfoBadge();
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
            hudBadge.BeginAnimation(OpacityProperty, null);
            hudBadge.Opacity = 1.0;
            hudBadge.Visibility = Visibility.Visible;
            hudTimer.Stop();
            hudTimer.Start();
        }

        void DefaultStatus()
        {
            progTrack.Visibility = Visibility.Collapsed;
            statusActions.Visibility = Visibility.Collapsed;
            statusMain.Text = "Space play  ·  Drag handles  ·  Right-click track snaps  ·  E options  ·  ? keys";
            statusMain.Foreground = App.Muted;
            statusMain.Cursor = Cursors.Arrow;
            statusMain.ToolTip = null;
        }

        void SetStatus(string text, bool savedOk)
        {
            statusMain.Text = text;
            statusMain.Foreground = savedOk ? App.Accent : App.Muted;
            bool canDrag = savedOk && lastSaved != null;
            statusActions.Visibility = canDrag ? Visibility.Visible : Visibility.Collapsed;
            bool isPng = canDrag && lastSaved.EndsWith(".png", StringComparison.OrdinalIgnoreCase);
            copyImgLink.Visibility = isPng ? Visibility.Visible : Visibility.Collapsed;
            copyImgSep.Visibility = isPng ? Visibility.Visible : Visibility.Collapsed;
            int nSaved = lastSavedFiles.Count > 1 ? lastSavedFiles.Count : 1;
            copyFileLink.Text = nSaved > 1 ? "Copy " + nSaved + " files" : "Copy file";
            openTrimLink.Text = nSaved > 1 ? "Open part 1" : "Open trim";
            bool canOpenTrim = canDrag && !isPng;
            openTrimSep.Visibility = canOpenTrim ? Visibility.Visible : Visibility.Collapsed;
            openTrimLink.Visibility = canOpenTrim ? Visibility.Visible : Visibility.Collapsed;
            statusMain.Cursor = canDrag ? Cursors.Hand : Cursors.Arrow;
            statusMain.ToolTip = canDrag ? (nSaved > 1 ? "Drag all " + nSaved + " clips into Discord or any folder" : "Drag into Discord or any folder to drop this file") : null;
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
                    case Key.V:
                        var pasted = App.GetClipboardMediaFiles();
                        if (pasted.Count > 0) LoadBatch(pasted);
                        else ShowHud("No file on clipboard");
                        e.Handled = true; return;
                    case Key.C:
                        if (shift && hasVideo) { CopyCurrentFrameToClipboard(); e.Handled = true; }
                        else if (lastSaved != null) { CopySavedFile(); e.Handled = true; }
                        return;
                    case Key.D0: case Key.NumPad0: tl.ResetZoom(); ShowHud("Zoom 1×"); e.Handled = true; return;
                    case Key.OemPlus: case Key.Add: tl.ZoomAt(1.5, tl.ActualWidth / 2); e.Handled = true; return;
                    case Key.OemMinus: case Key.Subtract: tl.ZoomAt(1.0 / 1.5, tl.ActualWidth / 2); e.Handled = true; return;
                    case Key.Left: SeekTo(Math.Max(0, tl.Pos - 0.033)); e.Handled = true; return;
                    case Key.Right: SeekTo(Math.Min(tl.Duration, tl.Pos + 0.033)); e.Handled = true; return;
                }
            }

            bool alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (alt && (key == Key.Left || key == Key.Right))
            {
                OpenSiblingFile(key == Key.Right ? 1 : -1);
                e.Handled = true;
                return;
            }

            if (key >= Key.D0 && key <= Key.D9 && !shift)
            {
                int pct = (key - Key.D0) * 10;
                SeekTo(tl.Duration * (pct / 100.0));
                ShowHud(pct + "%  (" + App.Fmt(tl.Pos) + ")");
                e.Handled = true;
                return;
            }

            double step = shift ? 1.0 : 0.1;
            switch (key)
            {
                case Key.Space: Toggle(); break;
                case Key.I: case Key.OemOpenBrackets: SetHandleAtPlayhead(true); break;
                case Key.O: case Key.OemCloseBrackets: SetHandleAtPlayhead(false); break;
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
                case Key.N: ToggleNormalize(); break;
                case Key.D: CycleSizeLimit(); break;
                case Key.T: AutoTrimSilence(); break;
                case Key.X: ToggleCutOut(); break;
                case Key.B: if (shift) ClearSplitMarkers(); else AddSplitMarker(); break;
                case Key.Tab: JumpCutPoint(shift ? -1 : 1); break;
                case Key.K: ToggleFastCopy(); break;
                case Key.C: ToggleCropEdit(); break;
                case Key.V: CycleRotate(); break;
                case Key.H: ToggleFlipH(); break;
                case Key.G: SaveCurrentFrame(); break;
                case Key.PageUp: OpenSiblingFile(-1); break;
                case Key.PageDown: OpenSiblingFile(1); break;
                case Key.P: PreviewCut(shift); break;
                case Key.R: ResetEdits(); break;
                case Key.Home: SeekTo(shift ? 0 : tl.Start); break;
                case Key.End: SeekTo(shift ? tl.Duration : tl.End); break;
                case Key.Enter:
                    if (cropEditing) SetCropEditing(false);
                    else Save(null);
                    break;
                case Key.Escape:
                    if (cropEditing) SetCropEditing(false);
                    else if (busy) CancelSave();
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
            var d = new OpenFileDialog
            {
                Multiselect = true,
                Filter = "Audio and video|*" + string.Join(";*", Setup.Exts) + "|All files|*.*"
            };
            string initDir = !string.IsNullOrEmpty(src) ? Path.GetDirectoryName(src) : Prefs.LastDirectory;
            if (!string.IsNullOrEmpty(initDir) && Directory.Exists(initDir)) d.InitialDirectory = initDir;
            if (d.ShowDialog(this) == true)
            {
                var files = App.CollectMediaFiles(d.FileNames);
                if (files.Count > 0) LoadBatch(files);
            }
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
                var col = new StringCollection();
                if (lastSavedFiles.Count > 1)
                {
                    for (int i = 0; i < lastSavedFiles.Count; i++)
                        if (File.Exists(lastSavedFiles[i])) col.Add(lastSavedFiles[i]);
                }
                if (col.Count == 0) col.Add(lastSaved);
                Clipboard.SetFileDropList(col);
                ShowHud(col.Count > 1 ? col.Count + " files copied — Ctrl+V anywhere!" : "File copied — Ctrl+V anywhere!");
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
            string tag = ext == ".gif" ? "clip" : (opt.AudioOnly ? "audio" : (opt.NoAudio ? "muted" : (opt.CutOut ? "cut" : "trim")));
            string suggested = Trimmer.OutPath(src, ext, tag);
            var d = new SaveFileDialog
            {
                InitialDirectory = Path.GetDirectoryName(suggested),
                FileName = Path.GetFileName(suggested),
                DefaultExt = ext,
                Filter = "Media file (*" + ext + ")|*" + ext + "|MP4 video (*.mp4)|*.mp4|GIF clip (*.gif)|*.gif|MP3 audio (*.mp3)|*.mp3|WAV audio (*.wav)|*.wav|M4A audio (*.m4a)|*.m4a|All files|*.*"
            };
            if (d.ShowDialog(this) != true) return;
            string chosen = d.FileName;
            if (Path.GetExtension(chosen).Length == 0) chosen += ext;
            Save(chosen);
        }

        TrimOptions BuildTrimOptions(string customOut)
        {
            bool effectiveFast = fastCopy;
            if (effectiveFast && !string.IsNullOrEmpty(customOut) && !Path.GetExtension(customOut).Equals(Path.GetExtension(src), StringComparison.OrdinalIgnoreCase))
                effectiveFast = false;
            var opt = new TrimOptions { Volume = clipVol, Fade = fadeSec, Speed = Speeds[speedIdx], Normalize = normalizeAudio, CutOut = cutOutMode, FastCopy = effectiveFast, CustomOut = customOut };
            if (!cutOutMode && tl.Splits.Count > 0) opt.Splits = new List<double>(tl.Splits);
            if (hasVideo)
            {
                if (outputMode == 1) opt.AudioOnly = true;
                else if (outputMode == 2) opt.NoAudio = true;
                else if (outputMode == 3) opt.Format = ".gif";
                if (rotateDeg != 0 && outputMode != 1) opt.Rotate = rotateDeg;
                if (flipH && outputMode != 1) opt.FlipH = true;
                if (cropOverlay.HasCrop && outputMode != 1)
                {
                    opt.CropX = cropOverlay.CropX; opt.CropY = cropOverlay.CropY;
                    opt.CropW = cropOverlay.CropW; opt.CropH = cropOverlay.CropH;
                }
                if (maxMB > 0.1 && outputMode != 1 && outputMode != 3) opt.MaxMB = maxMB;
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

        string FormatSavedBatchSummary(List<string> paths)
        {
            if (paths == null || paths.Count == 0) return "Saved";
            if (paths.Count == 1) return FormatSavedSummary(paths[0]);
            long total = 0;
            for (int i = 0; i < paths.Count; i++) { try { total += new FileInfo(paths[i]).Length; } catch { } }
            return "Saved " + paths.Count + " clips" + (total > 0 ? "  ·  " + App.FmtBytes(total) + " total" : "");
        }

        async void Save(string customOut)
        {
            if (busy || broken) return;
            if (cropEditing) SetCropEditing(false);
            busy = true; workerCanceled = false; Pause(); lastSaved = null; lastSavedFiles.Clear();
            var label = (TextBlock)saveBtn.Child;
            label.Text = "Cancel";
            progFill.Width = 0;
            progTrack.Visibility = Visibility.Visible;
            App.SetTaskbarProgress(this, 0, true);
            var opt = BuildTrimOptions(customOut);
            int splitTotal = opt.Splits != null && opt.Splits.Count > 0 ? opt.Splits.Count + 1 : 0;
            string activePrefix = splitTotal > 0
                ? "Splitting " + splitTotal + " clips"
                : ((opt.FastCopy ? "Fast copying " : (cutOutMode ? "Cutting " : "Trimming ")) + App.Fmt(tl.Start) + " → " + App.Fmt(tl.End));
            SetStatus(activePrefix + "…", false);
            try
            {
                Action<double> prog = p => Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!busy) return;
                    double c = App.Clamp(p, 0, 1);
                    progFill.Width = Math.Max(0, progTrack.ActualWidth * c);
                    App.SetTaskbarProgress(this, c, true);
                    statusMain.Text = activePrefix + "…  " + ((int)(c * 100)) + "%";
                }));
                Action<string> onPart = partTag => Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!busy) return;
                    activePrefix = "Splitting part " + partTag;
                }));
                var outs = await Worker(tl.Start, tl.End, opt, prog, onPart);
                lastSavedFiles.AddRange(outs);
                lastSaved = outs[0];
                progTrack.Visibility = Visibility.Collapsed;
                SetStatus(FormatSavedBatchSummary(outs), true);
                ShowHud(outs.Count > 1 ? "Saved " + outs.Count + " clips!" : (opt.FastCopy ? "Fast saved!" : "Saved!"));
            }
            catch (Exception ex)
            {
                progTrack.Visibility = Visibility.Collapsed;
                if (workerCanceled) { DefaultStatus(); ShowHud("Cancelled"); }
                else SetStatus(ex.Message, false);
            }
            finally
            {
                App.SetTaskbarProgress(this, 0, false);
            }
            busy = false;
            UpdateOutputPills();
        }

        void OnWindowClosed(object s, EventArgs e)
        {
            if (WindowState == WindowState.Normal && ActualWidth >= MinWidth) Prefs.WindowWidth = ActualWidth;
            // A running save keeps going in its own process and still writes the file.
            CancelWaveform();
            CancelFilmstrip();
            timer.Stop(); hudTimer.Stop();
            me.Close();
        }

        // Saves run in a second copy of this exe: Windows' video transcoder stalls inside a process
        // whose preview player has the same file open.
        Task<List<string>> Worker(double a, double b, TrimOptions opt, Action<double> progress, Action<string> onPart)
        {
            string file = src;
            return Task.Run(() =>
            {
                var inv = CultureInfo.InvariantCulture;
                var sb = new StringBuilder();
                sb.AppendFormat(inv, "--trim \"{0}\" {1:0.###} {2:0.###} --stdin-cancel", file, a, b);
                if (opt.Splits != null && opt.Splits.Count > 0)
                {
                    var sParts = new string[opt.Splits.Count];
                    for (int i = 0; i < opt.Splits.Count; i++) sParts[i] = opt.Splits[i].ToString("0.###", inv);
                    sb.Append(" --split " + string.Join(",", sParts));
                }
                if (Math.Abs(opt.Volume - 1.0) > 0.005) sb.AppendFormat(inv, " --vol {0:0.###}", opt.Volume);
                if (opt.Fade > 0.005) sb.AppendFormat(inv, " --fade {0:0.###}", opt.Fade);
                if (Math.Abs(opt.Speed - 1.0) > 0.005) sb.AppendFormat(inv, " --speed {0:0.###}", opt.Speed);
                if (opt.Normalize) sb.Append(" --normalize");
                if (opt.CutOut) sb.Append(" --cut-out");
                if (opt.Rotate != 0) sb.AppendFormat(inv, " --rotate {0}", opt.Rotate);
                if (opt.FlipH) sb.Append(" --flip-h");
                if (opt.FastCopy) sb.Append(" --fast");
                if (opt.HasCrop) sb.AppendFormat(inv, " --crop {0:0.####},{1:0.####},{2:0.####},{3:0.####}", opt.CropX, opt.CropY, opt.CropW, opt.CropH);
                if (opt.MaxMB > 0.1) sb.AppendFormat(inv, " --max-mb {0:0.##}", opt.MaxMB);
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
                        string line;
                        var paths = new List<string>();
                        while ((line = p.StandardOutput.ReadLine()) != null)
                        {
                            double v;
                            if (line.StartsWith("progress ") && double.TryParse(line.Substring(9), NumberStyles.Float, inv, out v)) progress(v);
                            else if (line.StartsWith("part ") && onPart != null) onPart(line.Substring(5).Trim());
                            else if (line.Length > 0) paths.Add(line);
                        }
                        p.WaitForExit();
                        if (p.ExitCode != 0 || paths.Count == 0) throw new Exception(err.Result.Trim().Length > 0 ? err.Result.Trim() : "Save failed.");
                        return paths;
                    }
                    finally { workerProc = null; }
                }
            });
        }
    }

    // ---------- Shown when the exe is run directly ----------
    class HomeWindow : Window
    {
        readonly Border dropZone;
        readonly StackPanel recentBox;

        public HomeWindow(string installError)
        {
            Title = "EasyCutter";
            Width = 480; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
            Background = App.Bg; FontFamily = new FontFamily("Segoe UI");
            UseLayoutRounding = true;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            App.DarkTitle(this);
            AllowDrop = true;

            var sp = new StackPanel { Margin = new Thickness(24, 22, 24, 20) };

            // Header row: Accent bar + Title + status badges
            var hdr = new DockPanel { LastChildFill = false };
            var brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            brand.Children.Add(new Border { Width = 4, Height = 22, Background = App.Accent, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 1, 10, 0) });
            var title = App.Text("EasyCutter", 21, Brushes.White); title.FontWeight = FontWeights.Bold;
            brand.Children.Add(title);
            var verBadge = MakeBadge("v" + App.Version, App.Muted, App.Panel, App.Line);
            verBadge.Margin = new Thickness(8, 2, 0, 0);
            brand.Children.Add(verBadge);
            DockPanel.SetDock(brand, Dock.Left);
            hdr.Children.Add(brand);

            var badges = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (string.IsNullOrEmpty(installError)) badges.Children.Add(MakeBadge("Trim File ready", App.Accent, App.AccentSubtle, App.AccentDim));
            if (Trimmer.FindFfmpeg() != null)
            {
                var ffB = MakeBadge("ffmpeg", Brushes.White, App.Panel, App.Line);
                ffB.Margin = new Thickness(6, 0, 0, 0);
                badges.Children.Add(ffB);
            }
            DockPanel.SetDock(badges, Dock.Right);
            hdr.Children.Add(badges);
            sp.Children.Add(hdr);

            if (!string.IsNullOrEmpty(installError))
            {
                var err = App.Text("Could not set up the right-click menu: " + installError, 12.5, App.Accent);
                err.TextWrapping = TextWrapping.Wrap; err.Margin = new Thickness(0, 10, 0, 0);
                sp.Children.Add(err);
            }

            // Interactive Drop Zone card with crisp vector trim emblem
            var dzInner = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var dzIconWrap = new Border
            {
                Width = 44, Height = 44, CornerRadius = new CornerRadius(11),
                Background = App.AccentSubtle, BorderBrush = App.AccentDim, BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 11),
                Child = new VectorIcon(Icons.DropMark, 28, App.Accent, 1.7)
            };
            var dzTitle = App.Text("Drop files or a folder here", 15, Brushes.White);
            dzTitle.FontWeight = FontWeights.SemiBold; dzTitle.HorizontalAlignment = HorizontalAlignment.Center;
            var dzSub = App.Text("Click to browse (Ctrl+O)  ·  Paste file (Ctrl+V)  ·  Right-click → Trim File", 11.8, App.Muted);
            dzSub.HorizontalAlignment = HorizontalAlignment.Center; dzSub.Margin = new Thickness(0, 4, 0, 0);
            dzInner.Children.Add(dzIconWrap);
            dzInner.Children.Add(dzTitle);
            dzInner.Children.Add(dzSub);

            dropZone = new Border
            {
                Background = App.Surface, BorderBrush = App.Line, BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(12), Padding = new Thickness(18, 22, 18, 22),
                Margin = new Thickness(0, 18, 0, 0), Child = dzInner, Cursor = Cursors.Hand
            };
            bool dzDown = false;
            dropZone.MouseEnter += delegate { dropZone.Background = App.Panel; dropZone.BorderBrush = App.Accent; };
            dropZone.MouseLeave += delegate { dzDown = false; dropZone.Background = App.Surface; dropZone.BorderBrush = App.Line; };
            dropZone.MouseLeftButtonDown += (s, e) => { dzDown = true; dropZone.Background = App.PanelPress; e.Handled = true; };
            dropZone.MouseLeftButtonUp += (s, e) =>
            {
                bool fire = dzDown; dzDown = false;
                dropZone.Background = dropZone.IsMouseOver ? App.Panel : App.Surface;
                e.Handled = true;
                if (fire) OpenFile();
            };
            sp.Children.Add(dropZone);

            // Recent files
            recentBox = new StackPanel();
            BuildRecent();
            sp.Children.Add(recentBox);

            // Footer: Win11 hint + Uninstall
            var foot = new DockPanel { Margin = new Thickness(0, 16, 0, 0) };
            var un = App.Pill("Uninstall", () =>
            {
                if (MessageBox.Show(this, "Remove EasyCutter and its right-click menu?", "EasyCutter", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                Setup.Uninstall(true);
                Close();
            }, null, "Remove EasyCutter and context menu");
            DockPanel.SetDock(un, Dock.Right);
            foot.Children.Add(un);

            var tip = App.Text("Win 11: Shift + right-click for classic menu", 11.5, App.Muted);
            tip.VerticalAlignment = VerticalAlignment.Center;
            foot.Children.Add(tip);
            sp.Children.Add(foot);

            Content = sp;

            DragEnter += OnDrag;
            DragOver += OnDrag;
            DragLeave += delegate { dropZone.Background = App.Surface; dropZone.BorderBrush = App.Line; };
            Drop += (s, e) =>
            {
                dropZone.Background = App.Surface; dropZone.BorderBrush = App.Line;
                var files = App.CollectMediaFiles(e.Data.GetData(DataFormats.FileDrop) as string[]);
                if (files.Count > 0) OpenBatch(files);
            };
            PreviewKeyDown += (s, e) =>
            {
                bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
                if (e.Key == Key.Escape) { Close(); e.Handled = true; }
                else if (ctrl && e.Key == Key.O) { OpenFile(); e.Handled = true; }
                else if (ctrl && e.Key == Key.V)
                {
                    var pasted = App.GetClipboardMediaFiles();
                    if (pasted.Count > 0) { OpenBatch(pasted); e.Handled = true; }
                }
                else if (e.Key >= Key.D1 && e.Key <= Key.D4 && !ctrl)
                {
                    var rec = Prefs.GetRecent();
                    int idx = e.Key - Key.D1;
                    if (idx >= 0 && idx < rec.Count) { Open(rec[idx]); e.Handled = true; }
                }
            };
        }

        void OnDrag(object s, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
                dropZone.Background = App.AccentSubtle;
                dropZone.BorderBrush = App.Accent;
            }
            else e.Effects = DragDropEffects.None;
            e.Handled = true;
        }

        static Border MakeBadge(string text, Brush fg, Brush bg, Brush border)
        {
            var t = App.Text(text, 10.5, fg);
            t.FontWeight = FontWeights.SemiBold;
            return new Border
            {
                Background = bg, BorderBrush = border, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5), Padding = new Thickness(7, 2, 7, 3),
                VerticalAlignment = VerticalAlignment.Center, Child = t
            };
        }

        void BuildRecent()
        {
            recentBox.Children.Clear();
            var recent = Prefs.GetRecent();
            if (recent.Count == 0) return;

            var hdr = new DockPanel { Margin = new Thickness(0, 18, 0, 7) };
            var clr = App.Text("Clear", 11, App.Muted);
            clr.Cursor = Cursors.Hand;
            clr.MouseEnter += delegate { clr.Foreground = Brushes.White; };
            clr.MouseLeave += delegate { clr.Foreground = App.Muted; };
            clr.MouseLeftButtonUp += delegate { Prefs.ClearRecent(); BuildRecent(); };
            DockPanel.SetDock(clr, Dock.Right);
            hdr.Children.Add(clr);
            var rHdr = App.Text("RECENT", 10, App.Subtle); rHdr.FontWeight = FontWeights.Bold;
            hdr.Children.Add(rHdr);
            recentBox.Children.Add(hdr);

            for (int i = 0; i < Math.Min(4, recent.Count); i++)
            {
                string file = recent[i];
                string ext = Path.GetExtension(file).TrimStart('.').ToUpperInvariant();
                var itemGrid = new Grid();
                itemGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                itemGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                itemGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var chip = MakeBadge(string.IsNullOrEmpty(ext) ? "FILE" : ext, App.Accent, App.AccentSubtle, App.AccentDim);
                chip.Margin = new Thickness(0, 0, 9, 0);
                var fn = App.Text(Path.GetFileName(file), 12.5, Brushes.White);
                string meta = Path.GetFileName(Path.GetDirectoryName(file) ?? "");
                try { meta = App.FmtBytes(new FileInfo(file).Length) + "  ·  " + meta; } catch { }
                var dir = App.Text(meta, 11, App.Muted); dir.Margin = new Thickness(8, 0, 0, 0);
                Grid.SetColumn(fn, 1);
                Grid.SetColumn(dir, 2);
                itemGrid.Children.Add(chip); itemGrid.Children.Add(fn); itemGrid.Children.Add(dir);

                var item = new Border
                {
                    Background = App.Surface, BorderBrush = App.LineSoft, BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 7, 10, 7), Margin = new Thickness(0, 0, 0, 5),
                    Child = itemGrid, Cursor = Cursors.Hand, ToolTip = file + "  (Press " + (i + 1) + " · right-click to remove)"
                };
                bool down = false, downR = false;
                item.MouseEnter += delegate { item.Background = App.Panel; item.BorderBrush = App.Accent; };
                item.MouseLeave += delegate { down = false; downR = false; item.Background = App.Surface; item.BorderBrush = App.LineSoft; };
                item.MouseLeftButtonDown += (s, e) => { down = true; e.Handled = true; };
                item.MouseLeftButtonUp += (s, e) => { bool fire = down; down = false; e.Handled = true; if (fire) Open(file); };
                item.MouseRightButtonDown += (s, e) => { downR = true; e.Handled = true; };
                item.MouseRightButtonUp += (s, e) => { bool fire = downR; downR = false; e.Handled = true; if (fire) { Prefs.RemoveRecent(file); BuildRecent(); } };
                recentBox.Children.Add(item);
            }
        }

        void OpenFile()
        {
            var d = new OpenFileDialog
            {
                Multiselect = true,
                Filter = "Audio and video|*" + string.Join(";*", Setup.Exts) + "|All files|*.*"
            };
            string initDir = Prefs.LastDirectory;
            if (!string.IsNullOrEmpty(initDir) && Directory.Exists(initDir)) d.InitialDirectory = initDir;
            if (d.ShowDialog(this) == true)
            {
                var files = App.CollectMediaFiles(d.FileNames);
                if (files.Count > 0) OpenBatch(files);
            }
        }

        void Open(string file) { OpenBatch(new List<string> { file }); }

        void OpenBatch(List<string> files)
        {
            var w = new EditorWindow(files[0], files.Count > 1 ? files : null);
            Application.Current.MainWindow = w;
            w.Show();
            Close();
        }
    }
}
