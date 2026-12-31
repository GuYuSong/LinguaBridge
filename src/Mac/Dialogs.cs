namespace LinguaBridge;

internal static partial class Dialogs
{
    /// <summary>An answer without a text. The user has cancelled the dialog.</summary>
    const string Cancelled = "已取消选择";

    // "activate" brings the dialog to the front, although we are a background process. Without it, the dialog still opens.
    const string PickModelScript = """
        on run {theTitle, theFolder}
            try
                activate
            end try
            try
                return POSIX path of (choose file with prompt theTitle default location (POSIX file theFolder as alias))
            on error number -128
                return ""
            end try
        end run
        """;

    const string PickProgramScript = """
        on run {theTitle, theHint, theAnswer, theCancel, theOK}
            try
                activate
            end try
            try
                return text returned of (display dialog theHint default answer theAnswer with title theTitle buttons {theCancel, theOK} default button 2 cancel button 1)
            on error number -128
                return ""
            end try
        end run
        """;

    const string ConfirmScript = """
        on run {theTitle, theQuestion, theNo, theYes}
            try
                activate
            end try
            try
                display dialog theQuestion with title theTitle buttons {theNo, theYes} default button 1 cancel button 1 with icon caution
                return "yes"
            on error number -128
                return "no"
            end try
        end run
        """;

    static void Prepare(Thread _) { }

    static string ShowModelPicker(string title)
    {
        Directory.CreateDirectory(Install.Models);
        var file = Ask(PickModelScript, title, Install.Models);
        if (file == "") throw new BridgeError(Cancelled);
        return File.Exists(file) && file.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase) ? file : throw new BridgeError("请选择本机 GGUF 文件");
    }

    /// <summary>
    /// The tools lie in hidden folders, and are often links to their latest version. A file dialog would show neither the
    /// folders nor the links, so the user enters the path.
    /// </summary>
    static string ShowProgramPicker(string title, string? known)
    {
        var path = Ask(PickProgramScript, title, "请输入程序的完整路径。在终端中运行 which 和它的名称可以查到。", known ?? "", "取消", "确定").Trim('\'', '"', ' ');
        if (path == "") throw new BridgeError(Cancelled);
        return path.StartsWith("~/") ? Path.Combine(LocalPath.Profile, path[2..]) : path;
    }

    static bool Confirm(string title, string question) => Ask(ConfirmScript, title, question, "不允许", "允许") == "yes";

    static string Ask(string script, params string[] arguments)
    {
        var (code, output) = SystemTool.Run("/usr/bin/osascript", ["-e", script, .. arguments]);
        return code == 0 ? output.Trim() : throw new BridgeError($"无法打开对话框（{code}）");
    }
}
