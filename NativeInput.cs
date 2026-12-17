using System.Runtime.InteropServices;

namespace XvrAutoLogin;

/// <summary>
/// 以 Win32 SendInput 模擬鍵盤。
/// 文字用 KEYEVENTF_UNICODE 送出，不受中文輸入法（注音）影響，
/// 效果等同 AHK 的 SendText。
/// </summary>
internal static class NativeInput
{
    private const int INPUT_KEYBOARD = 1;
    private const uint KEYEVENTF_KEYUP = 0x0002;
    private const uint KEYEVENTF_UNICODE = 0x0004;

    public const ushort VK_TAB = 0x09;
    public const ushort VK_RETURN = 0x0D;
    public const ushort VK_CONTROL = 0x11;
    public const ushort VK_ESCAPE = 0x1B;
    public const ushort VK_DELETE = 0x2E;
    public const ushort VK_A = 0x41;
    public const ushort VK_L = 0x4C;

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public int type;
        public InputUnion u;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx, dy;
        public uint mouseData, dwFlags, time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    private static INPUT Key(ushort vk, bool up) => new()
    {
        type = INPUT_KEYBOARD,
        u = new InputUnion { ki = new KEYBDINPUT { wVk = vk, dwFlags = up ? KEYEVENTF_KEYUP : 0 } }
    };

    private static INPUT Unicode(char c, bool up) => new()
    {
        type = INPUT_KEYBOARD,
        u = new InputUnion
        {
            ki = new KEYBDINPUT { wScan = c, dwFlags = KEYEVENTF_UNICODE | (up ? KEYEVENTF_KEYUP : 0) }
        }
    };

    private static void Send(params INPUT[] inputs) =>
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());

    /// <summary>按一下某個鍵</summary>
    public static void Press(ushort vk) => Send(Key(vk, false), Key(vk, true));

    /// <summary>Ctrl + 某鍵（例如 Ctrl+A）</summary>
    public static void Ctrl(ushort vk) =>
        Send(Key(VK_CONTROL, false), Key(vk, false), Key(vk, true), Key(VK_CONTROL, true));

    /// <summary>直接輸入文字（不經輸入法）</summary>
    public static void TypeText(string text)
    {
        foreach (char c in text)
        {
            Send(Unicode(c, false), Unicode(c, true));
            Thread.Sleep(5);
        }
    }

    /// <summary>全選並刪除目前欄位，再填入新文字（處理瀏覽器預先自動填入的情況）</summary>
    public static void ReplaceFieldText(string text, int delayMs)
    {
        Ctrl(VK_A);
        Thread.Sleep(delayMs);
        Press(VK_DELETE);
        Thread.Sleep(delayMs);
        TypeText(text);
    }
}
