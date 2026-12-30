using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace LinguaBridge;

/// <summary>One llama-server process on a private loopback port, started with the first translation.</summary>
internal sealed class LlamaServer(string model) : IModelServer
{
    const int ParallelRequests = 2;
    static readonly TimeSpan LoadLimit = TimeSpan.FromSeconds(40);

    readonly string key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    readonly SemaphoreSlim slots = new(ParallelRequests), starting = new(1);
    Uri completions = null!;
    Process? process;
    SafeFileHandle? job;

    public async Task<string> Complete(ModelQuery query, CancellationToken cancel)
    {
        await slots.WaitAsync(cancel);
        try
        {
            await EnsureStarted(cancel);
            return await ChatCompletions.Complete(completions, "translator", key, query, cancel);
        }
        finally { slots.Release(); }
    }

    async Task EnsureStarted(CancellationToken cancel)
    {
        await starting.WaitAsync(cancel);
        try
        {
            if (process is { HasExited: false }) return;
            Stop();
            Start();
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            limit.CancelAfter(LoadLimit);
            await WaitUntilLoaded(process!, limit.Token);
        }
        catch
        {
            Stop();
            throw;
        }
        finally { starting.Release(); }
    }

    void Start()
    {
        var address = $"http://127.0.0.1:{Loopback.FreePort()}";
        completions = new Uri(address + "/v1/chat/completions");
        var info = new ProcessStartInfo(Install.LlamaServer,
        [
            "-m", model, "--alias", "translator", "--host", "127.0.0.1", "--port", completions.Port.ToString(),
            "--no-webui", "--no-slots", "-c", "16384", "-np", ParallelRequests.ToString(), "-ngl", "auto", "--split-mode", "none",
            "--cache-ram", "0", "--jinja", "--no-warmup", "--log-disable"
        ])
        {
            CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Install.Runtime,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        ChildEnvironment.Restrict(info);
        info.Environment["LLAMA_API_KEY"] = key;
        process = Process.Start(info) ?? throw new BridgeError("无法启动 llama-server");
        job = ProcessJob.Attach(process);
        process.StandardInput.Close();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
    }

    async Task WaitUntilLoaded(Process server, CancellationToken cancel)
    {
        var models = new Uri(completions, "/v1/models");
        while (!server.HasExited)
        {
            await Task.Delay(120, cancel);
            try
            {
                using var check = new HttpRequestMessage(HttpMethod.Get, models);
                using var answer = await ChatCompletions.Send(check, key, cancel);
                if (!answer.IsSuccessStatusCode || server.HasExited) continue;
                await RequireKey(cancel);
                return;
            }
            catch (HttpRequestException) { /* The model is still loading. */ }
        }
        throw new BridgeError($"本地推理进程提前退出，代码 {server.ExitCode}，请检查模型与显卡驱动");
    }

    /// <summary>Text is only sent once a request without the key has been refused. The port could belong to another program.</summary>
    async Task RequireKey(CancellationToken cancel)
    {
        using var probe = new HttpRequestMessage(HttpMethod.Post, completions)
        {
            Content = new StringContent("{}", TextFile.Utf8, "application/json")
        };
        using var answer = await ChatCompletions.Send(probe, key: null, cancel);
        if (answer.StatusCode is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden))
            throw new BridgeError("本地推理服务没有启用访问密钥");
    }

    void Stop()
    {
        if (process != null) ProcessJob.End(process);
        process?.Dispose();
        process = null;
        job?.Dispose();
        job = null;
    }

    public void Dispose()
    {
        Stop();
        slots.Dispose();
        starting.Dispose();
    }
}
