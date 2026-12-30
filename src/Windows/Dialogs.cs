using System.Runtime.InteropServices;

namespace LinguaBridge;

/// <summary>
/// Windows of our own for the choices a panel must not make by itself. It can ask for them,
/// but the file is picked, and the service is allowed, by the person at this computer.
/// </summary>
internal static class Dialogs
{
    static readonly SemaphoreSlim OpenPicker = new(1, 1);

    internal static async Task<ModelProfile> PickModel() =>
        ModelProfile.Local(await PickFile("选择本机 GGUF 翻译模型", "gguf", Install.Models)).Validate();

    internal static Task<string> PickProgram(string agent) => PickFile($"选择 {agent} 原版程序，仅用于 Orca", "exe", Install.Home);

    /// <summary>Asks whether text may go to this service.</summary>
    internal static ModelProfile ConfirmInterface(string url, string model, string keyVariable)
    {
        var profile = ModelProfile.Http(url, model, keyVariable).Validate();
        if (keyVariable != "" && !keyVariable.StartsWith("LINGUABRIDGE_", StringComparison.Ordinal))
            throw new BridgeError("请使用 LINGUABRIDGE_ 开头的专用密钥环境变量");
        var question = $"将通过以下接口测试并翻译待发送的正文与收到的回复，可能产生费用。\n\n{new Uri(url).AbsoluteUri}\n{model}\n"
            + (keyVariable != "" ? "密钥环境变量 " + keyVariable : "不使用密钥") + "\n\n允许使用此接口吗？";
        using var owner = new HiddenWindow();
        return MessageBoxW(owner.Handle, question, "确认翻译接口", YesNo | WarningIcon | SecondButtonIsDefault | TopMost) == Yes
            ? profile
            : throw new BridgeError("未切换翻译接口");
    }

    static async Task<string> PickFile(string title, string extension, string folder)
    {
        if (!await OpenPicker.WaitAsync(0)) throw new BridgeError("请先完成已打开的文件选择");
        try
        {
            var picked = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var thread = new Thread(() =>
            {
                try { picked.SetResult(ShowPicker(title, extension, folder)); }
                catch (Exception error) { picked.SetException(error); }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA); // The file dialog needs a thread of this kind.
            thread.Start();
            return await picked.Task;
        }
        finally { OpenPicker.Release(); }
    }

    static unsafe string ShowPicker(string title, string extension, string folder)
    {
        // We are a background process, so without a topmost owner the dialog could open behind T3 or Orca.
        using var owner = new HiddenWindow();
        var path = new char[32_768];
        fixed (char* buffer = path)
        {
            var dialog = new OpenFileName
            {
                Size = Marshal.SizeOf<OpenFileName>(), Owner = owner.Handle, Filter = $"{extension}\0*.{extension}\0\0", FilterIndex = 1,
                File = (nint)buffer, MaxFile = path.Length, InitialFolder = folder, Title = title,
                Flags = Explorer | FileMustExist | PathMustExist | KeepWorkingDirectory | HideReadOnly
            };
            if (!GetOpenFileNameW(ref dialog))
                throw new BridgeError(CommDlgExtendedError() is var error and not 0 ? $"无法打开文件选择窗口（{error}）" : "已取消选择");
        }
        var file = new string(path, 0, Array.IndexOf(path, '\0'));
        return LocalPath.IsLocal(file) && File.Exists(file) && file.EndsWith("." + extension, StringComparison.OrdinalIgnoreCase)
            ? file
            : throw new BridgeError("请选择本机文件");
    }

    const uint YesNo = 0x4, WarningIcon = 0x30, SecondButtonIsDefault = 0x100, TopMost = 0x40000;
    const int Yes = 6;
    const int HideReadOnly = 0x4, KeepWorkingDirectory = 0x8, PathMustExist = 0x800, FileMustExist = 0x1000, Explorer = 0x80000;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct OpenFileName
    {
        public int Size;
        public nint Owner, Instance;
        public string Filter;
        public nint CustomFilter;
        public int MaxCustomFilter, FilterIndex;
        public nint File;
        public int MaxFile;
        public nint FileTitle;
        public int MaxFileTitle;
        public string InitialFolder, Title;
        public int Flags;
        public ushort FileOffset, FileExtension;
        public nint DefaultExtension, CustomData, Hook, Template, Reserved;
        public int ReservedFlags, FlagsEx;
    }

    [DllImport("comdlg32.dll", CharSet = CharSet.Unicode)]
    static extern bool GetOpenFileNameW(ref OpenFileName dialog);

    [DllImport("comdlg32.dll")]
    static extern uint CommDlgExtendedError();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int MessageBoxW(nint parent, string text, string caption, uint flags);
}
