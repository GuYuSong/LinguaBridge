namespace LinguaBridge;

/// <summary>Puts text on the clipboard, where it stays after this process has ended.</summary>
internal static class Clipboard
{
    internal static void SetText(string text)
    {
        if (SystemTool.Run("/usr/bin/pbcopy", [], text, TimeSpan.FromSeconds(10)).Code != 0) throw new BridgeError("无法写入剪贴板");
    }
}
