using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Reflection;
using System.Windows.Forms;
using LocalIME.Core;

namespace LocalIME.App;

internal sealed class SettingsForm : Form
{
    private const int Radius = 22;
    private const int HeaderH = 62;
    private const int SidebarW = 132;
    private const int FooterH = 62;
    private const int RowH = 44;
    private const int RowStep = 48;

    private static readonly Color PageBg = Color.FromArgb(255, 246, 251);
    private static readonly Color SectionColor = Color.FromArgb(122, 76, 176);
    private static readonly Color TitleColor = Color.FromArgb(74, 43, 107);
    private static readonly Color DescColor = Color.FromArgb(139, 111, 168);

    private readonly ImeSettings _settings;
    private readonly string _settingsPath;
    private readonly Action _onChanged;
    private readonly Action<bool> _onStatusBarChanged;
    private readonly int _dictEntryCount;
    private readonly Func<int> _userWordCount;
    private readonly Action _clearUserAction;
    private readonly string _cellsDir;
    private readonly Func<string[], string> _importCellsAction;
    private readonly Func<string, IReadOnlyList<CellEntry>, string> _createCellAction;
    private Panel? _cellEditor;
    private TextBox? _cellNameBox;
    private TextBox? _cellTextBox;
    private Label? _cellEditorMsg;
    private readonly string[] _skinNames;
    private readonly Image? _avatar;

    private readonly Panel _pageHost;
    private readonly Panel?[] _pages = new Panel?[4];
    private readonly NavButton[] _nav = new NavButton[4];
    private Label? _userCountLabel;
    private Label? _cellInfoLabel;
    private Label? _cellMsgLabel;
    private int _activePage;

    private Rectangle _closeRect;
    private bool _closeHover;
    private bool _closeArmed;
    private bool _pressed;
    private bool _moved;
    private Point _downScreen;
    private Point _dragOffset;

    private readonly Font _titleFont = new("Microsoft YaHei UI", 13f, FontStyle.Bold, GraphicsUnit.Point);
    private readonly Font _sectionFont = new("Microsoft YaHei UI", 10.5f, FontStyle.Bold, GraphicsUnit.Point);
    private readonly Font _hintFont = new("Microsoft YaHei UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point);
    private readonly Font _noteFont = new("Microsoft YaHei UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point);
    private readonly Font _infoFont = new("Microsoft YaHei UI", 9f, FontStyle.Regular, GraphicsUnit.Point);

    public SettingsForm(ImeSettings settings, string settingsPath, Action onChanged, Action<bool> onStatusBarChanged,
        Action openDataAction, Action exitAction, int dictEntryCount, Func<int> userWordCount, Action clearUserAction,
        string cellsDir, Func<string[], string> importCellsAction,
        Func<string, IReadOnlyList<CellEntry>, string> createCellAction, string[] skinNames)
    {
        _settings = settings;
        _settingsPath = settingsPath;
        _onChanged = onChanged;
        _onStatusBarChanged = onStatusBarChanged;
        _dictEntryCount = dictEntryCount;
        _userWordCount = userWordCount;
        _clearUserAction = clearUserAction;
        _cellsDir = cellsDir;
        _importCellsAction = importCellsAction;
        _createCellAction = createCellAction;
        _skinNames = skinNames;
        _avatar = LoadAvatar();

        Text = "萌拼输入法 · 设置";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = false;
        TopMost = true;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Color.FromArgb(255, 240, 248);
        DoubleBuffered = true;
        KeyPreview = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        ClientSize = new Size(620, 724);
        _closeRect = new Rectangle(ClientSize.Width - 46, 16, 30, 30);

        _pageHost = new Panel
        {
            Location = new Point(SidebarW + 2, HeaderH),
            Size = new Size(ClientSize.Width - SidebarW - 2, ClientSize.Height - HeaderH - FooterH),
            BackColor = PageBg,
        };
        Controls.Add(_pageHost);

        string[] navTitles = { "常 用", "外 观", "词 库", "高 级" };
        for (int i = 0; i < 4; i++)
        {
            int idx = i;
            _nav[i] = new NavButton(navTitles[i], () => ShowPage(idx))
            {
                Location = new Point(10, HeaderH + 14 + i * 48),
                Size = new Size(SidebarW - 22, 40),
            };
            Controls.Add(_nav[i]);
        }

        var sideHint = new Label
        {
            Text = "版本 0.12.1\n\nEsc 可关闭",
            Font = _hintFont,
            ForeColor = Color.FromArgb(158, 134, 184),
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(16, HeaderH + 14 + 4 * 48 + 12),
        };
        Controls.Add(sideHint);

        var bReset = new PillButton("恢复默认", Color.FromArgb(255, 255, 255), Color.FromArgb(122, 76, 176), ResetAll)
        {
            Location = new Point(12, ClientSize.Height - 52),
            Size = new Size(SidebarW - 24, 32),
        };
        Controls.Add(bReset);

        int by = ClientSize.Height - 52;
        var bData = new PillButton("打开数据文件夹", Color.FromArgb(255, 255, 255), Color.FromArgb(122, 76, 176), openDataAction)
        {
            Location = new Point(SidebarW + 16, by),
            Size = new Size(132, 34),
        };
        var bExit = new PillButton("退出萌拼", Color.FromArgb(255, 228, 238), Color.FromArgb(196, 60, 110), exitAction)
        {
            Location = new Point(SidebarW + 158, by),
            Size = new Size(118, 34),
        };
        var bDone = new PillButton("完 成", Color.FromArgb(255, 122, 180), Color.White, Close)
        {
            Location = new Point(ClientSize.Width - 16 - 110, by),
            Size = new Size(110, 34),
        };
        Controls.Add(bData);
        Controls.Add(bExit);
        Controls.Add(bDone);

        BuildPages();
        ShowPage(0);
    }


    private void BuildPages()
    {
        _pageHost.SuspendLayout();
        for (int i = 0; i < _pages.Length; i++)
        {
            if (_pages[i] != null)
            {
                _pageHost.Controls.Remove(_pages[i]!);
                _pages[i]!.Dispose();
                _pages[i] = null;
            }
        }
        _pages[0] = BuildCommonPage();
        _pages[1] = BuildAppearancePage();
        _pages[2] = BuildLexiconPage();
        _pages[3] = BuildAdvancedPage();
        for (int i = 0; i < _pages.Length; i++)
        {
            var p = _pages[i]!;
            p.Location = new Point(0, 0);
            p.Size = _pageHost.ClientSize;
            p.BackColor = PageBg;
            p.Visible = i == _activePage;
            _pageHost.Controls.Add(p);
        }
        _pageHost.ResumeLayout();
    }

    private void ShowPage(int index)
    {
        if (_cellEditor != null && index != 2) CloseCellEditor();
        _activePage = index;
        for (int i = 0; i < _pages.Length; i++)
        {
            if (_pages[i] != null) _pages[i]!.Visible = i == index;
            _nav[i].Active = i == index;
        }
    }

    private Panel NewPage() => new() { BackColor = PageBg, Size = _pageHost.ClientSize };

    private Panel BuildCommonPage()
    {
        var page = NewPage();
        int y = 12;
        y = AddSection(page, "默认状态", y);
        y = AddChoice(page, "简繁切换", "选择候选词与上屏文字的字形", new[] { "简体", "繁体" }, _settings.Traditional ? 1 : 0, y, i => _settings.Traditional = i == 1);
        y = AddChoice(page, "启动语言", "设置启动时的默认输入语言", new[] { "中文", "英文" }, _settings.StartEnglish ? 1 : 0, y, i => _settings.StartEnglish = i == 1);
        y = AddToggle(page, "显示桌面悬浮状态栏", "在桌面显示输入法状态与快捷入口", y, () => _settings.ShowStatusBar, v => _settings.ShowStatusBar = v, after: v => _onStatusBarChanged(v));
        y = AddToggle(page, "开机自启动", "登录 Windows 后自动运行萌拼", y, () => _settings.AutoStart, v => AutoStartHelper.Set(v), after: _ => _settings.AutoStart = AutoStartHelper.IsEnabled());
        y += 4;
        y = AddSection(page, "输入功能", y);
        y = AddToggle(page, "首字母简拼", "使用拼音首字母输入词语和句子", y, () => _settings.Initials, v => _settings.Initials = v);
        y = AddToggle(page, "拼音纠错", "自动纠正常见的拼音输入错误", y, () => _settings.Correction, v => _settings.Correction = v);
        y = AddToggle(page, "模糊音", "兼容平翘舌、前后鼻音及易混声母", y, () => _settings.Fuzzy, v => _settings.Fuzzy = v);
        y = AddToggle(page, "词语联想", "上屏后显示后续词语候选", y, () => _settings.Assoc, v => _settings.Assoc = v);
        y += 4;
        y = AddSection(page, "标点符号", y);
        y = AddToggle(page, "中文标点", "中文模式下使用全角标点", y, () => _settings.ChinesePunct, v => _settings.ChinesePunct = v);
        y = AddToggle(page, "标点配对", "自动补全成对标点并定位光标", y, () => _settings.PunctPair, v => _settings.PunctPair = v);
        return page;
    }

    private Panel BuildAppearancePage()
    {
        var page = NewPage();
        int y = 12;
        y = AddSection(page, "显示设置", y);
        y = AddChoice(page, "候选项数", "设置每页显示的候选词数量", new[] { "5", "6", "7", "8", "9" },
            Math.Clamp(_settings.CandidateCount, ImeSettings.MinCandidates, ImeSettings.MaxCandidates) - ImeSettings.MinCandidates, y, i => _settings.CandidateCount = i + ImeSettings.MinCandidates);
        y = AddToggle(page, "候选窗口跟随光标", "在文本光标附近显示候选窗口", y, () => _settings.FollowCaret, v => _settings.FollowCaret = v);
        y = AddToggle(page, "拼音音节分隔", "在候选窗口中分隔显示拼音音节", y, () => _settings.SyllableSeparator, v => _settings.SyllableSeparator = v);
        y += 4;
        y = AddSection(page, "界面皮肤", y);
        y = AddSkinChoice(page, y);
        return page;
    }

    private Panel BuildLexiconPage()
    {
        var page = NewPage();
        int y = 12;

        y = AddSection(page, "细胞词库", y);
        _cellInfoLabel = new Label
        {
            Font = _infoFont,
            ForeColor = TitleColor,
            BackColor = PageBg,
            AutoSize = false,
            Size = new Size(page.Width - 36, 22),
            Location = new Point(18, y),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
        };
        page.Controls.Add(_cellInfoLabel);
        RefreshCellInfo();
        y += 26;
        var btnImport = new PillButton("导入细胞词库…", Color.FromArgb(255, 122, 180), Color.White, ImportCellsClick)
        {
            Location = new Point(16, y),
            Size = new Size(150, 32),
        };
        page.Controls.Add(btnImport);
        var btnCreate = new PillButton("新建词库…", Color.FromArgb(255, 255, 255), Color.FromArgb(122, 76, 176), OpenCellEditor)
        {
            Location = new Point(174, y),
            Size = new Size(118, 32),
        };
        page.Controls.Add(btnCreate);
        y += 38;
        _cellMsgLabel = new Label
        {
            Text = "",
            Font = _noteFont,
            ForeColor = SectionColor,
            BackColor = PageBg,
            AutoSize = false,
            Size = new Size(page.Width - 32, 22),
            Location = new Point(18, y),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
        };
        page.Controls.Add(_cellMsgLabel);
        y += 26;
        y = AddNote(page, "· 支持 .scel 兼容格式，或每行「词 拼音」的 txt / tsv 词表", y);
        y = AddNote(page, "· 也可点「新建词库…」直接录入词条，每行「词语 拼音」，保存后立即生效", y);
        y = AddNote(page, "· 请只导入或添加自己制作、有权使用的词条", y);
        y += 4;

        y = AddSection(page, "用户词库", y);
        _userCountLabel = new Label
        {
            Text = $"已学词条：{_userWordCount()} 条",
            Font = _infoFont,
            ForeColor = TitleColor,
            BackColor = PageBg,
            AutoSize = false,
            Size = new Size(page.Width - 36, 22),
            Location = new Point(18, y),
            TextAlign = ContentAlignment.MiddleLeft,
        };
        page.Controls.Add(_userCountLabel);
        y += 28;
        var btnClear = new PillButton("清空用户词库", Color.FromArgb(255, 228, 238), Color.FromArgb(196, 60, 110), ClearUserLibrary)
        {
            Location = new Point(16, y),
            Size = new Size(136, 32),
        };
        page.Controls.Add(btnClear);
        y += 42;
        y = AddToggle(page, "用户词频学习", "记住你选过的词，下次优先显示", y, () => _settings.Learning, v => _settings.Learning = v);
        y += 4;
        y = AddSection(page, "系统词库", y);
        y = AddNote(page, $"· 萌拼整合词库：{_dictEntryCount:N0} 条（本地运行）", y);
        y = AddNote(page, "· 扩展词库可在本页导入，学习记录可单独清空", y);
        return page;
    }

    private void RefreshCellInfo()
    {
        if (_cellInfoLabel == null) return;
        var cells = CellStore.List(_cellsDir);
        int total = 0;
        foreach (var c in cells) total += c.Count;
        _cellInfoLabel.Text = cells.Count > 0
            ? $"已导入：{cells.Count} 个词库 · 共 {total:N0} 条"
            : "未导入扩展词库（支持 .scel 兼容格式和文本词表）";
    }

    private void ImportCellsClick()
    {
        using var dlg = new OpenFileDialog
        {
            Title = "选择细胞词库文件（可多选）",
            Filter = "细胞词库 / 词表 (*.scel;*.txt;*.tsv)|*.scel;*.txt;*.tsv|兼容细胞词库 (*.scel)|*.scel|文本词表 (*.txt;*.tsv)|*.txt;*.tsv|所有文件 (*.*)|*.*",
            Multiselect = true,
            CheckFileExists = true,
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        string msg = _importCellsAction(dlg.FileNames);
        RefreshCellInfo();
        if (_cellMsgLabel != null) _cellMsgLabel.Text = msg;
    }

    private void OpenCellEditor()
    {
        if (_cellEditor != null) return;
        var overlay = new Panel
        {
            Location = new Point(0, 0),
            Size = _pageHost.ClientSize,
            BackColor = PageBg,
        };

        var title = new Label
        {
            Text = "新建细胞词库",
            Font = _titleFont,
            ForeColor = TitleColor,
            BackColor = PageBg,
            AutoSize = true,
            Location = new Point(22, 16),
        };
        var desc = new Label
        {
            Text = "给常用词建一个自己的小词库，保存后立即加入候选。",
            Font = _noteFont,
            ForeColor = DescColor,
            BackColor = PageBg,
            AutoSize = false,
            Size = new Size(436, 22),
            Location = new Point(24, 52),
        };
        var nameLabel = new Label
        {
            Text = "词库名称",
            Font = _sectionFont,
            ForeColor = SectionColor,
            BackColor = PageBg,
            AutoSize = true,
            Location = new Point(24, 88),
        };
        var nameBox = new TextBox
        {
            Text = "我的词库",
            Font = _infoFont,
            BackColor = Color.White,
            ForeColor = TitleColor,
            BorderStyle = BorderStyle.FixedSingle,
            MaxLength = 40,
            Location = new Point(24, 114),
            Size = new Size(436, 30),
        };
        var entryLabel = new Label
        {
            Text = "词条（每行一条）",
            Font = _sectionFont,
            ForeColor = SectionColor,
            BackColor = PageBg,
            AutoSize = true,
            Location = new Point(24, 154),
        };
        var entryHint = new Label
        {
            Text = "格式：词语 拼音　　例如：萌拼 mengpin",
            Font = _noteFont,
            ForeColor = DescColor,
            BackColor = PageBg,
            AutoSize = false,
            Size = new Size(436, 20),
            Location = new Point(24, 180),
        };
        var textBox = new TextBox
        {
            Multiline = true,
            AcceptsReturn = true,
            WordWrap = false,
            ScrollBars = ScrollBars.Vertical,
            Font = _infoFont,
            BackColor = Color.White,
            ForeColor = TitleColor,
            BorderStyle = BorderStyle.FixedSingle,
            MaxLength = 200000,
            Location = new Point(24, 204),
            Size = new Size(436, 282),
        };
        var msg = new Label
        {
            Text = "",
            Font = _noteFont,
            ForeColor = Color.FromArgb(196, 60, 110),
            BackColor = PageBg,
            AutoSize = false,
            Size = new Size(436, 22),
            Location = new Point(24, 494),
            TextAlign = ContentAlignment.MiddleLeft,
        };
        var btnCancel = new PillButton("取 消", Color.FromArgb(255, 228, 238), Color.FromArgb(196, 60, 110), CloseCellEditor)
        {
            Location = new Point(210, 530),
            Size = new Size(104, 36),
        };
        var btnSave = new PillButton("保存词库", Color.FromArgb(255, 122, 180), Color.White, SaveCellEditor)
        {
            Location = new Point(326, 530),
            Size = new Size(134, 36),
        };

        overlay.Controls.AddRange(new Control[] { title, desc, nameLabel, nameBox, entryLabel, entryHint, textBox, msg, btnCancel, btnSave });
        _cellEditor = overlay;
        _cellNameBox = nameBox;
        _cellTextBox = textBox;
        _cellEditorMsg = msg;
        _pageHost.Controls.Add(overlay);
        overlay.BringToFront();
        textBox.Focus();
    }

    private void CloseCellEditor()
    {
        if (_cellEditor == null) return;
        _pageHost.Controls.Remove(_cellEditor);
        _cellEditor.Dispose();
        _cellEditor = null;
        _cellNameBox = null;
        _cellTextBox = null;
        _cellEditorMsg = null;
    }

    private void SaveCellEditor()
    {
        if (_cellEditor == null || _cellTextBox == null) return;
        string text = _cellTextBox.Text.Trim();
        if (text.Length == 0)
        {
            if (_cellEditorMsg != null) _cellEditorMsg.Text = "请先填写词条，每行「词语 拼音」";
            _cellTextBox.Focus();
            return;
        }
        var entries = CellDictionary.ParseText(text);
        if (entries.Count == 0)
        {
            if (_cellEditorMsg != null) _cellEditorMsg.Text = "没有识别到词条：每行需为「词语 拼音」，如「萌拼 mengpin」";
            _cellTextBox.Focus();
            return;
        }
        string name = _cellNameBox?.Text.Trim() ?? "";
        if (name.Length == 0) name = "我的词库";
        string result = _createCellAction(name, entries);
        if (!result.StartsWith("✔", StringComparison.Ordinal))
        {
            if (_cellEditorMsg != null) _cellEditorMsg.Text = result;
            return;
        }
        CloseCellEditor();
        RefreshCellInfo();
        if (_cellMsgLabel != null) _cellMsgLabel.Text = result;
    }

    private Panel BuildAdvancedPage()
    {
        var page = NewPage();
        int y = 12;
        y = AddSection(page, "快捷键", y);
        y = AddToggle(page, "轻按 Shift 切换中 / 英文", "切换时可保留当前拼音原文", y, () => _settings.ShiftToggle, v => _settings.ShiftToggle = v);
        y = AddToggle(page, "切换到英文时，上屏已输入字符", "切换语言时提交当前未上屏的拼音", y, () => _settings.CommitRawOnToggle, v => _settings.CommitRawOnToggle = v);
        y = AddToggle(page, "Ctrl + 句号 切换中 / 英文标点", "使用快捷键切换标点模式", y, () => _settings.CtrlDotPunct, v => _settings.CtrlDotPunct = v);
        y += 4;
        y = AddSection(page, "常规候选", y);
        y = AddToggle(page, "动态组词（自动分词 · 整句）", "自动划分音节并组合连续输入内容", y, () => _settings.Segment, v => _settings.Segment = v);
        y += 4;
        y = AddSection(page, "双拼输入", y);
        int spIndex = _settings.Shuangpin == "mengpin" ? 1 : 0;
        y = AddChoice(page, "双拼方案", "萌拼双拼（自研方案），原生 TSF 版生效；选全拼即关闭", new[] { "全拼（关闭双拼）", "萌拼双拼" }, spIndex, y, idx =>
        {
            _settings.Shuangpin = idx == 1 ? "mengpin" : "";
        });
        y += 4;
        y = AddSection(page, "其他", y);
        y = AddNote(page, "· Ctrl+Shift 由 Windows 用于切换输入法", y);
        y = AddNote(page, "· 扩展词库可在「词库」页导入", y);
        return page;
    }

    private int AddSection(Panel page, string text, int y)
    {
        var lbl = new Label
        {
            Text = text,
            Font = _sectionFont,
            ForeColor = SectionColor,
            BackColor = PageBg,
            AutoSize = true,
            Location = new Point(16, y),
        };
        page.Controls.Add(lbl);
        return y + 28;
    }

    private int AddNote(Panel page, string text, int y)
    {
        var lbl = new Label
        {
            Text = text,
            Font = _noteFont,
            ForeColor = DescColor,
            BackColor = PageBg,
            AutoSize = false,
            Size = new Size(page.Width - 32, 22),
            Location = new Point(18, y),
            TextAlign = ContentAlignment.MiddleLeft,
        };
        page.Controls.Add(lbl);
        return y + 26;
    }

    private int AddToggle(Panel page, string title, string desc, int y, Func<bool> get, Action<bool> set, Action<bool>? after = null)
    {
        var row = new ToggleRow(title, desc, get(), checkedNow =>
        {
            set(checkedNow);
            after?.Invoke(checkedNow);
            SaveAndNotify();
        })
        {
            Location = new Point(12, y),
            Size = new Size(page.Width - 24, RowH),
        };
        page.Controls.Add(row);
        return y + RowStep;
    }

    private int AddSkinChoice(Panel page, int y)
    {
        var row = new Panel
        {
            Location = new Point(12, y),
            Size = new Size(page.Width - 24, RowH),
            BackColor = Color.FromArgb(200, 255, 255, 255),
        };
        var title = new Label
        {
            Text = "皮肤方案",
            Font = _sectionFont,
            ForeColor = TitleColor,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(14, 2),
        };
        var desc = new Label
        {
            Text = "设置候选窗、悬浮条和状态气泡的配色",
            Font = _noteFont,
            ForeColor = DescColor,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(14, 25),
        };
        var combo = new ComboBox
        {
            Font = _infoFont,
            DropDownStyle = ComboBoxStyle.DropDownList,
            FlatStyle = FlatStyle.Flat,
            Location = new Point(row.Width - 166, 10),
            Size = new Size(150, 28),
        };
        combo.Items.AddRange(_skinNames);
        combo.SelectedIndex = Math.Clamp(_settings.SkinId, 0, Math.Max(0, _skinNames.Length - 1));
        combo.SelectedIndexChanged += (_, _) =>
        {
            if (combo.SelectedIndex < 0 || combo.SelectedIndex == _settings.SkinId) return;
            _settings.SkinId = combo.SelectedIndex;
            SaveAndNotify();
        };
        row.Controls.Add(title);
        row.Controls.Add(desc);
        row.Controls.Add(combo);
        page.Controls.Add(row);
        return y + RowStep;
    }

    private int AddChoice(Panel page, string title, string desc, string[] options, int selected, int y, Action<int> onPick)
    {
        var row = new ChoiceRow(title, desc, options, selected, idx =>
        {
            onPick(idx);
            SaveAndNotify();
        })
        {
            Location = new Point(12, y),
            Size = new Size(page.Width - 24, RowH),
        };
        page.Controls.Add(row);
        return y + RowStep;
    }

    private void SaveAndNotify()
    {
        _settings.Save(_settingsPath);
        _onChanged();
    }

    private void ClearUserLibrary()
    {
        int before = _userWordCount();
        _clearUserAction();
        int after = _userWordCount();
        if (_userCountLabel != null)
            _userCountLabel.Text = after == 0
                ? $"已学词条：0 条（刚刚清空了 {before} 条学习记录）"
                : $"已学词条：{after} 条（已清空 {before} 条学习记录）";
    }

    private void ResetAll()
    {
        CloseCellEditor();
        _settings.ResetToDefaults();
        AutoStartHelper.Set(false);
        _settings.AutoStart = AutoStartHelper.IsEnabled();
        _settings.Save(_settingsPath);
        _onStatusBarChanged(_settings.ShowStatusBar);
        BuildPages();
        ShowPage(_activePage);
        _onChanged();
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


    protected override bool ShowWithoutActivation => false;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ClassStyle |= 0x00020000 /* CS_DROPSHADOW */;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        using var path = Rounded(new Rectangle(0, 0, Width, Height), Radius);
        var old = Region;
        Region = new Region(path);
        old?.Dispose();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        using (var bg = new LinearGradientBrush(new Rectangle(0, 0, Width + 1, Height + 1),
                   Color.FromArgb(255, 240, 248), Color.FromArgb(235, 228, 255), 55f))
        {
            g.FillRectangle(bg, ClientRectangle);
        }
        using (var sb = new SolidBrush(Color.FromArgb(150, 255, 255, 255)))
        {
            g.FillRectangle(sb, 1, HeaderH, SidebarW, Height - HeaderH - 1);
        }
        using (var sep = new Pen(Color.FromArgb(70, 200, 170, 240), 1f))
        {
            g.DrawLine(sep, SidebarW + 1, HeaderH, SidebarW + 1, Height - FooterH);
            g.DrawLine(sep, SidebarW + 4, Height - FooterH, Width - 12, Height - FooterH);
        }

        using (var head = new LinearGradientBrush(new Rectangle(0, 0, Width + 1, 62),
                   Color.FromArgb(255, 130, 190), Color.FromArgb(170, 140, 250), 15f))
        using (var hp = Rounded(new Rectangle(-20, -40, Width + 40, 102), 30))
        {
            g.FillPath(head, hp);
        }
        DrawSparkle(g, Width - 92, 28, 5f, Color.FromArgb(190, 255, 255, 255));
        DrawSparkle(g, 300, 18, 3.5f, Color.FromArgb(150, 255, 255, 255));

        if (_avatar != null)
        {
            var dst = new Rectangle(20, 12, 38, 38);
            using var clip = new GraphicsPath();
            clip.AddEllipse(dst);
            var saved = g.Save();
            g.SetClip(clip, CombineMode.Intersect);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(_avatar, dst);
            g.Restore(saved);
            using var ring = new Pen(Color.FromArgb(240, 255, 255, 255), 2f);
            g.DrawEllipse(ring, dst);
        }
        using (var tb = new SolidBrush(Color.White))
        {
            g.DrawString("萌拼输入法 · 设置", _titleFont, tb, 68, 17);
        }

        if (_closeHover)
        {
            using var cb = new SolidBrush(Color.FromArgb(80, 255, 255, 255));
            g.FillEllipse(cb, _closeRect);
        }
        using (var pen = new Pen(Color.White, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            int cx = _closeRect.X + _closeRect.Width / 2, cy = _closeRect.Y + _closeRect.Height / 2;
            g.DrawLine(pen, cx - 6, cy - 6, cx + 6, cy + 6);
            g.DrawLine(pen, cx + 6, cy - 6, cx - 6, cy + 6);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        bool hover = _closeRect.Contains(e.Location);
        if (hover != _closeHover) { _closeHover = hover; Invalidate(_closeRect); }
        if (_pressed)
        {
            var cur = Cursor.Position;
            if (!_moved && Math.Abs(cur.X - _downScreen.X) + Math.Abs(cur.Y - _downScreen.Y) > 4) _moved = true;
            if (_moved) Location = new Point(cur.X - _dragOffset.X, cur.Y - _dragOffset.Y);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        if (_closeRect.Contains(e.Location))
        {
            _closeArmed = true;
            return;
        }
        if (e.Y < HeaderH)
        {
            _pressed = true;
            _moved = false;
            _downScreen = Cursor.Position;
            _dragOffset = new Point(Cursor.Position.X - Left, Cursor.Position.Y - Top);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        if (_closeArmed)
        {
            _closeArmed = false;
            if (_closeRect.Contains(e.Location)) Close();
            return;
        }
        if (_pressed)
        {
            _pressed = false;
            if (!_moved && _closeRect.Contains(e.Location)) Close();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode != Keys.Escape) return;
        if (_cellEditor != null)
        {
            CloseCellEditor();
            e.Handled = true;
            e.SuppressKeyPress = true;
            return;
        }
        Close();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _titleFont.Dispose();
            _sectionFont.Dispose();
            _hintFont.Dispose();
            _noteFont.Dispose();
            _infoFont.Dispose();
            _avatar?.Dispose();
        }
        base.Dispose(disposing);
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

    private static GraphicsPath Rounded(Rectangle bounds, int radius)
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


    private sealed class NavButton : Control
    {
        private readonly Action _onClick;
        private readonly Font _font = new("Microsoft YaHei UI", 10.5f, FontStyle.Bold, GraphicsUnit.Point);
        private bool _active;
        private bool _hover;

        public NavButton(string text, Action onClick)
        {
            Text = text;
            _onClick = onClick;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            TabStop = false;
        }

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool Active
        {
            get => _active;
            set { if (_active != value) { _active = value; Invalidate(); } }
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left) _onClick();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using var path = Rounded(rect, 14);
            if (_active)
            {
                using var grad = new LinearGradientBrush(new Rectangle(rect.X - 1, rect.Y - 1, rect.Width + 2, rect.Height + 2),
                    Color.FromArgb(255, 122, 180), Color.FromArgb(167, 139, 250), 15f);
                g.FillPath(grad, path);
            }
            else if (_hover)
            {
                using var hb = new SolidBrush(Color.FromArgb(150, 255, 255, 255));
                g.FillPath(hb, path);
            }
            using var fb = new SolidBrush(_active ? Color.White : Color.FromArgb(118, 82, 168));
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(Text, _font, fb, new RectangleF(0, -1, Width, Height), sf);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _font.Dispose();
            base.Dispose(disposing);
        }
    }


    private sealed class ToggleRow : Control
    {
        private readonly string _title;
        private readonly string _desc;
        private readonly Action<bool> _onToggle;
        private readonly Font _titleFont = new("Microsoft YaHei UI", 10.5f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _descFont = new("Microsoft YaHei UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point);
        private bool _checked;
        private bool _hover;

        public ToggleRow(string title, string desc, bool initial, Action<bool> onToggle)
        {
            _title = title;
            _desc = desc;
            _checked = initial;
            _onToggle = onToggle;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            TabStop = false;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            _checked = !_checked;
            Invalidate();
            _onToggle(_checked);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            var card = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Rounded(card, 12))
            {
                using var bg = new SolidBrush(_hover ? Color.FromArgb(250, 255, 255, 255) : Color.FromArgb(200, 255, 255, 255));
                g.FillPath(bg, path);
                using var pen = new Pen(_checked ? Color.FromArgb(120, 255, 160, 215) : Color.FromArgb(70, 190, 160, 230), 1.5f);
                g.DrawPath(pen, path);
            }

            using (var tb = new SolidBrush(TitleColor))
            {
                g.DrawString(_title, _titleFont, tb, 14, 3);
            }
            using (var db = new SolidBrush(DescColor))
            {
                using var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
                g.DrawString(_desc, _descFont, db, new RectangleF(14, 24, Width - 78, 18), sf);
            }

            int sw = 42, sh = 22;
            var pill = new Rectangle(Width - sw - 12, (Height - sh) / 2, sw, sh);
            using (var pillPath = Rounded(pill, sh / 2))
            {
                if (_checked)
                {
                    using var grad = new LinearGradientBrush(new Rectangle(pill.X - 1, pill.Y - 1, pill.Width + 2, pill.Height + 2),
                        Color.FromArgb(255, 122, 180), Color.FromArgb(167, 139, 250), 20f);
                    g.FillPath(grad, pillPath);
                }
                else
                {
                    using var off = new SolidBrush(Color.FromArgb(216, 206, 232));
                    g.FillPath(off, pillPath);
                }
            }
            int knob = sh - 6;
            int kx = _checked ? pill.Right - knob - 3 : pill.X + 3;
            using (var kb = new SolidBrush(Color.White))
            {
                g.FillEllipse(kb, kx, pill.Y + 3, knob, knob);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _titleFont.Dispose();
                _descFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }


    private sealed class ChoiceRow : Control
    {
        private readonly string _title;
        private readonly string _desc;
        private readonly string[] _options;
        private readonly Action<int> _onPick;
        private readonly Font _titleFont = new("Microsoft YaHei UI", 10.5f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _descFont = new("Microsoft YaHei UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _optFont = new("Microsoft YaHei UI", 9f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly List<Rectangle> _pills = new();
        private int _selected;
        private int _hover = -1;

        public ChoiceRow(string title, string desc, string[] options, int selected, Action<int> onPick)
        {
            _title = title;
            _desc = desc;
            _options = options;
            _selected = Math.Clamp(selected, 0, Math.Max(0, options.Length - 1));
            _onPick = onPick;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            TabStop = false;
        }

        private static int PillWidth(string text, Font font)
        {
            var size = TextRenderer.MeasureText(text, font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
            return Math.Max(38, size.Width + 18);
        }

        private void LayoutPills()
        {
            _pills.Clear();
            int total = 0;
            for (int i = 0; i < _options.Length; i++)
            {
                total += PillWidth(_options[i], _optFont);
                if (i > 0) total += 6;
            }
            int x = Width - 12 - total;
            int pillH = 24;
            int y = (Height - pillH) / 2;
            for (int i = 0; i < _options.Length; i++)
            {
                int w = PillWidth(_options[i], _optFont);
                _pills.Add(new Rectangle(x, y, w, pillH));
                x += w + 6;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            LayoutPills();
            int hit = -1;
            for (int i = 0; i < _pills.Count; i++)
                if (_pills[i].Contains(e.Location)) { hit = i; break; }
            if (hit != _hover) { _hover = hit; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != -1) { _hover = -1; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            LayoutPills();
            for (int i = 0; i < _pills.Count; i++)
            {
                if (!_pills[i].Contains(e.Location)) continue;
                if (i != _selected)
                {
                    _selected = i;
                    Invalidate();
                    _onPick(i);
                }
                break;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            var card = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Rounded(card, 12))
            {
                using var bg = new SolidBrush(Color.FromArgb(200, 255, 255, 255));
                g.FillPath(bg, path);
                using var pen = new Pen(Color.FromArgb(80, 200, 170, 235), 1.5f);
                g.DrawPath(pen, path);
            }

            LayoutPills();
            int optionsLeft = _pills.Count > 0 ? _pills[0].X : Width;

            using (var tb = new SolidBrush(TitleColor))
            {
                g.DrawString(_title, _titleFont, tb, 14, 3);
            }
            using (var db = new SolidBrush(DescColor))
            {
                using var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
                g.DrawString(_desc, _descFont, db, new RectangleF(14, 24, Math.Max(60, optionsLeft - 24), 18), sf);
            }

            using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            for (int i = 0; i < _pills.Count; i++)
            {
                var r = _pills[i];
                bool sel = i == _selected;
                bool hov = i == _hover;
                using (var pillPath = Rounded(r, 12))
                {
                    if (sel)
                    {
                        using var grad = new LinearGradientBrush(new Rectangle(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2),
                            Color.FromArgb(255, 122, 180), Color.FromArgb(167, 139, 250), 15f);
                        g.FillPath(grad, pillPath);
                    }
                    else
                    {
                        using var fill = new SolidBrush(hov ? Color.FromArgb(255, 236, 246) : Color.White);
                        g.FillPath(fill, pillPath);
                        using var pen = new Pen(Color.FromArgb(150, 200, 170, 235), 1.2f);
                        g.DrawPath(pen, pillPath);
                    }
                }
                using var fb = new SolidBrush(sel ? Color.White : Color.FromArgb(122, 76, 176));
                g.DrawString(_options[i], _optFont, fb, new RectangleF(r.X, r.Y - 1, r.Width, r.Height), center);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _titleFont.Dispose();
                _descFont.Dispose();
                _optFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }


    private sealed class PillButton : Control
    {
        private readonly Color _back;
        private readonly Color _fore;
        private readonly Action _onClick;
        private readonly Font _font = new("Microsoft YaHei UI", 9.5f, FontStyle.Bold, GraphicsUnit.Point);
        private bool _hover;
        private bool _down;

        public PillButton(string text, Color back, Color fore, Action onClick)
        {
            Text = text;
            _back = back;
            _fore = fore;
            _onClick = onClick;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            TabStop = false;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            bool click = _down && e.Button == MouseButtons.Left;
            _down = false;
            Invalidate();
            if (click) _onClick();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            Color back = _back;
            if (_down) back = ControlPaint.Dark(_back, 0.08f);
            else if (_hover) back = ControlPaint.Light(_back, 0.35f);
            using (var b = new SolidBrush(back))
            using (var path = Rounded(new Rectangle(0, 0, Width - 1, Height - 1), Height / 2))
            {
                g.FillPath(b, path);
            }
            using var fb = new SolidBrush(_fore);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(Text, _font, fb, new RectangleF(0, -1, Width, Height), sf);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _font.Dispose();
            base.Dispose(disposing);
        }
    }
}