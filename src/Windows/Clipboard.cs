using System.Runtime.InteropServices;

namespace LinguaBridge;

/// <summary>Puts text on the clipboard, where it stays after this process has ended.</summary>
internal static class Clipboard
{
    const uint UnicodeText = 13, Moveable = 2;

    internal static void SetText(string text)
    {
        var content = (text.ReplaceLineEndings("\r\n") + '\0').ToCharArray();
        using var owner = new HiddenWindow();
        // Another program may be using the clipboard at this moment.
        for (var attempt = 1; !OpenClipboard(owner.Handle); attempt++)
        {
            if (attempt == 12) throw new BridgeError("剪贴板正被其他程序使用，请重试");
            Thread.Sleep(40);
        }
        try
        {
            var memory = GlobalAlloc(Moveable, (nuint)content.Length * sizeof(char));
            if (memory == 0) throw new BridgeError("无法写入剪贴板");
            Marshal.Copy(content, 0, GlobalLock(memory), content.Length);
            GlobalUnlock(memory);
            EmptyClipboard();
            if (SetClipboardData(UnicodeText, memory) != 0) return; // From now on the memory belongs to Windows.
            GlobalFree(memory);
            throw new BridgeError("无法写入剪贴板");
        }
        finally { CloseClipboard(); }
    }

    [DllImport("user32.dll")]
    static extern bool OpenClipboard(nint owner);

    [DllImport("user32.dll")]
    static extern bool EmptyClipboard();

    [DllImport("user32.dll")]
    static extern nint SetClipboardData(uint format, nint memory);

    [DllImport("user32.dll")]
    static extern bool CloseClipboard();

    [DllImport("kernel32.dll")]
    static extern nint GlobalAlloc(uint flags, nuint size);

    [DllImport("kernel32.dll")]
    static extern nint GlobalLock(nint memory);

    [DllImport("kernel32.dll")]
    static extern bool GlobalUnlock(nint memory);

    [DllImport("kernel32.dll")]
    static extern nint GlobalFree(nint memory);
}
