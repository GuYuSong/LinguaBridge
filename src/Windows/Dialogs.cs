using System.Runtime.InteropServices;

namespace LinguaBridge;

internal static partial class Dialogs
{
    /// <summary>The file dialog needs a thread of this kind.</summary>
    static void Prepare(Thread thread) => thread.SetApartmentState(ApartmentState.STA);

    static string ShowModelPicker(string title) => ShowPicker(title, "gguf", Install.Models);

    static string ShowProgramPicker(string title, string? _) => ShowPicker(title, "exe", Install.Home);

    static bool Confirm(string title, string question)
    {
        using var owner = new HiddenWindow();
        return MessageBoxW(owner.Handle, question, title, YesNo | WarningIcon | SecondButtonIsDefault | TopMost) == Yes;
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
