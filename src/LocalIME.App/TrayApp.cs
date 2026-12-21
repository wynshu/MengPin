using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Reflection;
using System.Windows.Forms;
using LocalIME.Core;

namespace LocalIME.App;

internal sealed class TrayApp : ApplicationContext
{
    private readonly NotifyIcon _tray;
    private readonly CandidateForm _form;
    private readonly ImeController _controller;
    private readonly StatusBarForm _statusBar;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _toggleItem;
    private readonly string _dataDir;
    private readonly string _cellsDir;
    private readonly string _settingsPath;
    private readonly ImeSettings _settings;
    private readonly PinyinDictionary _dict;
    private readonly UserDictionary _userDict;
    private readonly PinyinEngine _engine;
    private SettingsForm? _settingsForm;
    private Icon? _icon;
    private int _menuSkinId = -1;
    private bool _exiting;

    public TrayApp(string dataDir)
    {
        _dataDir = dataDir;
        _cellsDir = Path.Combine(dataDir, "cells");
        string dictPath = AppPaths.FindDictionaryPath(dataDir);
        string configDir = AppPaths.FindConfigDir(dataDir);
        string userPath = Path.Combine(configDir, "user_dict.tsv");
        _settingsPath = Path.Combine(configDir, "settings.tsv");

        var userDict = new UserDictionary(userPath);
        var sw = Stopwatch.StartNew();
        _userDict = userDict;
        var cellEntries = CellStore.LoadAll(_cellsDir);
        _dict = PinyinDictionary.Load(dictPath, _userDict, cellEntries);
        sw.Stop();
        bool firstRun = !File.Exists(_settingsPath);
        _settings = ImeSettings.Load(_settingsPath);
        if (firstRun && !AutoStartHelper.IsEnabled()) AutoStartHelper.Set(true);
        _settings.AutoStart = AutoStartHelper.IsEnabled();
        _engine = new PinyinEngine(_dict, _userDict, _settings);
        _form = new CandidateForm();
        _controller = new ImeController(_engine, _form);
        _controller.SettingsDirty = () =>
        {
            _settings.Save(_settingsPath);
            UpdateTray();
        };
        Log.Write($"启动成功：词库 {_dict.EntryCount} 条（含细胞词库 {cellEntries.Count} 条），加载 {sw.ElapsedMilliseconds} ms，键盘钩子已安装");

        _menu = new ContextMenuStrip();
        var settingsItem = new ToolStripMenuItem("设置…", null, (_, _) => OpenSettings()) { Tag = "settings" };
        _toggleItem = new ToolStripMenuItem("切换到英文 (Shift)", null, (_, _) => _controller.ToggleMode()) { Tag = "mode" };
        var showBarItem = new ToolStripMenuItem("显示桌面悬浮条", null, (_, _) => ShowStatusBar()) { Tag = "bar" };
        var exitItem = new ToolStripMenuItem("退出", null, (_, _) => ExitApp()) { Tag = "exit" };
        _menu.Items.Add(settingsItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(_toggleItem);
        _menu.Items.Add(showBarItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(exitItem);
        _menu.ShowImageMargin = true;
        _menu.Padding = new Padding(5);
        _menu.HandleCreated += (_, _) => UpdateMenuShape();
        _menu.SizeChanged += (_, _) => UpdateMenuShape();
        ApplyMenuSkin();

        _tray = new NotifyIcon
        {
            ContextMenuStrip = _menu,
        };
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) _controller.ToggleMode(); };
        _controller.ModeChanged += UpdateTray;

        _statusBar = new StatusBarForm(_controller, OpenSettings);
        UpdateTray();
        if (_settings.ShowStatusBar) _statusBar.Show();
    }

    private void OpenSettings()
    {
        if (_exiting) return;
        if (_settingsForm == null || _settingsForm.IsDisposed)
        {
            _settingsForm = new SettingsForm(
                _settings, _settingsPath, UpdateTray, OnStatusBarSettingChanged, OpenDataFolder, ExitApp,
                _dict.EntryCount,
                () => _userDict.Snapshot().Count,
                () => _engine.ClearUserLearning(),
                _cellsDir,
                ImportCellFiles,
                CreateCellFile,
                SkinPalette.All.Select(s => s.Name).ToArray());
            _settingsForm.FormClosed += (_, _) => _settingsForm = null;
        }
        _settingsForm.Show();
        _settingsForm.Activate();
        _settingsForm.BringToFront();
    }

    private string ImportCellFiles(string[] paths)
    {
        if (paths == null || paths.Length == 0) return "";
        var allEntries = new List<CellEntry>();
        var okNames = new List<string>();
        var errors = new List<string>();
        foreach (var path in paths)
        {
            try
            {
                if (!File.Exists(path)) { errors.Add($"{Path.GetFileName(path)}：找不到文件"); continue; }
                string ext = Path.GetExtension(path).ToLowerInvariant();
                string title;
                List<CellEntry> entries;
                if (ext == ".scel")
                {
                    var data = File.ReadAllBytes(path);
                    (title, entries) = CellDictionary.ParseScel(data);
                }
                else
                {
                    string content;
                    using (var sr = new StreamReader(path, System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
                        content = sr.ReadToEnd();
                    title = Path.GetFileNameWithoutExtension(path);
                    entries = CellDictionary.ParseText(content);
                }
                if (entries.Count == 0) { errors.Add($"{Path.GetFileName(path)}：没解析出词条"); continue; }
                if (string.IsNullOrWhiteSpace(title)) title = Path.GetFileNameWithoutExtension(path);
                CellStore.Save(_cellsDir, title, entries);
                okNames.Add($"{title}（{entries.Count:N0} 条）");
                allEntries.AddRange(entries);
            }
            catch (Exception ex)
            {
                errors.Add($"{Path.GetFileName(path)}：{ex.Message}");
            }
        }
        int added = allEntries.Count > 0 ? _dict.AddEntries(allEntries) : 0;
        Log.Write($"导入细胞词库：成功 {okNames.Count} 个，新增 {added} 条，失败 {errors.Count} 个");
        if (okNames.Count == 0)
            return "✘ 导入失败：" + string.Join("；", errors.Take(2));
        string msg = $"✔ 已导入 {okNames.Count} 个词库（新增 {added:N0} 条）：{string.Join("、", okNames.Take(2))}" + (okNames.Count > 2 ? " 等" : "");
        if (errors.Count > 0) msg += "；失败 " + errors.Count + " 个";
        return msg;
    }

    private string CreateCellFile(string name, IReadOnlyList<CellEntry> entries)
    {
        if (entries == null || entries.Count == 0) return "没有可保存的词条";
        string title = string.IsNullOrWhiteSpace(name) ? "我的词库" : name.Trim();
        try
        {
            string saved = CellStore.Save(_cellsDir, title, entries);
            string savedName = Path.GetFileNameWithoutExtension(saved);
            int added = _dict.AddEntries(entries);
            Log.Write($"新建细胞词库：{savedName}，{entries.Count} 条，新增 {added} 条");
            return $"✔ 已保存词库「{savedName}」（{entries.Count:N0} 条，新增 {added:N0} 条）";
        }
        catch (Exception ex)
        {
            Log.Write($"新建细胞词库失败：{ex.Message}");
            return "✘ 保存失败：" + ex.Message;
        }
    }

    private void OnStatusBarSettingChanged(bool show)
    {
        if (show) ShowStatusBar();
        else _statusBar.Hide();
    }

    private void ShowStatusBar()
    {
        if (!_statusBar.Visible) _statusBar.Show();
        _statusBar.BringToFront();
    }

    private void ApplyMenuSkin()
    {
        var skin = SkinPalette.Get(_settings.SkinId);
        _menuSkinId = _settings.SkinId;
        _menu.Renderer = new SkinMenuRenderer(skin, _menuSkinId);
        _menu.BackColor = _menuSkinId == 4 ? Color.FromArgb(27, 20, 48) : skin.BgFrom;
        _menu.ForeColor = _menuSkinId == 4 ? Color.White : skin.Text;
        foreach (ToolStripItem item in _menu.Items)
        {
            if (item.Tag is not string kind) continue;
            var oldImage = item.Image;
            item.Image = SkinShapes.CreateMenuIcon(kind, skin, _menuSkinId);
            oldImage?.Dispose();
        }
        UpdateMenuShape();
        _menu.Invalidate();
    }

    private void UpdateMenuShape()
    {
        if (_menu.Width < 12 || _menu.Height < 12) return;
        using var path = SkinShapes.Create(new Rectangle(0, 0, _menu.Width, _menu.Height), _settings.SkinId);
        var old = _menu.Region;
        _menu.Region = new Region(path);
        old?.Dispose();
    }

    private void UpdateTray()
    {
        bool cn = _controller.ChineseMode;
        var old = _icon;
        _icon = LoadTrayIcon(cn, _settings.SkinId);
        _tray.Icon = _icon;
        _tray.Text = $"萌拼输入法（{(cn ? "中文" : "英文")}）";
        _tray.Visible = true;
        _toggleItem.Text = cn ? "切换到英文 (Shift)" : "切换到中文 (Shift)";
        _form.SetSkin(_settings.SkinId);
        _controller.SetSkin(_settings.SkinId);
        _statusBar.SetSkin(_settings.SkinId);
        if (_menuSkinId != _settings.SkinId) ApplyMenuSkin();
        _statusBar.SetChinese(cn);
        old?.Dispose();
    }

    private static Icon LoadTrayIcon(bool chinese, int skinId)
    {
        try
        {
            var asm = Assembly.GetExecutingAssembly();
            using var stream = asm.GetManifestResourceStream("avatar.png")
                               ?? asm.GetManifestResourceStream(asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith(".avatar.png", StringComparison.OrdinalIgnoreCase)) ?? "");
            if (stream != null)
            {
                using var source = new Bitmap(stream);
                using var bmp = SkinShapes.CreateTrayIcon(source, skinId, chinese);
                IntPtr handle = bmp.GetHicon();
                using var temp = Icon.FromHandle(handle);
                var icon = (Icon)temp.Clone();
                NativeMethods.DestroyIcon(handle);
                return icon;
            }
        }
        catch { }
        return MakeIcon(chinese, skinId);
    }

    private void OpenDataFolder()
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", _dataDir) { UseShellExecute = true });
        }
        catch
        {
        }
    }

    private void OpenLegalNotices()
    {
        MessageBox.Show(
            "MengPin 萌拼输入法\nCopyright (c) 2026 MengPin contributors\n\n" +
            "本程序以 GNU GPL v3 发布，不提供任何明示或默示担保。\n" +
            "你可以按 GPL 使用、修改和再分发本程序。完整许可证和第三方来源\n" +
            "保存在安装目录的 licenses 文件夹。",
            "开源许可与第三方声明", MessageBoxButtons.OK, MessageBoxIcon.Information);
        try
        {
            string baseDir = AppContext.BaseDirectory;
            string[] candidates =
            {
                Path.Combine(baseDir, "licenses", "THIRD_PARTY_NOTICES.md"),
                Path.Combine(baseDir, "1.0.0", "licenses", "THIRD_PARTY_NOTICES.md"),
                Path.Combine(baseDir, "..", "licenses", "THIRD_PARTY_NOTICES.md"),
                Path.Combine(baseDir, "..", "..", "licenses", "THIRD_PARTY_NOTICES.md"),
            };
            string? file = candidates.FirstOrDefault(File.Exists);
            if (file != null)
                Process.Start(new ProcessStartInfo("notepad.exe", "\"" + file + "\"") { UseShellExecute = true });
        }
        catch
        {
        }
    }

    private void ExitApp()
    {
        if (_exiting) return;
        _exiting = true;
        _tray.Visible = false;
        try { _settingsForm?.Close(); } catch { }
        _statusBar.Close();
        _controller.Dispose();
        ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _settingsForm?.Dispose();
            _statusBar.Dispose();
            _tray.Dispose();
            _menu.Dispose();
            _icon?.Dispose();
        }
        base.Dispose(disposing);
    }

    private static Icon MakeIcon(bool chinese, int skinId)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            var skin = SkinPalette.Get(skinId);
            using var bg = new SolidBrush(chinese ? skin.PillTo : Color.FromArgb(120, 125, 132));
            using var shape = SkinShapes.Create(new Rectangle(0, 0, 32, 32), skinId);
            g.FillPath(bg, shape);
            using var f = new Font("Microsoft YaHei UI", 17f, FontStyle.Bold, GraphicsUnit.Pixel);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using var brush = new SolidBrush(Color.White);
            g.DrawString(chinese ? "中" : "英", f, brush, new RectangleF(0, 0, 32, 33), sf);
        }
        IntPtr h = bmp.GetHicon();
        using var tmp = Icon.FromHandle(h);
        var icon = (Icon)tmp.Clone();
        NativeMethods.DestroyIcon(h);
        return icon;
    }
}

internal sealed class SkinMenuRenderer : ToolStripProfessionalRenderer
{
    private readonly SkinPalette _skin;
    private readonly int _id;

    public SkinMenuRenderer(SkinPalette skin, int id) : base(new SkinMenuColors(skin, id))
    {
        _skin = skin;
        _id = id;
        RoundedEdges = true;
    }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        Color from = _id == 4 ? Color.FromArgb(27, 20, 48) : _skin.BgFrom;
        Color to = _id == 4 ? Color.FromArgb(45, 30, 76) : _skin.BgTo;
        using var brush = new LinearGradientBrush(e.ToolStrip.ClientRectangle, from, to, 35f);
        e.Graphics.FillRectangle(brush, e.AffectedBounds);
        SkinShapes.DrawDecoration(e.Graphics, e.ToolStrip.ClientRectangle, _id, _id == 4 ? Color.FromArgb(160, 126, 255) : _skin.Border);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = SkinShapes.Create(new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1), _id);
        using var pen = new Pen(_skin.Border, 1.4f);
        e.Graphics.DrawPath(pen, path);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected) return;
        var rect = new Rectangle(2, 1, Math.Max(1, e.Item.Width - 5), Math.Max(1, e.Item.Height - 3));
        using var brush = new LinearGradientBrush(rect, _skin.SelectionFrom, _skin.SelectionTo, 0f);
        using var path = SkinShapes.Create(rect, _id);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.FillPath(brush, path);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = !e.Item.Enabled ? _skin.Hint : e.Item.Selected ? Color.White : _id == 4 ? Color.FromArgb(245, 239, 255) : _skin.Text;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        using var pen = new Pen(Color.FromArgb(130, _skin.Border));
        int y = e.Item.Height / 2;
        e.Graphics.DrawLine(pen, 10, y, e.Item.Width - 10, y);
    }

    private static GraphicsPath MenuRound(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        int d = Math.Min(radius * 2, Math.Min(rect.Width, rect.Height));
        if (d <= 0) return path;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private sealed class SkinMenuColors : ProfessionalColorTable
    {
        private readonly SkinPalette _skin;
        private readonly int _id;
        private Color Back => _id == 4 ? Color.FromArgb(27, 20, 48) : _skin.BgFrom;
        public SkinMenuColors(SkinPalette skin, int id) { _skin = skin; _id = id; }
        public override Color MenuBorder => _skin.Border;
        public override Color ToolStripDropDownBackground => Back;
        public override Color MenuItemSelected => _skin.SelectionFrom;
        public override Color MenuItemBorder => _skin.Border;
        public override Color SeparatorDark => _skin.Border;
        public override Color SeparatorLight => Back;
        public override Color ImageMarginGradientBegin => Back;
        public override Color ImageMarginGradientMiddle => Back;
        public override Color ImageMarginGradientEnd => Back;
    }
}