namespace LinguaBridge;

/// <summary>
/// Windows of our own for the choices a panel must not make by itself. It can ask for them,
/// but the file is picked, and the service is allowed, by the person at this computer.
/// </summary>
internal static partial class Dialogs
{
    static readonly SemaphoreSlim OpenPicker = new(1, 1);

    internal static async Task<ModelProfile> PickModel() => ModelProfile.Local(await One(() => ShowModelPicker("选择本机 GGUF 翻译模型"))).Validate();

    /// <param name="agent">The name of the tool.</param>
    /// <param name="known">Where its program was found so far, if it was.</param>
    internal static Task<string> PickProgram(string agent, string? known) => One(() => ShowProgramPicker($"选择 {agent} 原版程序，仅用于 Orca", known));

    /// <summary>Asks whether text may go to this service.</summary>
    internal static ModelProfile ConfirmInterface(string url, string model, string keyVariable)
    {
        var profile = ModelProfile.Http(url, model, keyVariable).Validate();
        if (keyVariable != "" && !keyVariable.StartsWith("LINGUABRIDGE_", StringComparison.Ordinal))
            throw new BridgeError("请使用 LINGUABRIDGE_ 开头的专用密钥环境变量");
        var question = $"将通过以下接口测试并翻译待发送的正文与收到的回复，可能产生费用。\n\n{new Uri(url).AbsoluteUri}\n{model}\n"
            + (keyVariable != "" ? "密钥环境变量 " + keyVariable : "不使用密钥") + "\n\n允许使用此接口吗？";
        return Confirm("确认翻译接口", question) ? profile : throw new BridgeError("未切换翻译接口");
    }

    /// <summary>Shows a picker on a thread of its own, unless there is one already.</summary>
    static async Task<string> One(Func<string> show)
    {
        if (!await OpenPicker.WaitAsync(0)) throw new BridgeError("请先完成已打开的文件选择");
        try
        {
            var picked = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var thread = new Thread(() =>
            {
                try { picked.SetResult(show()); }
                catch (Exception error) { picked.SetException(error); }
            }) { IsBackground = true };
            Prepare(thread);
            thread.Start();
            return await picked.Task;
        }
        finally { OpenPicker.Release(); }
    }
}
