using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace LocalIME.App;

internal static class SkinShapes
{
    public static GraphicsPath Create(Rectangle bounds, int skinId)
    {
        if (bounds.Width < 4 || bounds.Height < 4) return new GraphicsPath();
        return skinId switch
        {
            1 => Sakura(bounds),
            2 => Rounded(bounds, Math.Min(bounds.Width, bounds.Height) / 2),
            3 => Chamfer(bounds, Math.Min(16, bounds.Height / 3), true),
            4 => Chamfer(bounds, Math.Min(10, bounds.Height / 4), false),
            5 => Ticket(bounds),
            _ => Rounded(bounds, Math.Min(18, bounds.Height / 3)),
        };
    }

    public static GraphicsPath CreateAvatar(Rectangle r, int id) => id switch
    {
        1 => Rounded(r, 12),
        3 => Chamfer(r, 10, true),
        4 => Chamfer(r, 7, false),
        5 => Rounded(r, 7),
        _ => Ellipse(r),
    };

    private static GraphicsPath Ellipse(Rectangle r)
    {
        var p = new GraphicsPath();
        p.AddEllipse(r);
        return p;
    }

    public static GraphicsPath Rounded(Rectangle r, int radius)
    {
        var p = new GraphicsPath();
        int d = Math.Max(0, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
        if (d == 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    private static GraphicsPath Sakura(Rectangle r)
    {
        var p = new GraphicsPath();
        int a = Math.Min(22, r.Height / 3), b = Math.Min(6, r.Height / 8);
        p.AddArc(r.X, r.Y, a * 2, a * 2, 180, 90);
        p.AddArc(r.Right - b * 2, r.Y, b * 2, b * 2, 270, 90);
        p.AddArc(r.Right - a * 2, r.Bottom - a * 2, a * 2, a * 2, 0, 90);
        p.AddArc(r.X, r.Bottom - b * 2, b * 2, b * 2, 90, 90);
        p.CloseFigure();
        return p;
    }

    private static GraphicsPath Chamfer(Rectangle r, int c, bool leaf)
    {
        c = Math.Max(2, Math.Min(c, Math.Min(r.Width, r.Height) / 2));
        var pts = leaf
            ? new[] { new Point(r.X + c, r.Y), new Point(r.Right, r.Y), new Point(r.Right, r.Bottom - c), new Point(r.Right - c, r.Bottom), new Point(r.X, r.Bottom), new Point(r.X, r.Y + c) }
            : new[] { new Point(r.X + c, r.Y), new Point(r.Right - c, r.Y), new Point(r.Right, r.Y + c), new Point(r.Right, r.Bottom - c), new Point(r.Right - c, r.Bottom), new Point(r.X + c, r.Bottom), new Point(r.X, r.Bottom - c), new Point(r.X, r.Y + c) };
        var p = new GraphicsPath();
        p.AddPolygon(pts);
        p.CloseFigure();
        return p;
    }

    private static GraphicsPath Ticket(Rectangle r)
    {
        int c = Math.Min(8, r.Height / 8), notch = Math.Min(7, r.Height / 9), mid = r.Y + r.Height / 2;
        var pts = new[]
        {
            new Point(r.X + c, r.Y), new Point(r.Right - c, r.Y), new Point(r.Right, r.Y + c),
            new Point(r.Right, mid - notch), new Point(r.Right - notch, mid), new Point(r.Right, mid + notch),
            new Point(r.Right, r.Bottom - c), new Point(r.Right - c, r.Bottom), new Point(r.X + c, r.Bottom),
            new Point(r.X, r.Bottom - c), new Point(r.X, mid + notch), new Point(r.X + notch, mid),
            new Point(r.X, mid - notch), new Point(r.X, r.Y + c),
        };
        var p = new GraphicsPath();
        p.AddPolygon(pts);
        p.CloseFigure();
        return p;
    }

    public static void DrawDecoration(Graphics g, Rectangle r, int id, Color accent)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var soft = new SolidBrush(Color.FromArgb(38, accent));
        using var line = new Pen(Color.FromArgb(105, accent), 1.2f);
        switch (id)
        {
            case 1: // 樱花：花瓣与短枝
                for (int i = 0; i < 5; i++)
                {
                    double a = i * Math.PI * 2 / 5 - Math.PI / 2;
                    g.FillEllipse(soft, r.Right - 30 + (float)Math.Cos(a) * 10 - 5, 17 + (float)Math.Sin(a) * 10 - 8, 10, 16);
                }
                g.DrawArc(line, r.Right - 75, 8, 52, 46, 205, 105);
                break;
            case 2: // 云朵：层叠圆弧
                g.FillEllipse(soft, r.Right - 72, 5, 34, 22);
                g.FillEllipse(soft, r.Right - 50, 1, 43, 29);
                g.FillEllipse(soft, r.Right - 79, 18, 82, 17);
                g.DrawArc(line, r.Right - 83, 31, 70, 25, 5, 170);
                break;
            case 3: // 叶片：叶脉
                var state = g.Save();
                g.TranslateTransform(r.Right - 37, 22);
                g.RotateTransform(-35);
                g.FillEllipse(soft, -17, -8, 34, 16);
                g.DrawLine(line, -14, 0, 14, 0);
                g.DrawLine(line, -2, 0, 5, -6);
                g.Restore(state);
                break;
            case 4: // 霓虹：电路和角标
                g.DrawLines(line, new[] { new Point(r.Right - 85, 13), new Point(r.Right - 55, 13), new Point(r.Right - 43, 25), new Point(r.Right - 18, 25) });
                g.DrawEllipse(line, r.Right - 19, 21, 7, 7);
                g.DrawLine(line, r.Right - 62, r.Bottom - 15, r.Right - 28, r.Bottom - 15);
                break;
            case 5: // 汽水：气泡与票根虚线
                for (int i = 0; i < 4; i++) g.DrawEllipse(line, r.Right - 25 - i * 13, 8 + (i % 2) * 12, 5 + i, 5 + i);
                using (var dash = new Pen(Color.FromArgb(70, accent), 1f) { DashStyle = DashStyle.Dot }) g.DrawLine(dash, r.Right - 72, 10, r.Right - 72, r.Bottom - 10);
                break;
            default: // 动漫：缎带和星星
                g.FillPolygon(soft, new[] { new Point(r.Right - 58, 0), new Point(r.Right, 0), new Point(r.Right, 48), new Point(r.Right - 14, 36) });
                DrawSparkle(g, r.Right - 22, 16, 6, Color.FromArgb(180, accent));
                DrawSparkle(g, r.Right - 47, 52, 4, Color.FromArgb(145, accent));
                break;
        }
    }

    public static void DrawSparkle(Graphics g, float cx, float cy, float r, Color color)
    {
        float q = r * .3f;
        using var p = new GraphicsPath();
        p.AddPolygon(new[] { new PointF(cx, cy-r), new PointF(cx+q, cy-q), new PointF(cx+r, cy), new PointF(cx+q, cy+q), new PointF(cx, cy+r), new PointF(cx-q, cy+q), new PointF(cx-r, cy), new PointF(cx-q, cy-q) });
        using var b = new SolidBrush(color);
        g.FillPath(b, p);
    }

    public static Bitmap CreateTrayIcon(Image source, int id, bool chinese)
    {
        var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var skin = SkinPalette.Get(id);
        using var path = Create(new Rectangle(1, 1, 30, 30), id);
        using var bg = new LinearGradientBrush(new Rectangle(0, 0, 32, 32), skin.PillFrom, skin.PillTo, 45);
        g.FillPath(bg, path);
        var state = g.Save();
        g.SetClip(path, CombineMode.Intersect);
        var rect = new Rectangle(3, 3, 26, 26);
        if (chinese) g.DrawImage(source, rect);
        else
        {
            using var ia = new ImageAttributes();
            ia.SetColorMatrix(new ColorMatrix(new[]
            {
                new[] { .33f, .33f, .33f, 0, 0 }, new[] { .33f, .33f, .33f, 0, 0 }, new[] { .33f, .33f, .33f, 0, 0 },
                new[] { 0f, 0f, 0f, 1f, 0 }, new[] { 0f, 0f, 0f, 0, 1f },
            }));
            g.DrawImage(source, rect, 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, ia);
        }
        g.Restore(state);
        using var pen = new Pen(Color.FromArgb(235, Color.White), 1.4f);
        g.DrawPath(pen, path);
        return bmp;
    }

    public static Bitmap CreateMenuIcon(string kind, SkinPalette skin, int id)
    {
        var bmp = new Bitmap(20, 20);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var shape = Create(new Rectangle(1, 1, 18, 18), id);
        using var bg = new SolidBrush(Color.FromArgb(30, skin.PillFrom));
        g.FillPath(bg, shape);
        using var pen = new Pen(skin.PillTo, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        switch (kind)
        {
            case "settings": g.DrawEllipse(pen, 6, 6, 8, 8); g.DrawEllipse(pen, 9, 9, 2, 2); g.DrawLine(pen, 10, 3, 10, 6); g.DrawLine(pen, 10, 14, 10, 17); g.DrawLine(pen, 3, 10, 6, 10); g.DrawLine(pen, 14, 10, 17, 10); break;
            case "mode": g.DrawLine(pen, 4, 7, 15, 7); g.DrawLine(pen, 12, 4, 15, 7); g.DrawLine(pen, 16, 13, 5, 13); g.DrawLine(pen, 8, 10, 5, 13); break;
            case "bar": g.DrawRectangle(pen, 3, 5, 14, 10); g.DrawEllipse(pen, 5, 7, 5, 5); g.DrawLine(pen, 12, 9, 15, 9); break;
            case "data": g.DrawPolygon(pen, new[] { new Point(3,6), new Point(8,6), new Point(10,8), new Point(17,8), new Point(16,15), new Point(3,15) }); break;
            case "license": g.DrawRectangle(pen, 5, 3, 10, 14); g.DrawLine(pen, 8, 8, 12, 8); g.DrawLine(pen, 8, 12, 12, 12); break;
            case "exit": g.DrawLine(pen, 6, 6, 14, 14); g.DrawLine(pen, 14, 6, 6, 14); break;
        }
        return bmp;
    }
}
