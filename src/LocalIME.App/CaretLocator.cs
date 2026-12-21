using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace LocalIME.App;

internal static class CaretLocator
{
    private static Point? _lastAnchor;
    private static IntPtr _lastWindow;
    private static Point _clickPoint;
    private static IntPtr _clickWindow;
    private static bool _hasClick;
    private static string _clickKey = "";
    private static double _clickRelX, _clickRelY;
    private static IntPtr _keyHwnd;
    private static string _keyCache = "";
    private static string? _storePath;
    private static Dictionary<string, (double X, double Y)>? _saved;

    public static void RecordClick(Point screenPoint)
    {
        var pt = new NativeMethods.POINT { X = screenPoint.X, Y = screenPoint.Y };
        IntPtr raw = NativeMethods.WindowFromPoint(pt);
        IntPtr h = raw;
        if (h != IntPtr.Zero) h = NativeMethods.GetAncestor(h, NativeMethods.GA_ROOT);
        _clickWindow = h;
        _clickPoint = screenPoint;
        _hasClick = h != IntPtr.Zero;
        _clickKey = "";
        if (Log.Enabled) Log.Write($"RecordClick pt={screenPoint.X},{screenPoint.Y} raw=0x{raw:X} root=0x{h:X}");
        if (!_hasClick) return;
        if (!NativeMethods.GetWindowRect(h, out var rect)) return;
        int w = rect.Right - rect.Left, hh = rect.Bottom - rect.Top;
        if (w <= 0 || hh <= 0) return;
        _clickKey = WindowKey(h);
        _clickRelX = (screenPoint.X - rect.Left) / (double)w;
        _clickRelY = (screenPoint.Y - rect.Top) / (double)hh;
    }

    public static Point GetAnchorPoint()
    {
        IntPtr foreground = NativeMethods.GetForegroundWindow();
        try
        {
            if (TryGetCaretAnchor(foreground, out Point caret))
            {
                if (Log.Enabled) Log.Write($"Anchor caret fg=0x{foreground:X} pt={caret.X},{caret.Y}");
                return Remember(foreground, caret);
            }
        }
        catch { }

        try
        {
            if (TryGetTextCaret(out Point textCaret))
            {
                if (Log.Enabled) Log.Write($"Anchor text fg=0x{foreground:X} pt={textCaret.X},{textCaret.Y}");
                return Remember(foreground, textCaret);
            }
        }
        catch { }

        if (TryGetClickAnchor(foreground, out Point click))
        {
            if (_clickKey.Length > 0) SaveAnchor(_clickKey, _clickRelX, _clickRelY);
            if (Log.Enabled) Log.Write($"Anchor click fg=0x{foreground:X} pt={click.X},{click.Y} clickWin=0x{_clickWindow:X} click=({_clickPoint.X},{_clickPoint.Y}) has={_hasClick}");
            return Remember(foreground, click);
        }

        if (TryGetSavedAnchor(foreground, out Point saved))
        {
            if (Log.Enabled) Log.Write($"Anchor saved fg=0x{foreground:X} pt={saved.X},{saved.Y}");
            return Remember(foreground, saved);
        }

        try
        {
            if (TryGetFocusedControlAnchor(out Point control))
            {
                if (Log.Enabled) Log.Write($"Anchor focus fg=0x{foreground:X} pt={control.X},{control.Y}");
                return Remember(foreground, control);
            }
        }
        catch { }

        if (TryGetChromiumDefault(foreground, out Point guess))
        {
            if (Log.Enabled) Log.Write($"Anchor chromium fg=0x{foreground:X} pt={guess.X},{guess.Y}");
            return Remember(foreground, guess);
        }

        if (foreground != IntPtr.Zero && NativeMethods.GetWindowRect(foreground, out var rect))
        {
            if (_lastWindow == foreground && _lastAnchor is Point last
                && last.X >= rect.Left && last.X <= rect.Right && last.Y >= rect.Top && last.Y <= rect.Bottom)
                return last;
            int y = rect.Top + Math.Min(86, Math.Max(36, (rect.Bottom - rect.Top) / 4));
            if (Log.Enabled) Log.Write($"Anchor fallback fg=0x{foreground:X} clickWin=0x{_clickWindow:X} has={_hasClick}");
            return Remember(foreground, new Point(rect.Left + 18, y));
        }
        if (_lastAnchor.HasValue) return _lastAnchor.Value;
        var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
        return new Point(area.Left + area.Width / 2, area.Top + area.Height / 3);
    }

    private static string WindowKey(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return "";
        if (hwnd == _keyHwnd) return _keyCache;
        string key = "";
        try
        {
            NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
            IntPtr h = pid != 0 ? NativeMethods.OpenProcess(0x1000, false, pid) : IntPtr.Zero;
            if (h != IntPtr.Zero)
            {
                try
                {
                    var sb = new StringBuilder(512);
                    uint size = (uint)sb.Capacity;
                    if (NativeMethods.QueryFullProcessImageNameW(h, 0, sb, ref size))
                        key = Path.GetFileNameWithoutExtension(sb.ToString()).ToLowerInvariant();
                }
                finally
                {
                    NativeMethods.CloseHandle(h);
                }
            }
        }
        catch { }
        _keyHwnd = hwnd;
        _keyCache = key;
        return key;
    }

    private static string? StorePath()
    {
        if (_storePath != null) return _storePath.Length == 0 ? null : _storePath;
        try
        {
            string configDir = AppPaths.FindConfigDir(AppPaths.FindDataDir());
            _storePath = Path.Combine(configDir, "caret_anchor.tsv");
        }
        catch
        {
            _storePath = "";
        }
        return _storePath.Length == 0 ? null : _storePath;
    }

    private static Dictionary<string, (double X, double Y)> Saved()
    {
        if (_saved != null) return _saved;
        _saved = new Dictionary<string, (double, double)>();
        try
        {
            string? path = StorePath();
            if (path != null && File.Exists(path))
            {
                foreach (string line in File.ReadAllLines(path))
                {
                    var parts = line.Split('\t');
                    if (parts.Length < 3 || parts[0].Length == 0) continue;
                    if (double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double x)
                        && double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double y))
                        _saved[parts[0]] = (x, y);
                }
            }
        }
        catch { }
        return _saved;
    }

    private static void SaveAnchor(string key, double rx, double ry)
    {
        try
        {
            var map = Saved();
            if (map.TryGetValue(key, out var old) && Math.Abs(old.X - rx) < 0.01 && Math.Abs(old.Y - ry) < 0.01) return;
            map[key] = (rx, ry);
            string? path = StorePath();
            if (path == null) return;
            var lines = new List<string>(map.Count);
            foreach (var kv in map)
                lines.Add($"{kv.Key}\t{kv.Value.X.ToString("F5", CultureInfo.InvariantCulture)}\t{kv.Value.Y.ToString("F5", CultureInfo.InvariantCulture)}");
            File.WriteAllLines(path, lines);
        }
        catch { }
    }

    // 上次会话里该程序留下的点击位置，重启后仍能大致落在输入框附近
    private static bool TryGetSavedAnchor(IntPtr foreground, out Point point)
    {
        point = default;
        if (foreground == IntPtr.Zero) return false;
        if (!NativeMethods.GetWindowRect(foreground, out var rect)) return false;
        int w = rect.Right - rect.Left, h = rect.Bottom - rect.Top;
        if (w <= 0 || h <= 0) return false;
        string key = WindowKey(foreground);
        if (key.Length == 0 || !Saved().TryGetValue(key, out var rel)) return false;
        if (rel.X < 0 || rel.X > 1 || rel.Y < 0 || rel.Y > 1) return false;
        point = new Point(rect.Left + (int)Math.Round(rel.X * w), rect.Top + (int)Math.Round(rel.Y * h));
        return true;
    }

    // Chromium / Electron 从未点击过时，默认取窗口中部偏下位置，避免落到左上角
    private static bool TryGetChromiumDefault(IntPtr foreground, out Point point)
    {
        point = default;
        if (!IsChromiumWindow(foreground)) return false;
        if (!NativeMethods.GetWindowRect(foreground, out var rect)) return false;
        int w = rect.Right - rect.Left, h = rect.Bottom - rect.Top;
        if (w < 500 || h < 400) return false;
        point = new Point(rect.Left + w / 2 - 140, rect.Bottom - Math.Min(190, Math.Max(90, h / 5)));
        return true;
    }

    private static bool IsChromiumWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        var sb = new StringBuilder(128);
        if (NativeMethods.GetClassNameW(hwnd, sb, sb.Capacity) <= 0) return false;
        string cls = sb.ToString();
        return cls.StartsWith("Chrome_WidgetWin", StringComparison.OrdinalIgnoreCase)
            || cls.StartsWith("Chrome_Window", StringComparison.OrdinalIgnoreCase);
    }

    private static Point Remember(IntPtr window, Point point)
    {
        _lastWindow = window;
        _lastAnchor = point;
        return point;
    }

    // Chromium / Electron 窗口不暴露 UIA 光标时，用该窗口内最近一次鼠标点击位置近似光标
    private static bool TryGetClickAnchor(IntPtr foreground, out Point point)
    {
        point = default;
        if (!_hasClick || _clickWindow == IntPtr.Zero || _clickWindow != foreground) return false;
        if (!NativeMethods.GetWindowRect(foreground, out var rect)) return false;
        if (_clickPoint.X < rect.Left || _clickPoint.X > rect.Right
            || _clickPoint.Y < rect.Top || _clickPoint.Y > rect.Bottom) return false;
        point = new Point(_clickPoint.X + 2, _clickPoint.Y + 2);
        return true;
    }

    private static bool TryGetCaretAnchor(IntPtr foreground, out Point point)
    {
        point = default;
        if (foreground == IntPtr.Zero) return false;
        uint tid = NativeMethods.GetWindowThreadProcessId(foreground, out _);
        var info = new NativeMethods.GUITHREADINFO { cbSize = Marshal.SizeOf<NativeMethods.GUITHREADINFO>() };
        if (!NativeMethods.GetGUIThreadInfo(tid, ref info) || info.hwndCaret == IntPtr.Zero) return false;
        var r = info.rcCaret;
        if (r.Right <= r.Left && r.Bottom <= r.Top) return false;
        var pt = new NativeMethods.POINT { X = r.Left, Y = r.Bottom };
        if (!NativeMethods.ClientToScreen(info.hwndCaret, ref pt)) return false;
        point = new Point(pt.X, pt.Y);
        return true;
    }

    // 通过 UIA TextPattern 取光标位置，适配 Chromium / Electron 这类没有 Win32 光标的输入框
    private static bool TryGetTextCaret(out Point point)
    {
        point = default;
        var element = AutomationElement.FocusedElement;
        if (element == null) return false;
        if (!element.TryGetCurrentPattern(TextPattern.Pattern, out object patternObj) || patternObj is not TextPattern pattern) return false;
        var ranges = pattern.GetSelection();
        if (ranges == null) return false;
        for (int i = ranges.Length - 1; i >= 0; i--)
        {
            if (TryRangeCaret(ranges[i], out point)) return true;
        }
        return false;
    }

    private static bool TryRangeCaret(TextPatternRange range, out Point point)
    {
        point = default;
        bool collapsed = range.CompareEndpoints(TextPatternRangeEndpoint.Start, range, TextPatternRangeEndpoint.End) == 0;
        if (TryRectToPoint(range.GetBoundingRectangles(), caretAfter: !collapsed, out point)) return true;

        // 折叠选区常拿不到矩形：向后扩一个字符，光标在该字符左边缘
        var next = range.Clone();
        if (next.MoveEndpointByUnit(TextPatternRangeEndpoint.End, TextUnit.Character, 1) > 0
            && TryRectToPoint(next.GetBoundingRectangles(), caretAfter: false, out point)) return true;

        // 已在末尾时向前扩一个字符，光标在前一字符右边缘
        var prev = range.Clone();
        if (prev.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, -1) < 0
            && TryRectToPoint(prev.GetBoundingRectangles(), caretAfter: true, out point)) return true;
        return false;
    }

    private static bool TryRectToPoint(System.Windows.Rect[]? rects, bool caretAfter, out Point point)
    {
        point = default;
        if (rects == null || rects.Length == 0) return false;
        // 取最后一个有效片段（光标所在行）
        for (int i = rects.Length - 1; i >= 0; i--)
        {
            var r = rects[i];
            if (r.Height < 4 || double.IsNaN(r.X) || double.IsNaN(r.Y)
                || double.IsInfinity(r.X) || double.IsInfinity(r.Y) || double.IsInfinity(r.Width)) continue;
            double x = caretAfter ? r.X + Math.Max(0, r.Width) : r.X;
            point = new Point((int)Math.Round(x), (int)Math.Round(r.Y + r.Height));
            return true;
        }
        return false;
    }

    private static bool TryGetFocusedControlAnchor(out Point point)
    {
        point = default;
        var element = AutomationElement.FocusedElement;
        if (element == null) return false;
        var rect = element.Current.BoundingRectangle;
        if (rect.Width <= 0 || rect.Height <= 0 || double.IsInfinity(rect.Width) || double.IsInfinity(rect.Height)) return false;
        var type = element.Current.ControlType;
        if (type != ControlType.Edit && type != ControlType.ComboBox && type != ControlType.Document &&
            type != ControlType.Pane && type != ControlType.Custom && type != ControlType.Group) return false;
        if (type == ControlType.Document && rect.Height > 300) return false;
        point = new Point((int)rect.Left + 8, (int)rect.Bottom + 4);
        return true;
    }
}
