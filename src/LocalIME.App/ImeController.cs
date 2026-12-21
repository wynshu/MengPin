using System.Drawing;
using System.Windows.Forms;
using LocalIME.Core;

namespace LocalIME.App;

internal sealed class ImeController : IDisposable
{
    private readonly PinyinEngine _engine;
    private readonly CandidateForm _form;
    private readonly ModeHintForm _hint = new();
    private readonly KeyboardHook _hook;
    private bool _shiftTapPossible;
    private bool _shiftIsDown;
    private IntPtr _composeWindow;
    private bool _disposed;

    private readonly List<Candidate> _assoc = new();
    private string _assocWord = "";
    private int _assocIndex = -1;

    public bool ChineseMode { get; private set; } = true;
    public string BufferForDebug => _engine.Buffer;
    public event Action? ModeChanged;

    public Action? SettingsDirty { get; set; }

    public ImeController(PinyinEngine engine, CandidateForm form)
    {
        _engine = engine;
        _form = form;
        _form.CandidateClicked += OnCandidateClicked;
        _form.SyllableClicked += OnSyllableClicked;
        ChineseMode = !engine.Settings.StartEnglish;
        _hook = new KeyboardHook(this);
        if (!_hook.Install()) throw new InvalidOperationException("无法安装全局键盘钩子");
    }

    public void SetSkin(int id) => _hint.SetSkin(id);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _hook.Dispose();
        _hint.Close();
        _hint.Dispose();
        _form.Close();
        _form.Dispose();
    }

    public void ToggleMode()
    {
        if (_engine.IsComposing)
        {
            if (_engine.Settings.CommitRawOnToggle) CommitRawInput();
            else CancelComposition();
        }
        ClearAssoc();
        ChineseMode = !ChineseMode;
        _hint.ShowHint(ChineseMode, CaretLocator.GetAnchorPoint());
        ModeChanged?.Invoke();
    }

    public void ClearUserLearning() => _engine.ClearUserLearning();

    // 鼠标点击：点在候选窗内交给候选窗，点在别处则取消未上屏的拼音并记住点击位置
    public void HandleMouseDown(Point screenPoint)
    {
        if (_disposed) return;
        bool inside = _form.ContainsScreenPoint(screenPoint);
        if (Log.Enabled) Log.Write($"MouseDown pt={screenPoint.X},{screenPoint.Y} insideForm={inside} composing={_engine.IsComposing}");
        if (inside) return;
        if (_engine.IsComposing) CancelComposition();
        ClearAssoc();
        CaretLocator.RecordClick(screenPoint);
    }

    private void OnCandidateClicked(int absoluteIndex)
    {
        if (_assoc.Count > 0) CommitAssocIndex(absoluteIndex);
        else CommitIndex(absoluteIndex);
    }

    private void OnSyllableClicked(int index)
    {
        if (!_engine.IsComposing) return;
        if (_engine.FocusSyllable(index)) UpdateView();
    }

    public bool HandleKeyDown(int vk, bool ctrl, bool alt, bool shift, bool win)
    {
        if (_disposed) return false;

        if (_engine.IsComposing && _composeWindow != IntPtr.Zero
            && NativeMethods.GetForegroundWindow() != _composeWindow)
        {
            CancelComposition();
        }

        if (IsShiftKey(vk))
        {
            _shiftIsDown = true;
            bool clean = !(ctrl || alt || win);
            _shiftTapPossible = clean && _engine.Settings.ShiftToggle;
            return false;
        }

        _shiftTapPossible = false;

        if (vk == 0xBE && ctrl && !alt && !win)
        {
            if (ChineseMode && _engine.Settings.CtrlDotPunct)
            {
                _engine.Settings.ChinesePunct = !_engine.Settings.ChinesePunct;
                SettingsDirty?.Invoke();
                return true;
            }
            return false;
        }

        if (ctrl || alt || win)
        {
            ClearAssoc();
            return false;
        }

        if (_assoc.Count > 0 && HandleAssocKey(vk))
        {
            return true;
        }

        if (!ChineseMode)
        {
            if (IsCjkForegroundLayout() && TryGetPrintableChar(vk, shift, out char enChar))
            {
                _engine.NoteCommitted(enChar.ToString());
                NativeMethods.SendUnicode(enChar.ToString());
                return true;
            }
            return false;
        }

        if (_engine.IsVMode && TryGetVModeChar(vk, shift, out char vChar))
        {
            _composeWindow = NativeMethods.GetForegroundWindow();
            _engine.Append(vChar);
            UpdateView();
            return true;
        }

        if (_engine.IsComposing && HandleCompositionKey(vk))
        {
            return true;
        }

        if (shift && IsLetterVk(vk))
        {
            CancelComposition();
            if (TryGetPrintableChar(vk, true, out char upper))
            {
                _engine.NoteCommitted(upper.ToString());
                NativeMethods.SendUnicode(upper.ToString());
                return true;
            }
            return false;
        }

        if (IsLetterVk(vk))
        {
            if ((NativeMethods.GetKeyState(NativeMethods.VK_CAPITAL) & 1) != 0)
            {
                CancelComposition();
                if (TryGetPrintableChar(vk, shift, out char cap))
                {
                    _engine.NoteCommitted(cap.ToString());
                    NativeMethods.SendUnicode(cap.ToString());
                    return true;
                }
                return false;
            }
            char ch = (char)('a' + (vk - 0x41));
            _composeWindow = NativeMethods.GetForegroundWindow();
            _engine.Append(ch);
            UpdateView();
            return true;
        }

        if (_engine.Settings.ChinesePunct)
        {
            if (_engine.Settings.PunctPair && TryMapPairedPunctuation(vk, shift, out string open, out string close))
            {
                if (_engine.IsComposing)
                {
                    CommitSelectedOrRaw();
                    ClearAssoc(); // 插标点时清除联想
                }
                _engine.NoteCommitted(open);
                NativeMethods.SendUnicode(open + close);
                NativeMethods.SendVirtualKey(0x25); // VK_LEFT
                return true;
            }
            if (TryMapPunctuation(vk, shift, out char punct))
            {
                if (_engine.IsComposing) CommitSelectedOrRaw();
                _engine.NoteCommitted(punct.ToString());
                NativeMethods.SendUnicode(punct.ToString());
                return true;
            }
        }

        return false;
    }

    public void HandleKeyUp(int vk)
    {
        if (!IsShiftKey(vk)) return;
        if (_shiftTapPossible && _shiftIsDown)
        {
            bool mouseDown = (NativeMethods.GetAsyncKeyState(0x01) & 0x8000) != 0
                          || (NativeMethods.GetAsyncKeyState(0x02) & 0x8000) != 0;
            if (!mouseDown) ToggleMode();
        }
        _shiftTapPossible = false;
        _shiftIsDown = false;
    }


    private void ShowAssocFor(string text)
    {
        if (!_engine.Settings.Assoc)
        {
            ClearAssoc();
            return;
        }
        var list = _engine.Associate(text, 20);
        if (list.Count == 0)
        {
            ClearAssoc();
            return;
        }
        _assoc.Clear();
        _assoc.AddRange(list);
        _assocWord = text;
        _assocIndex = 0;
        UpdateAssocView();
    }

    private Point GetAnchor()
    {
        if (_engine.Settings.FollowCaret) return CaretLocator.GetAnchorPoint();
        var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
        return new Point(wa.Right - 240, wa.Bottom - 110);
    }

    private void SyncFormOptions()
    {
        _form.PageSize = _engine.PageSize;
        _form.Traditional = _engine.Settings.Traditional;
    }

    private string CommitText(string simplified)
        => _engine.Settings.Traditional ? TradConverter.Convert(simplified) : simplified;

    private void UpdateAssocView()
    {
        SyncFormOptions();
        _form.ShowView($"「{_assocWord}」的联想词", _assoc, _assocIndex / _engine.PageSize, _assocIndex, GetAnchor(), assoc: true);
    }

    private void ClearAssoc()
    {
        if (_assoc.Count == 0) return;
        _assoc.Clear();
        _assocIndex = -1;
        _assocWord = "";
        _form.HideView();
    }

    private void CommitAssocIndex(int abs)
    {
        if (abs < 0 || abs >= _assoc.Count) return;
        var c = _assoc[abs];
        _assoc.Clear();
        _assocIndex = -1;
        _form.HideView();
        _engine.Learn(c);
        _engine.NoteCommitted(c.Text);
        NativeMethods.SendUnicode(CommitText(c.Text));
        ShowAssocFor(c.Text);
    }

    private void MoveAssocPage(int delta)
    {
        int ps = _engine.PageSize;
        int pc = (_assoc.Count + ps - 1) / ps;
        int p = _assocIndex / ps + delta;
        if (p < 0) p = pc - 1;
        if (p >= pc) p = 0;
        _assocIndex = Math.Min(p * ps, _assoc.Count - 1);
        UpdateAssocView();
    }

    private bool HandleAssocKey(int vk)
    {
        switch (vk)
        {
            case 0x1B: // Esc：关闭联想
            case 0x08: // Backspace：只关联想，不删已上屏的字
                ClearAssoc();
                return true;
            case 0x20: // 空格
            case 0x0D: // 回车
                CommitAssocIndex(_assocIndex >= 0 ? _assocIndex : 0);
                return true;
            case 0x25: // ←
                _assocIndex = _assocIndex <= 0 ? _assoc.Count - 1 : _assocIndex - 1;
                UpdateAssocView();
                return true;
            case 0x27: // →
                _assocIndex = (_assocIndex + 1) % _assoc.Count;
                UpdateAssocView();
                return true;
            case 0x26: // ↑
            case 0x21: // PageUp
            case 0xBD: // -
                MoveAssocPage(-1);
                return true;
            case 0x28: // ↓
            case 0x22: // PageDown
            case 0xBB: // =
                MoveAssocPage(+1);
                return true;
        }

        int num = VkToNumber(vk);
        int assocPs = _engine.PageSize;
        if (num >= 1 && num <= assocPs)
        {
            int abs = (_assocIndex / assocPs) * assocPs + (num - 1);
            if (abs < _assoc.Count) CommitAssocIndex(abs);
            return true;
        }
        bool isInputKey = IsLetterVk(vk) || (vk >= 0x30 && vk <= 0x39) || (vk >= 0x60 && vk <= 0x6F)
                       || (vk >= 0xBA && vk <= 0xC0) || (vk >= 0xDB && vk <= 0xDF) || vk == 0x09;
        if (isInputKey) ClearAssoc();
        return false;
    }


    private bool HandleCompositionKey(int vk)
    {
        switch (vk)
        {
            case 0x08: // Backspace
                _engine.Backspace();
                if (_engine.IsComposing) UpdateView();
                else _form.HideView();
                return true;
            case 0x1B: // Esc：点选了音节时先退出音节点选
                if (_engine.HasSyllableFocus)
                {
                    _engine.EndSyllableFocus();
                    UpdateView();
                }
                else
                {
                    CancelComposition();
                }
                return true;
            case 0x09: // Tab：先提交当前候选，Tab 本身照常传给目标窗口
                CommitSelectedOrRaw();
                return false;
            case 0x0D: // Enter：点选音节时提交该字，否则把拼音原文当英文上屏
                if (_engine.HasSyllableFocus) CommitSelectedOrRaw();
                else CommitRawInput();
                return true;
            case 0x20: // Space：提交首选；没有候选的纯字母串按英文上屏并补空格
                if (_engine.Candidates.Count == 0 && IsAsciiWord(_engine.Buffer))
                {
                    CommitRawInput(appendSpace: true);
                    return true;
                }
                CommitSelectedOrRaw();
                return true;
            case 0x25: // ←
                _engine.MoveSelection(-1);
                UpdateView();
                return true;
            case 0x27: // →
                _engine.MoveSelection(+1);
                UpdateView();
                return true;
            case 0x26: // ↑
            case 0x21: // PageUp
                _engine.MovePage(-1);
                UpdateView();
                return true;
            case 0x28: // ↓
            case 0x22: // PageDown
                _engine.MovePage(+1);
                UpdateView();
                return true;
            case 0xBD: // -
                _engine.MovePage(-1);
                UpdateView();
                return true;
            case 0xBB: // =
                _engine.MovePage(+1);
                UpdateView();
                return true;
            case 0xDE: // ' 分隔符：忽略
                return true;
        }

        int num = VkToNumber(vk);
        if (num >= 0)
        {
            int ps = _engine.PageSize;
            if (num >= 1 && num <= ps)
            {
                int abs = _engine.PageStart + (num - 1);
                if (abs < _engine.Candidates.Count) CommitIndex(abs);
            }
            return true;
        }
        return false;
    }

    private void UpdateView()
    {
        if (!_engine.IsComposing)
        {
            _form.HideView();
            return;
        }
        SyncFormOptions();
        _form.ShowView(_engine.DisplayBuffer, _engine.Candidates, _engine.Page, _engine.SelectedIndex, GetAnchor(),
                       syllables: _engine.HeaderSyllables(), focusSyllable: _engine.FocusedSyllable);
    }

    private void CommitIndex(int index)
    {
        var c = _engine.Commit(index);
        if (c != null)
        {
            _form.HideView();
            NativeMethods.SendUnicode(CommitText(c.Text));
            ShowAssocFor(c.Text);
        }
        else if (_engine.IsComposing)
        {
            UpdateView();
        }
        else
        {
            _form.HideView();
        }
    }

    private void CommitSelectedOrRaw()
    {
        if (_engine.Candidates.Count > 0 && _engine.SelectedIndex >= 0)
        {
            var c = _engine.CommitSelected();
            if (c != null)
            {
                _form.HideView();
                NativeMethods.SendUnicode(CommitText(c.Text));
                ShowAssocFor(c.Text);
            }
            else if (_engine.IsComposing)
            {
                UpdateView();
            }
            else
            {
                _form.HideView();
            }
        }
        else
        {
            CommitRawInput();
        }
    }

    private void CommitRawInput(bool appendSpace = false)
    {
        string raw = _engine.CommitRaw();
        _form.HideView();
        if (raw.Length > 0) NativeMethods.SendUnicode(appendSpace ? raw + " " : raw);
    }

    private static bool IsAsciiWord(string s)
    {
        if (s.Length < 2) return false;
        for (int i = 0; i < s.Length; i++)
            if (s[i] is not (>= 'a' and <= 'z')) return false;
        return true;
    }

    private void CancelComposition()
    {
        _engine.Cancel();
        _form.HideView();
    }

    private static bool TryGetVModeChar(int vk, bool shift, out char ch)
    {
        ch = '\0';
        if (vk is >= 0x30 and <= 0x39)
        {
            if (!shift) { ch = (char)vk; return true; }
            if (vk == 0x39) { ch = '('; return true; }
            if (vk == 0x30) { ch = ')'; return true; }
            if (vk == 0x35) { ch = '%'; return true; }
            if (vk == 0x38) { ch = '*'; return true; }
            if (vk == 0x32) { ch = '@'; return true; }
            return false;
        }
        if (vk is >= 0x60 and <= 0x69) { ch = (char)('0' + vk - 0x60); return true; }
        switch (vk)
        {
            case 0x6A: ch = '*'; return true;
            case 0x6B: ch = '+'; return true;
            case 0x6D: ch = '-'; return true;
            case 0x6E: ch = '.'; return true;
            case 0x6F: ch = '/'; return true;
            case 0xBB when shift: ch = '+'; return true;
            case 0xBB when !shift: ch = '='; return true;
            case 0xBD when !shift: ch = '-'; return true;
            case 0xBD when shift: ch = '_'; return true;
            case 0xBE when !shift: ch = '.'; return true;
            case 0xBF when !shift: ch = '/'; return true;
            case 0xBF when shift: ch = '?'; return true;
            case 0xBA when shift: ch = ':'; return true;
            default: return false;
        }
    }

    private static bool IsShiftKey(int vk) => vk == 0xA0 || vk == 0xA1 || vk == NativeMethods.VK_SHIFT;
    private static bool IsCtrlKey(int vk) => vk == 0x11 || vk == 0xA2 || vk == 0xA3;
    private static bool IsLetterVk(int vk) => vk >= 0x41 && vk <= 0x5A;

    private static bool IsCjkForegroundLayout()
    {
        int primary = (int)(ForegroundLayout().ToInt64() & 0xFFFF) & 0x3FF;
        return primary == 0x04 || primary == 0x11 || primary == 0x12;
    }

    private static IntPtr ForegroundLayout()
    {
        IntPtr fg = NativeMethods.GetForegroundWindow();
        uint tid = fg != IntPtr.Zero ? NativeMethods.GetWindowThreadProcessId(fg, out _) : 0;
        return tid != 0 ? NativeMethods.GetKeyboardLayout(tid) : NativeMethods.GetKeyboardLayout(0);
    }

    private static bool TryGetPrintableChar(int vk, bool shift, out char ch)
    {
        ch = '\0';
        bool candidate = vk == 0x20 || (vk >= 0x30 && vk <= 0x39) || IsLetterVk(vk)
                      || (vk >= 0x60 && vk <= 0x6F) || (vk >= 0xBA && vk <= 0xC0)
                      || (vk >= 0xDB && vk <= 0xDF);
        if (!candidate) return false;

        IntPtr hkl = ForegroundLayout();
        var state = new byte[256];
        if (shift) state[0x10] = 0x80;                    // VK_SHIFT
        if ((NativeMethods.GetKeyState(NativeMethods.VK_CAPITAL) & 1) != 0) state[0x14] = 0x01;
        uint scan = NativeMethods.MapVirtualKeyExW((uint)vk, 0, hkl);
        var buf = new char[8];
        int r = NativeMethods.ToUnicodeEx((uint)vk, scan, state, buf, buf.Length, 0, hkl);
        if (r == 1 && buf[0] >= 0x20 && buf[0] != 0x7F)
        {
            ch = buf[0];
            return true;
        }
        return false;
    }

    private static int VkToNumber(int vk)
    {
        if (vk >= 0x31 && vk <= 0x39) return vk - 0x30;      // 主键盘 1-9
        if (vk == 0x30) return 0;                            // 主键盘 0
        if (vk >= 0x61 && vk <= 0x69) return vk - 0x60;      // 小键盘 1-9
        if (vk == 0x60) return 0;                            // 小键盘 0
        return -1;
    }

    private static bool TryMapPunctuation(int vk, bool shift, out char ch)
    {
        switch (vk)
        {
            case 0xBC: ch = shift ? '《' : '，'; return true; // , <
            case 0xBE: ch = shift ? '》' : '。'; return true; // . >
            case 0xBF: ch = shift ? '？' : '、'; return true; // / ?
            case 0xBA: ch = shift ? '：' : '；'; return true; // ; :
            case 0xDB: ch = shift ? '\0' : '【'; return !shift; // [
            case 0xDD: ch = shift ? '\0' : '】'; return !shift; // ]
            case 0xDC: ch = shift ? '\0' : '、'; return !shift; // backslash
            default: ch = '\0'; return false;
        }
    }

    private static bool TryMapPairedPunctuation(int vk, bool shift, out string open, out string close)
    {
        switch (vk)
        {
            case 0xDB when !shift: open = "【"; close = "】"; return true; // [
            case 0x39 when shift: open = "（"; close = "）"; return true;  // Shift+9 = (
            case 0xDE when shift: open = "“"; close = "”"; return true;  // Shift+' = "
            default: open = ""; close = ""; return false;
        }
    }
}