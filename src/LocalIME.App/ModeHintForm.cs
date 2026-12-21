using System.Drawing.Drawing2D;

namespace LocalIME.App;

internal sealed class ModeHintForm : Form
{
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 900 };
    private SkinPalette _skin = SkinPalette.Get(0);
    private bool _chinese = true;

    public void SetSkin(int id)
    {
        _skin = SkinPalette.Get(id);
        if (IsHandleCreated) Invalidate();
    }

    public ModeHintForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Color.FromArgb(255, 130, 184);
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Size = new Size(76, 76);
        _timer.Tick += (_, _) => { _timer.Stop(); Hide(); };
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

    public void ShowHint(bool chinese, Point anchor)
    {
        _chinese = chinese;
        var wa = Screen.FromPoint(anchor).WorkingArea;
        int x = anchor.X - 8, y = anchor.Y + 18;
        if (x + Width > wa.Right) x = wa.Right - Width;
        if (x < wa.Left) x = wa.Left;
        if (y + Height > wa.Bottom) y = anchor.Y - Height - 16;
        if (y < wa.Top) y = wa.Top;
        Location = new Point(x, y);
        using (var path = RoundedRect(new Rectangle(0, 0, Width, Height), 22))
        {
            var old = Region;
            Region = new Region(path);
            old?.Dispose();
        }
        if (!Visible) Show();
        Invalidate();
        _timer.Stop();
        _timer.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width, Height);
        Color from = _chinese ? _skin.PillFrom : Color.FromArgb(148, 163, 184);
        Color to = _chinese ? _skin.PillTo : Color.FromArgb(100, 116, 139);
        using (var bg = new LinearGradientBrush(new Rectangle(0, 0, Width + 1, Height + 1), from, to, 35f))
        using (var path = RoundedRect(rect, 22))
        {
            g.FillPath(bg, path);
        }
        using (var pen = new Pen(Color.FromArgb(235, 255, 255, 255), 3f))
        using (var ring = RoundedRect(new Rectangle(2, 2, Width - 5, Height - 5), 20))
        {
            g.DrawPath(pen, ring);
        }
        DrawSparkle(g, 15, 15, 5f, Color.FromArgb(240, 255, 255, 255));
        DrawSparkle(g, Width - 15, Height - 17, 4f, Color.FromArgb(205, 255, 255, 255));

        using var font = new Font("Microsoft YaHei UI", 23f, FontStyle.Bold, GraphicsUnit.Point);
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using var brush = new SolidBrush(Color.White);
        g.DrawString(_chinese ? "中" : "英", font, brush, new RectangleF(0, 0, Width, Height), sf);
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

    protected override void Dispose(bool disposing)
    {
        if (disposing) _timer.Dispose();
        base.Dispose(disposing);
    }
}