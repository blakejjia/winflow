using System.Runtime.InteropServices;
using System.Text;
using WinFlow.Core.Services;
using WinFlow.Core.TextInsertion;

namespace WinFlow.WindowsInterops.TextInsertion;

public class WindowsTextInjector : ITextInjector
{
    private const uint CF_UNICODETEXT = 13;

    private const int INPUT_KEYBOARD = 1;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    private const ushort VK_CONTROL = 0x11;
    private const ushort VK_V = 0x56;
    private const ushort VK_RETURN = 0x0D;

    private readonly ISettingsProvider? _settingsProvider;

    public WindowsTextInjector()
    {
    }

    private readonly IntPtr _owner;

    public WindowsTextInjector(ISettingsProvider settingsProvider, IntPtr owner)
    {
        _settingsProvider = settingsProvider;
        _owner = owner;
    }

    public async Task<bool> InjectTextAsync(string text, bool pressEnterAfter = false, int restoreDelayMs = 1000, IntPtr? target = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;

        bool preserveClipboard = _settingsProvider?.Current.PreserveClipboard ?? true;

        var window = target ?? GetForegroundWindow();
        bool Ready() => !ct.IsCancellationRequested && window != IntPtr.Zero && GetForegroundWindow() == window
            && !Held(0x10) && !Held(VK_CONTROL) && !Held(0x12) && !Held(0x5B) && !Held(0x5C);
        if (_owner == IntPtr.Zero || !Ready()) return false;
        var snapshot = ClipboardSnapshot.Capture();
        if (snapshot == null || !Ready() || !SetClipboardText(text, snapshot, out var sequence)) return false;

        bool pasted = false;
        try
        {
            await Task.Delay(30, ct);
            if (!Ready() || sequence != GetClipboardSequenceNumber() || !SendCtrlV()) return false;
            pasted = true;
            if (pressEnterAfter)
            {
                await Task.Delay(80, ct);
                if (!Ready() || sequence != GetClipboardSequenceNumber() || !SendKey(VK_RETURN)) return false;
            }
            return true;
        }
        finally
        {
            if (preserveClipboard || !pasted)
                _ = RestoreAsync(snapshot, sequence, pasted ? restoreDelayMs : 0);
        }
    }

    private async Task RestoreAsync(ClipboardSnapshot snapshot, uint sequence, int delay)
    {
        await Task.Delay(Math.Max(0, delay));
        snapshot.Restore(_owner, sequence);
    }

    private bool SetClipboardText(string text, ClipboardSnapshot snapshot, out uint sequence)
    {
        sequence = 0;
        var bytes = Encoding.Unicode.GetBytes(text + "\0");
        if (!OpenClipboard(_owner)) return false;
        try
        {
            if (GetClipboardSequenceNumber() != snapshot.Sequence || !EmptyClipboard()) return false;
            if (!ClipboardSnapshot.SetGlobalData(CF_UNICODETEXT, bytes))
            {
                snapshot.RestoreOpenClipboard();
                return false;
            }
            SetHistoryExclusionMarkers();
        }
        finally
        {
            CloseClipboard();
        }

        // Windows can synthesize additional text formats on CloseClipboard,
        // advancing the sequence before any other app has copied anything.
        sequence = GetClipboardSequenceNumber();
        return GetClipboardOwner() == _owner;
    }

    private static bool Held(int key) => GetAsyncKeyState(key) < 0;

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    private static void SetHistoryExclusionMarkers()
    {
        uint excludeHistory = RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
        uint excludeCloud = RegisterClipboardFormat("CanIncludeInClipboardHistory");
        uint excludeUpload = RegisterClipboardFormat("CanUploadToCloudClipboard");

        if (excludeHistory != 0)
        {
            // Presence of this format (any data) opts out of monitor processing.
            ClipboardSnapshot.SetGlobalData(excludeHistory, new byte[4]);
        }
        if (excludeCloud != 0)
        {
            ClipboardSnapshot.SetGlobalData(excludeCloud, BitConverter.GetBytes(0));
        }
        if (excludeUpload != 0)
        {
            ClipboardSnapshot.SetGlobalData(excludeUpload, BitConverter.GetBytes(0));
        }
    }

    private static bool SendCtrlV()
    {
        // Plain Ctrl+V. We deliberately do NOT synthesize key-ups for modifiers the user
        // is physically holding: that would desynchronize the physical key state.
        var inputs = new[]
        {
            KeyInput(VK_CONTROL, up: false),
            KeyInput(VK_V, up: false),
            KeyInput(VK_V, up: true),
            KeyInput(VK_CONTROL, up: true)
        };

        return SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>()) == inputs.Length;
    }

    private static bool SendKey(ushort vkCode)
    {
        var inputs = new[]
        {
            KeyInput(vkCode, up: false),
            KeyInput(vkCode, up: true)
        };
        return SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>()) == inputs.Length;
    }

    private static INPUT KeyInput(ushort vk, bool up) => new()
    {
        type = INPUT_KEYBOARD,
        u = new InputUnion
        {
            ki = new KEYBDINPUT { wVk = vk, dwFlags = up ? KEYEVENTF_KEYUP : 0 }
        }
    };

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenClipboard(IntPtr hWndNewOwner);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern uint RegisterClipboardFormat(string lpszFormat);

    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();

    [DllImport("user32.dll")]
    private static extern IntPtr GetClipboardOwner();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, [In] INPUT[] pInputs, int cbSize);

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public int type;
        public InputUnion u;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)]
        public KEYBDINPUT ki;
        // Union must be sized by its largest member (MOUSEINPUT) or SendInput rejects cbSize.
        [FieldOffset(0)]
        public MOUSEINPUT mi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public UIntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public UIntPtr dwExtraInfo;
    }
}
