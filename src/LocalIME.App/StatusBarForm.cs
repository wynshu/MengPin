using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Reflection;

namespace LocalIME.App;

internal sealed class StatusBarForm : Form
{
    private const int Radius = 21;
    private readonly ImeController _controller;
    private readonly Action _openSettings;
    private readonly Image? _avatar;
    private readonly ToolTip _tip = new();
    private int _skinId;
    private SkinPalette _skin = SkinPalette.Get(0);
    private bool _chinese = true;
    private bool _pressed;
    private bool _moved;
    private Point _downScreen;
    private Point _dragOffset;

    private readonly Font _bigFont = new("Microsoft YaHei UI", 14.5f, FontStyle.Bold, GraphicsUnit.Point);
    private readonly Font _smallFont = new("Microsoft YaHei UI", 8f, FontStyle.Bold, GraphicsUnit.Point);

    public StatusBarForm(ImeController controller, Action openSettings)
    {
        _controller = controller;
        _openSettings = openSettings;
        _avatar = LoadAvatar();

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Color.FromArgb(255, 120, 180);
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Size = new Size(138, 42);
        Cursor = Cursors.Hand;

        var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
        Location = new Point(wa.Right - Width - 14, wa.Bottom - Height - 10);
        _tip.SetToolTip(this, "萌拼输入法：左键点一下切换中/英文，右键打开设置，按住可拖动");
        _tip.InitialDelay = 600;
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

    public void SetSkin(int id)
    {
        _skinId = id;
        _skin = SkinPalette.Get(id);
        UpdateShape();
        if (IsHandleCreated) Invalidate();
    }

    private void UpdateShape()
    {
        if (!IsHandleCreated || Width < 4 || Height < 4) return;
        using var path = SkinShapes.Create(new Rectangle(0, 0, Width, Height), _skinId);
        var old = Region;
        Region = new Region(path);
        old?.Dispose();
    }

    public void SetChinese(bool chinese)
    {
        _chinese = chinese;
        if (IsHandleCreated) Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        Color from = _chinese ? _skin.PillFrom : Color.FromArgb(148, 163, 184);
        Color to = _chinese ? _skin.PillTo : Color.FromArgb(100, 116, 139);
        using (var path = SkinShapes.Create(new Rectangle(0, 0, Width, Height), _skinId))
        using (var bg = new LinearGradientBrush(new Rectangle(0, 0, Width + 1, Height + 1), from, to, 20f))
        {
            g.FillPath(bg, path);
        }
        SkinShapes.DrawDecoration(g, ClientRectangle, _skinId, Color.FromArgb(225, 255, 255, 255));
        using (var pen = new Pen(Color.FromArgb(215, 255, 255, 255), 2f))
        using (var ring = SkinShapes.Create(new Rectangle(1, 1, Width - 3, Height - 3), _skinId))
        {
            g.DrawPath(pen, ring);
        }

        if (_avatar != null)
        {
            var dst = new Rectangle(7, (Height - 28) / 2, 28, 28);
            using var clip = SkinShapes.CreateAvatar(dst, _skinId);
            var saved = g.Save();
            g.SetClip(clip, CombineMode.Intersect);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(_avatar, dst);
            g.Restore(saved);
            using var ring2 = new Pen(Color.FromArgb(240, 255, 255, 255), 1.6f);
            g.DrawPath(ring2, clip);
        }

        string big = _chinese ? "中" : "英";
        var bsize = TextRenderer.MeasureText(big, _bigFont, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, big, _bigFont, new Point(41, (Height - bsize.Height) / 2), Color.White, TextFormatFlags.NoPadding);
        var ssize = TextRenderer.MeasureText("萌拼", _smallFont, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, "萌拼", _smallFont, new Point(41 + bsize.Width + 6, (Height - ssize.Height) / 2 + 1), Color.FromArgb(225, 255, 255, 255), TextFormatFlags.NoPadding);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        _pressed = true;
        _moved = false;
        _downScreen = Cursor.Position;
        _dragOffset = new Point(Cursor.Position.X - Left, Cursor.Position.Y - Top);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_pressed) return;
        var cur = Cursor.Position;
        if (!_moved && Math.Abs(cur.X - _downScreen.X) + Math.Abs(cur.Y - _downScreen.Y) > 4) _moved = true;
        if (_moved)
        {
            var wa = Screen.FromPoint(cur).WorkingArea;
            int x = Math.Clamp(cur.X - _dragOffset.X, wa.Left - Width / 2, wa.Right - Width / 2);
            int y = Math.Clamp(cur.Y - _dragOffset.Y, wa.Top - Height / 2, wa.Bottom - Height / 2);
            Location = new Point(x, y);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Right)
        {
            if (!_moved) _openSettings();
            return;
        }
        if (e.Button != MouseButtons.Left) return;
        bool click = _pressed && !_moved;
        _pressed = false;
        if (click) _controller.ToggleMode();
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

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UpdateShape();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _bigFont.Dispose();
            _smallFont.Dispose();
            _avatar?.Dispose();
            _tip.Dispose();
        }
        base.Dispose(disposing);
    }
}