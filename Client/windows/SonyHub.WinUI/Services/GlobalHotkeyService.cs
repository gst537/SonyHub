using System.Runtime.InteropServices;

namespace SonyHub.WinUI.Services;

internal sealed class GlobalHotkeyService : IDisposable
{
    private const int WmHotkey = 0x0312;
    private const int HotkeyCycleAncId = 101;
    private const int HotkeyToggleVoiceId = 102;
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModWin = 0x0008;
    private const uint ModNoRepeat = 0x4000;

    private delegate IntPtr SubclassProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, IntPtr uIdSubclass, IntPtr dwRefData);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("comctl32.dll")]
    private static extern bool SetWindowSubclass(IntPtr hWnd, SubclassProc pfnSubclass, IntPtr uIdSubclass, IntPtr dwRefData);

    [DllImport("comctl32.dll")]
    private static extern bool RemoveWindowSubclass(IntPtr hWnd, SubclassProc pfnSubclass, IntPtr uIdSubclass);

    [DllImport("comctl32.dll")]
    private static extern IntPtr DefSubclassProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    private readonly IntPtr _hwnd;
    private readonly Action _onCycleAnc;
    private readonly Action _onToggleVoice;
    private readonly SubclassProc _subclassProc;
    private bool _installed;

    public GlobalHotkeyService(IntPtr hwnd, Action onCycleAnc, Action onToggleVoice)
    {
        _hwnd = hwnd;
        _onCycleAnc = onCycleAnc;
        _onToggleVoice = onToggleVoice;
        _subclassProc = OnSubclassMessage;
        _installed = SetWindowSubclass(_hwnd, _subclassProc, new IntPtr(1), IntPtr.Zero);
    }

    public (bool CycleAncOk, bool ToggleVoiceOk) Register(string cycleAncShortcut, string toggleVoiceShortcut)
    {
        UnregisterAll();
        bool okA = TryRegister(HotkeyCycleAncId, cycleAncShortcut);
        bool okV = TryRegister(HotkeyToggleVoiceId, toggleVoiceShortcut);
        return (okA, okV);
    }

    private bool TryRegister(int id, string shortcut)
    {
        if (!TryParseShortcut(shortcut, out uint mods, out uint vk)) return false;
        return RegisterHotKey(_hwnd, id, mods | ModNoRepeat, vk);
    }

    public static bool TryParseShortcut(string shortcut, out uint modifiers, out uint virtualKey)
    {
        modifiers = 0;
        virtualKey = 0;
        if (string.IsNullOrWhiteSpace(shortcut)) return false;

        string[] parts = shortcut.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length < 2) return false;

        for (int i = 0; i < parts.Length - 1; i++)
        {
            switch (parts[i].ToLowerInvariant())
            {
                case "ctrl":
                case "control":
                    modifiers |= ModControl;
                    break;
                case "shift":
                    modifiers |= ModShift;
                    break;
                case "alt":
                    modifiers |= ModAlt;
                    break;
                case "win":
                case "windows":
                    modifiers |= ModWin;
                    break;
                default:
                    return false;
            }
        }

        string keyPart = parts[^1].ToUpperInvariant();
        if (keyPart.Length == 1 && keyPart[0] is >= 'A' and <= 'Z' or >= '0' and <= '9')
        {
            virtualKey = keyPart[0];
            return modifiers != 0;
        }
        if (keyPart.StartsWith('F') && int.TryParse(keyPart[1..], out int fn) && fn is >= 1 and <= 12)
        {
            virtualKey = (uint)(0x70 + fn - 1);
            return modifiers != 0;
        }
        return false;
    }

    private IntPtr OnSubclassMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, IntPtr uIdSubclass, IntPtr dwRefData)
    {
        if (msg == WmHotkey)
        {
            int id = wParam.ToInt32();
            if (id == HotkeyCycleAncId) _onCycleAnc();
            else if (id == HotkeyToggleVoiceId) _onToggleVoice();
        }
        return DefSubclassProc(hWnd, msg, wParam, lParam);
    }

    private void UnregisterAll()
    {
        UnregisterHotKey(_hwnd, HotkeyCycleAncId);
        UnregisterHotKey(_hwnd, HotkeyToggleVoiceId);
    }

    public void Dispose()
    {
        UnregisterAll();
        if (_installed)
        {
            RemoveWindowSubclass(_hwnd, _subclassProc, new IntPtr(1));
            _installed = false;
        }
    }
}
