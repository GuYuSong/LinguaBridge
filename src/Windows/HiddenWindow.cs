using System.Runtime.InteropServices;

namespace LinguaBridge;

/// <summary>A window nobody sees. Windows wants one as the owner of the clipboard, and it keeps a dialog in front.</summary>
internal sealed class HiddenWindow : IDisposable
{
    const uint Popup = 0x80000000, TopMost = 0x8, ToolWindow = 0x80;

    internal nint Handle { get; } = CreateWindowExW(TopMost | ToolWindow, "Static", "", Popup, 0, 0, 0, 0, 0, 0, 0, 0);

    public void Dispose() => DestroyWindow(Handle);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern nint CreateWindowExW(uint extendedStyle, string windowClass, string title, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);

    [DllImport("user32.dll")]
    static extern bool DestroyWindow(nint window);
}
