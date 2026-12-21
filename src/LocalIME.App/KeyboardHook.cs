using System.Runtime.InteropServices;

namespace LocalIME.App;

internal sealed class KeyboardHook : IDisposable
{
    private readonly ImeController _controller;
    private readonly NativeMethods.LowLevelKeyboardProc _proc; // 防止被 GC
    private readonly NativeMethods.LowLevelMouseProc _mouseProc;
    private IntPtr _hookId = IntPtr.Zero;
    private IntPtr _mouseHookId = IntPtr.Zero;
    private readonly HashSet<int> _swallowed = new();

    private bool _ctrlDown;
    private bool _altDown;
    private bool _shiftDown;
    private bool _winDown;
    private static readonly bool DebugOn = Environment.GetEnvironmentVariable("LOCALIME_DEBUG") == "1";

    public KeyboardHook(ImeController controller)
    {
        _controller = controller;
        _proc = HookProc;
        _mouseProc = MouseProc;
    }

    public bool Install()
    {
        IntPtr hMod = NativeMethods.GetModuleHandleW(null);
        _hookId = NativeMethods.SetWindowsHookExW(NativeMethods.WH_KEYBOARD_LL, _proc, hMod, 0);
        if (_hookId == IntPtr.Zero) return false;
        _mouseHookId = NativeMethods.SetWindowsHookExMouse(NativeMethods.WH_MOUSE_LL, _mouseProc, hMod, 0);
        return _mouseHookId != IntPtr.Zero;
    }

    // 鼠标按下时通知控制器：用于关闭旧候选并记录点击位置
    private IntPtr MouseProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            int msg = wParam.ToInt32();
            if (msg == NativeMethods.WM_LBUTTONDOWN || msg == NativeMethods.WM_RBUTTONDOWN || msg == NativeMethods.WM_MBUTTONDOWN)
            {
                var info = Marshal.PtrToStructure<NativeMethods.MSLLHOOKSTRUCT>(lParam);
                try
                {
                    _controller.HandleMouseDown(new System.Drawing.Point(info.pt.X, info.pt.Y));
                }
                catch
                {
                }
            }
        }
        return NativeMethods.CallNextHookEx(_mouseHookId, nCode, wParam, lParam);
    }

    private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var info = Marshal.PtrToStructure<NativeMethods.KBDLLHOOKSTRUCT>(lParam);
            if (info.vkCode != 0)
            {
                int msg = wParam.ToInt32();
                int vk = (int)info.vkCode;
                bool isKeyDown = msg == NativeMethods.WM_KEYDOWN || msg == NativeMethods.WM_SYSKEYDOWN;
                bool isKeyUp = msg == NativeMethods.WM_KEYUP || msg == NativeMethods.WM_SYSKEYUP;

                if (isKeyDown || isKeyUp)
                {
                    if (IsCtrlVk(vk)) _ctrlDown = isKeyDown;
                    if (IsAltVk(vk)) _altDown = isKeyDown;
                    if (IsShiftVk(vk)) _shiftDown = isKeyDown;
                    if (IsWinVk(vk)) _winDown = isKeyDown;
                }

                if (isKeyDown)
                {
                    bool ctrl = _ctrlDown || AsyncDown(0x11) || AsyncDown(0xA2) || AsyncDown(0xA3);
                    bool alt = _altDown || AsyncDown(0x12) || AsyncDown(0xA4) || AsyncDown(0xA5);
                    bool shift = _shiftDown || AsyncDown(0x10) || AsyncDown(0xA0) || AsyncDown(0xA1);
                    bool win = _winDown || AsyncDown(0x5B) || AsyncDown(0x5C);
                    bool swallow;
                    try
                    {
                        swallow = _controller.HandleKeyDown(vk, ctrl, alt, shift, win);
                    }
                    catch
                    {
                        swallow = false;
                    }
                    if (DebugOn) Log.Write($"DOWN vk=0x{vk:X2} ctrl={ctrl} alt={alt} shift={shift} win={win} swallowed={swallow} mode={( _controller.ChineseMode ? "中" : "英")} buf={_controller.BufferForDebug}");
                    if (swallow)
                    {
                        _swallowed.Add(vk);
                        return (IntPtr)1;
                    }
                }
                else if (isKeyUp)
                {
                    try
                    {
                        _controller.HandleKeyUp(vk);
                    }
                    catch
                    {
                    }
                    bool wasSwallowed = _swallowed.Remove(vk);
                    if (DebugOn) Log.Write($"UP   vk=0x{vk:X2} swallowed={wasSwallowed} mode={(_controller.ChineseMode ? "中" : "英")} buf={_controller.BufferForDebug}");
                    if (wasSwallowed) return (IntPtr)1;
                }
            }
        }
        return NativeMethods.CallNextHookEx(_hookId, nCode, wParam, lParam);
    }

    private static bool AsyncDown(int vk) => (NativeMethods.GetAsyncKeyState(vk) & 0x8000) != 0;
    private static bool IsCtrlVk(int vk) => vk == 0x11 || vk == 0xA2 || vk == 0xA3;
    private static bool IsAltVk(int vk) => vk == 0x12 || vk == 0xA4 || vk == 0xA5;
    private static bool IsShiftVk(int vk) => vk == 0x10 || vk == 0xA0 || vk == 0xA1;
    private static bool IsWinVk(int vk) => vk == 0x5B || vk == 0x5C;

    public void Dispose()
    {
        if (_hookId != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_hookId);
            _hookId = IntPtr.Zero;
        }
        if (_mouseHookId != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_mouseHookId);
            _mouseHookId = IntPtr.Zero;
        }
    }
}