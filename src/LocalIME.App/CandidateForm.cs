using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Reflection;
using LocalIME.Core;

namespace LocalIME.App;

internal sealed class CandidateForm : Form
{
    private const int PadR = 12;
    private const int AvatarSize = 46;
    private const int ContentX = 66;        // 头像右侧正文起点
    private const int HeaderTop = 9;
    private const int HeaderHeight = 24;
    private const int DividerY = 38;
    private const int RowTop = 42;
    private const int RowHeight = 30;
    private const int CardHeight = 80;
    private const int ItemGap = 2;
    private const int Radius = 16;

    private int _skinId;
    private SkinPalette _skin = SkinPalette.Get(0);
    private bool Dark => _skinId == 4;
    private Color BgFrom => Dark ? Color.FromArgb(27, 20, 48) : _skin.BgFrom;
    private Color BgTo => Dark ? Color.FromArgb(45, 30, 76) : _skin.BgTo;
    private Color BorderPink => Dark ? Color.FromArgb(160, 126, 255) : _skin.Border;
    private Color CompColor => Dark ? Color.FromArgb(245, 239, 255) : _skin.Composition;
    private Color TextColor => Dark ? Color.FromArgb(245, 239, 255) : _skin.Text;
    private Color NumColor => Dark ? Color.FromArgb(199, 166, 255) : _skin.Number;
    private Color HintColor => Dark ? Color.FromArgb(190, 178, 215) : _skin.Hint;
    private Color PageColor => Dark ? Color.FromArgb(216, 201, 244) : _skin.Page;
    private Color HoverBg => Dark ? Color.FromArgb(55, 48, 79, 126) : _skin.Hover;
    private Color SelFrom => _skin.SelectionFrom;
    private Color SelTo => _skin.SelectionTo;
    private Color PillFrom => _skin.PillFrom;
    private Color PillTo => _skin.PillTo;

    public void SetSkin(int id)
    {
        _skinId = id;
        _skin = SkinPalette.Get(id);
        BackColor = BgFrom;
        UpdateShape();
        if (IsHandleCreated) Invalidate();
    }

    private void UpdateShape()
    {
        if (Width < 4 || Height < 4) return;
        using var path = SkinShapes.Create(new Rectangle(0, 0, Width, Height), _skinId);
        var old = Region;
        Region = new Region(path);
        old?.Dispose();
    }

    private readonly Font _pillFont = new("Microsoft YaHei UI", 8.5f, FontStyle.Bold, GraphicsUnit.Point);
    private readonly Font _compFont = new("Microsoft YaHei UI", 12.5f, FontStyle.Bold, GraphicsUnit.Point);
    private readonly Font _candFont = new("Microsoft YaHei UI", 12.5f, FontStyle.Bold, GraphicsUnit.Point);
    private readonly Font _numFont = new("Microsoft YaHei UI", 9.5f, FontStyle.Bold, GraphicsUnit.Point);
    private readonly Font _hintFont = new("Microsoft YaHei UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point);
    private readonly Font _pageFont = new("Microsoft YaHei UI", 8.5f, FontStyle.Bold, GraphicsUnit.Point);
    private readonly Image? _avatar;

    private string _buffer = "";
    private List<Candidate> _cands = new();
    private int _page;
    private int _selected = -1;
    private int _hoverAbs = -1;
    private bool _assoc;
    private bool _userPositioned;
    private bool _dragging;
    private bool _dragMoved;
    private Point _downScreen;
    private Point _dragOffset;
    private readonly List<(Rectangle Rect, int AbsIndex)> _hits = new();
    private IReadOnlyList<(int Start, int Length)> _syllables = Array.Empty<(int, int)>();
    private int _focusSyllable = -1;
    private int _hoverSyllable = -1;
    private readonly List<(Rectangle Rect, int Index)> _headerHits = new();

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int PageSize { get; set; } = PinyinEngine.MinPageSize;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Traditional { get; set; }

    private string Display(Candidate c) => Traditional ? TradConverter.Convert(c.Text) : c.Text;

    public event Action<int>? CandidateClicked;
    public event Action<int>? SyllableClicked;

    public CandidateForm()
    {
        _avatar = LoadAvatar();
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = BgFrom;
        Cursor = Cursors.SizeAll;
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000000 /* WS_EX_NOACTIVATE */ | 0x00000080 /* WS_EX_TOOLWINDOW */ | 0x00000008 /* WS_EX_TOPMOST */;
            cp.ClassStyle |= 0x00020000 /* CS_DROPSHADOW */;
            return cp;
        }
    }

    private static Image? LoadAvatar()
    {
        try
        {
            var asm = Assembly.GetExecutingAssembly();
            using var stream = asm.GetManifestResourceStream("avatar.png");
            if (stream == null) return null;
            using var tmp = new Bitmap(stream);
            return new Bitmap(tmp);
        }
        catch
        {
            return null;
        }
    }

    public void ShowView(string buffer, IReadOnlyList<Candidate> cands, int page, int selectedIndex, Point anchor, bool assoc = false,
                         IReadOnlyList<(int Start, int Length)>? syllables = null, int focusSyllable = -1)
    {
        _buffer = buffer;
        _cands = cands as List<Candidate> ?? new List<Candidate>(cands);
        _page = page;
        _selected = selectedIndex;
        _assoc = assoc;
        _hoverAbs = -1;
        _syllables = syllables ?? Array.Empty<(int, int)>();
        _focusSyllable = focusSyllable;
        _hoverSyllable = -1;
        RecalcSize();
        PlaceNear(anchor);
        if (Log.Enabled) Log.Write($"ShowView buf={buffer} n={_cands.Count} page={_page} assoc={assoc} size={Size.Width}x{Size.Height} loc={Location.X},{Location.Y}");
        if (!Visible) Show();
        Invalidate();
    }

    public void HideView()
    {
        if (Visible) Hide();
        _hits.Clear();
        _headerHits.Clear();
        _hoverSyllable = -1;
        _userPositioned = false;
    }

    public bool ContainsScreenPoint(Point screenPoint) => Visible && Bounds.Contains(screenPoint);

    private static Size Measure(string text, Font font) =>
        TextRenderer.MeasureText(text, font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);

    private int ItemWidth(Candidate c, int number)
    {
        int nw = Measure(number.ToString(), _numFont).Width;
        int ww = Measure(Display(c), _candFont).Width;
        return 10 + nw + 4 + ww + 10;
    }

    private void RecalcSize()
    {
        int start = _page * PageSize;
        int count = Math.Min(PageSize, Math.Max(0, _cands.Count - start));
        int rowW;
        if (count == 0)
        {
            rowW = Measure("无候选 · Enter 输出原文 · Esc 取消", _hintFont).Width;
        }
        else
        {
            rowW = 0;
            for (int i = 0; i < count; i++)
            {
                if (i > 0) rowW += ItemGap;
                rowW += ItemWidth(_cands[start + i], i + 1);
            }
            if (_cands.Count > PageSize)
            {
                rowW += 10 + Measure("9/9", _pageFont).Width;
            }
        }
        int headerW = Measure(_buffer.Length > 0 ? _buffer : " ", _compFont).Width + 14;
        int contentW = Math.Max(Math.Max(headerW, rowW), 140);
        int width = ContentX + contentW + PadR;
        Size = new Size(width, CardHeight);

        UpdateShape();
    }

    public void PlaceNear(Point anchor)
    {
        if (_userPositioned && Visible)
        {
            var currentArea = Screen.FromPoint(Location).WorkingArea;
            int keptX = Math.Clamp(Location.X, currentArea.Left, Math.Max(currentArea.Left, currentArea.Right - Width));
            int keptY = Math.Clamp(Location.Y, currentArea.Top, Math.Max(currentArea.Top, currentArea.Bottom - Height));
            Location = new Point(keptX, keptY);
            return;
        }
        var wa = Screen.FromPoint(anchor).WorkingArea;
        int x = anchor.X - 6;
        int y = anchor.Y + 12;
        if (y + Height > wa.Bottom) y = anchor.Y - Height - 14;
        if (x + Width > wa.Right) x = wa.Right - Width;
        if (x < wa.Left) x = wa.Left;
        if (y < wa.Top) y = wa.Top;
        Location = new Point(x, y);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var bounds = new Rectangle(0, 0, Width, Height);
        using (var shape = SkinShapes.Create(bounds, _skinId))
        using (var bg = new LinearGradientBrush(bounds, BgFrom, BgTo, 20f)) g.FillPath(bg, shape);

        SkinShapes.DrawDecoration(g, bounds, _skinId, BorderPink);

        using (var pen = new Pen(BorderPink, Dark ? 1.6f : 2f))
        using (var borderPath = SkinShapes.Create(new Rectangle(1, 1, Width - 3, Height - 3), _skinId))
        {
            g.DrawPath(pen, borderPath);
        }

        if (_avatar != null)
        {
            var dst = new Rectangle(10, 5, AvatarSize, AvatarSize);
            using var clip = SkinShapes.CreateAvatar(dst, _skinId);
            var saved = g.Save();
            g.SetClip(clip, CombineMode.Intersect);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(_avatar, dst);
            g.Restore(saved);
            using var ring = new Pen(BorderPink, 2f);
            g.DrawPath(ring, clip);
        }

        string pillText = _assoc ? "联想" : "萌拼";
        var pillRect = new Rectangle(10, 56, AvatarSize, 17);
        using (var pill = new LinearGradientBrush(new Rectangle(pillRect.X, pillRect.Y, pillRect.Width + 1, pillRect.Height + 1), PillFrom, PillTo, 0f))
        using (var pp = SkinShapes.Create(pillRect, _skinId))
        {
            g.FillPath(pill, pp);
        }
        var psize = Measure(pillText, _pillFont);
        TextRenderer.DrawText(g, pillText, _pillFont, new Point(pillRect.X + (pillRect.Width - psize.Width) / 2, pillRect.Y + (pillRect.Height - psize.Height) / 2), Color.White, TextFormatFlags.NoPadding);

        int textX = ContentX;
        var csize = Measure(_buffer, _compFont);
        _headerHits.Clear();
        for (int i = 0; i < _syllables.Count; i++)
        {
            var (st, len) = _syllables[i];
            if (st < 0 || len <= 0 || st + len > _buffer.Length) continue;
            int preW = st == 0 ? 0 : Measure(_buffer[..st], _compFont).Width;
            int segW = Measure(_buffer.Substring(st, len), _compFont).Width;
            var hr = new Rectangle(textX + preW - 3, HeaderTop + 1, segW + 6, HeaderHeight - 2);
            _headerHits.Add((hr, i));
            bool focused = i == _focusSyllable;
            bool hovered = i == _hoverSyllable;
            if (focused || hovered)
            {
                using var pill = RoundedRect(hr, 7);
                using var hb = new SolidBrush(focused ? Color.FromArgb(95, SelFrom) : Color.FromArgb(55, SelTo));
                g.FillPath(hb, pill);
            }
        }
        TextRenderer.DrawText(g, _buffer, _compFont, new Point(textX, HeaderTop + (HeaderHeight - csize.Height) / 2), CompColor, TextFormatFlags.NoPadding);
        if (_focusSyllable >= 0 && _focusSyllable < _headerHits.Count)
        {
            var fr = _headerHits[_focusSyllable].Rect;
            using var up = new Pen(SelTo, 2f);
            g.DrawLine(up, fr.Left + 4, fr.Bottom + 2, fr.Right - 4, fr.Bottom + 2);
        }
        SkinShapes.DrawSparkle(g, Math.Min(textX + csize.Width + 9, Width - 18), HeaderTop + 8, 4f, Color.FromArgb(205, PillFrom));

        int lineW = Width - ContentX - PadR - 6;
        if (lineW > 30)
        {
            var lineRect = new Rectangle(ContentX, DividerY, lineW, 1);
            using var lb = new LinearGradientBrush(new Rectangle(lineRect.X, lineRect.Y, Math.Max(1, lineRect.Width), 2), Color.FromArgb(120, BorderPink), Color.FromArgb(0, BorderPink), 0f);
            g.FillRectangle(lb, lineRect);
        }

        int start = _page * PageSize;
        int count = Math.Min(PageSize, Math.Max(0, _cands.Count - start));
        _hits.Clear();

        if (count == 0)
        {
            const string hint = "无候选 · Enter 输出原文 · Esc 取消";
            var hs = Measure(hint, _hintFont);
            TextRenderer.DrawText(g, hint, _hintFont, new Point(ContentX, RowTop + (RowHeight - hs.Height) / 2), HintColor, TextFormatFlags.NoPadding);
            return;
        }

        int x = ContentX;
        for (int i = 0; i < count; i++)
        {
            int abs = start + i;
            var c = _cands[abs];
            int itemW = ItemWidth(c, i + 1);
            var rect = new Rectangle(x, RowTop, itemW, RowHeight);
            bool selected = abs == _selected;
            bool hovered = abs == _hoverAbs;

            if (selected)
            {
                using var brush = new LinearGradientBrush(new Rectangle(rect.X, rect.Y, rect.Width + 1, rect.Height + 1), SelFrom, SelTo, 0f);
                using var path = SkinShapes.Create(rect, _skinId);
                g.FillPath(brush, path);
            }
            else if (hovered)
            {
                using var path = SkinShapes.Create(rect, _skinId);
                using var brush = new SolidBrush(HoverBg);
                g.FillPath(brush, path);
            }

            var numSize = Measure((i + 1).ToString(), _numFont);
            string word = Display(c);
            var wordSize = Measure(word, _candFont);
            int numX = x + 10;
            int numY = RowTop + (RowHeight - numSize.Height) / 2;
            int wordX = numX + numSize.Width + 4;
            int wordY = RowTop + (RowHeight - wordSize.Height) / 2;
            TextRenderer.DrawText(g, (i + 1).ToString(), _numFont, new Point(numX, numY), selected ? Color.White : NumColor, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, word, _candFont, new Point(wordX, wordY), selected ? Color.White : TextColor, TextFormatFlags.NoPadding);

            _hits.Add((rect, abs));
            x += itemW + ItemGap;
        }

        if (_cands.Count > PageSize)
        {
            int pageCount = (_cands.Count + PageSize - 1) / PageSize;
            string pg = $"{_page + 1}/{pageCount}";
            var ps = Measure(pg, _pageFont);
            TextRenderer.DrawText(g, pg, _pageFont, new Point(Width - PadR - ps.Width, RowTop + (RowHeight - ps.Height) / 2), PageColor, TextFormatFlags.NoPadding);
        }
    }

    private static void DrawSparkle(Graphics g, float cx, float cy, float r, Color color)
    {
        float q = r * 0.30f;
        using var path = new GraphicsPath();
        path.AddPolygon(new[]
        {
            new PointF(cx, cy - r), new PointF(cx + q, cy - q), new PointF(cx + r, cy), new PointF(cx + q, cy + q),
            new PointF(cx, cy + r), new PointF(cx - q, cy + q), new PointF(cx - r, cy), new PointF(cx - q, cy - q),
        });
        using var b = new SolidBrush(color);
        g.FillPath(b, path);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging)
        {
            var cur = Cursor.Position;
            if (!_dragMoved && Math.Abs(cur.X - _downScreen.X) + Math.Abs(cur.Y - _downScreen.Y) > 3) _dragMoved = true;
            if (_dragMoved)
            {
                Location = new Point(cur.X - _dragOffset.X, cur.Y - _dragOffset.Y);
                _userPositioned = true;
            }
            return;
        }

        int hit = -1;
        foreach (var (rect, idx) in _hits)
        {
            if (rect.Contains(e.Location))
            {
                hit = idx;
                break;
            }
        }
        int syl = -1;
        foreach (var (rect, idx) in _headerHits)
        {
            if (rect.Contains(e.Location))
            {
                syl = idx;
                break;
            }
        }
        Cursor = hit >= 0 || syl >= 0 ? Cursors.Hand : Cursors.SizeAll;
        bool changed = false;
        if (hit != _hoverAbs)
        {
            _hoverAbs = hit;
            changed = true;
        }
        if (syl != _hoverSyllable)
        {
            _hoverSyllable = syl;
            changed = true;
        }
        if (changed) Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (!_dragging && (_hoverAbs != -1 || _hoverSyllable != -1))
        {
            _hoverAbs = -1;
            _hoverSyllable = -1;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        foreach (var (rect, idx) in _headerHits)
        {
            if (rect.Contains(e.Location))
            {
                SyllableClicked?.Invoke(idx);
                return;
            }
        }
        foreach (var (rect, idx) in _hits)
        {
            if (rect.Contains(e.Location))
            {
                CandidateClicked?.Invoke(idx);
                return;
            }
        }
        _dragging = true;
        _dragMoved = false;
        _downScreen = Cursor.Position;
        _dragOffset = new Point(Cursor.Position.X - Left, Cursor.Position.Y - Top);
        Capture = true;
        Cursor = Cursors.SizeAll;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        _dragging = false;
        _dragMoved = false;
        Capture = false;
    }

    private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        int d = radius * 2;
        if (bounds.Width <= 0 || bounds.Height <= 0) return path;
        if (d > bounds.Width) d = bounds.Width;
        if (d > bounds.Height) d = bounds.Height;
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _pillFont.Dispose();
            _compFont.Dispose();
            _candFont.Dispose();
            _numFont.Dispose();
            _hintFont.Dispose();
            _pageFont.Dispose();
            _avatar?.Dispose();
        }
        base.Dispose(disposing);
    }
}