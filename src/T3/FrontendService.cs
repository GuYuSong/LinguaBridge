using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace LinguaBridge;

/// <summary>
/// The loopback service behind the 文/A panel. It answers one address, only for the T3 window that can read the secret
/// in our frontend folder. It serves no files and runs no commands for a client.
/// </summary>
internal sealed class FrontendService
{
    const string Origin = "t3code://app", Address = "/v1/translate";
    const int MaxRequest = 4_500_000;
    static readonly TimeSpan RequestLimit = TimeSpan.FromSeconds(200);

    static string LinkPath => Path.Combine(Install.Frontend, "bridge-link.json");
    static string Gate => @"Local\LinguaBridge-T3-" + Fingerprint.OfText(Install.Home.ToUpperInvariant());
    static string StopSignal => Gate + "-stop";

    readonly string secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    readonly string session = Guid.NewGuid().ToString("N");
    readonly int port = Loopback.FreePort();
    readonly FrontendRequests requests = new();
    readonly SemaphoreSlim slots = new(10);
    readonly HttpListener listener = new() { IgnoreWriteExceptions = true };
    readonly CancellationTokenSource stopping = new();

    /// <summary>True once the service listens and its link file belongs to the running process, not to an earlier one.</summary>
    internal static bool IsRunning
    {
        get
        {
            if (!BackgroundService.IsRunning(Gate)) return false;
            try
            {
                return Json.Parse(File.ReadAllText(LinkPath)).Text("session") is { } session
                    && Guid.TryParseExact(session, "N", out _) && BackgroundService.IsRunning(Gate + "-" + session);
            }
            catch { return false; }
        }
    }

    internal static Task<bool> EnsureRunning() => BackgroundService.Ensure(Gate, () => IsRunning, () =>
    {
        // Proxy settings and the variables that hold translation keys. Other credentials stay behind.
        List<string> keep = ["PATH", "T3CODE_HOME", "T3CODE_DESKTOP_EXE", "HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY", "NO_PROXY", Install.DefaultKeyVariable];
        try
        {
            var options = SettingsStore.Load();
            keep.AddRange(options.TranslationModels.Append(ModelProfile.Current(options)).Select(model => model.KeyEnv).Where(name => !string.IsNullOrEmpty(name)));
        }
        catch (BridgeError) { /* The service must still start, so that the panel can show what is wrong. */ }
        var info = new ProcessStartInfo(Install.Program) { Arguments = "bridge t3 serve" };
        ChildEnvironment.Restrict(info, keep);
        info.Environment["LINGUABRIDGE_HOME"] = Install.Home;
        return info;
    });

    /// <summary>Starts the service, creating the frontend first if this version has not done so yet.</summary>
    internal static async Task Start(bool openT3 = false)
    {
        if (!FrontendBuilder.SupportsInstalledT3 || !FrontendBuilder.IsReady) FrontendBuilder.Build();
        if (!await EnsureRunning()) throw new BridgeError("启动本机翻译服务失败。可运行 bridge t3 serve 查看具体原因。");
        if (!openT3) return;
        var program = FrontendBuilder.T3Program;
        using var t3 = Process.Start(new ProcessStartInfo(program) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(program)! });
    }

    internal static async Task Stop()
    {
        if (!EventWaitHandle.TryOpenExisting(StopSignal, out var signal)) return;
        using (signal) signal.Set();
        for (var i = 0; i < 60 && BackgroundService.IsRunning(Gate); i++) await Task.Delay(80);
        if (BackgroundService.IsRunning(Gate)) throw new BridgeError("翻译服务仍在退出，请稍后重试");
    }

    /// <summary>The service process itself (<c>bridge t3 serve</c>).</summary>
    internal async Task Serve()
    {
        if (!FrontendBuilder.IsReady) throw new BridgeError("请先生成 T3 自定义前端");
        using var gate = new Mutex(false, Gate, out var isFirst);
        if (!isFirst) return;
        using var ownSession = new Mutex(false, Gate + "-" + session);
        using var signal = new EventWaitHandle(false, EventResetMode.ManualReset, StopSignal);
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        try { listener.Start(); }
        catch (HttpListenerException error) { throw new BridgeError($"本机回环服务启动失败（{error.ErrorCode}）"); }
        var waiting = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => stopping.Cancel(), null, Timeout.Infinite, executeOnlyOnce: true);
        try
        {
            using var stop = stopping.Token.Register(listener.Stop);
            TextFile.Save(LinkPath, Json.Write(new { port, secret, session }));
            while (!stopping.IsCancellationRequested) _ = Handle(await listener.GetContextAsync());
        }
        catch when (stopping.IsCancellationRequested) { /* Stopping the listener ends the wait for the next request. */ }
        finally
        {
            waiting.Unregister(null);
            try { await RemoveLink(); }
            finally { listener.Close(); }
        }
    }

    /// <summary>Another process may be reading the link at this moment.</summary>
    async Task RemoveLink()
    {
        for (var attempt = 1; File.Exists(LinkPath); attempt++)
        {
            try
            {
                if (Json.Parse(File.ReadAllText(LinkPath)).Text("session") == session) File.Delete(LinkPath);
                return;
            }
            catch (IOException) when (attempt < 6) { await Task.Delay(35); }
        }
    }

    async Task Handle(HttpListenerContext context)
    {
        var response = context.Response;
        try
        {
            response.StatusCode = (int)HttpStatusCode.Forbidden;
            response.Headers.Set("Cache-Control", "no-store");
            response.Headers.Set("X-Content-Type-Options", "nosniff");
            if (IsFromT3(context.Request)) await Answer(context.Request, response);
        }
        catch { /* The client is gone. Its message is never logged. */ }
        finally
        {
            try { response.Close(); }
            catch { /* See above. */ }
        }
    }

    bool IsFromT3(HttpListenerRequest request) =>
        IPAddress.IsLoopback(request.RemoteEndPoint.Address) && request.Headers["Host"] == $"127.0.0.1:{port}" && request.RawUrl == Address
        && request.Headers["Origin"] is null or Origin; // T3 can leave out the origin of its own page.

    async Task Answer(HttpListenerRequest request, HttpListenerResponse response)
    {
        response.Headers.Set("Access-Control-Allow-Origin", Origin);
        if (request.HttpMethod == "OPTIONS")
        {
            response.Headers.Set("Access-Control-Allow-Methods", "POST");
            response.Headers.Set("Access-Control-Allow-Headers", "Content-Type, X-Translation-Key, X-Translation-Challenge");
            response.Headers.Set("Access-Control-Allow-Private-Network", "true");
            response.StatusCode = (int)HttpStatusCode.NoContent;
            return;
        }
        if (request.HttpMethod != "POST") return;
        // The page asks for this proof before it sends any text, in case another program has taken over the port.
        if (request.Headers["X-Translation-Challenge"] is { Length: 64 } challenge && challenge.All(Uri.IsHexDigit))
        {
            var proof = HMACSHA256.HashData(Convert.FromHexString(secret), TextFile.Utf8.GetBytes(challenge));
            await Send(response, HttpStatusCode.OK, Json.Write(new { proof = Convert.ToHexString(proof) }));
            return;
        }
        if (request.Headers["X-Translation-Key"] is not { Length: 64 } key
            || !CryptographicOperations.FixedTimeEquals(TextFile.Utf8.GetBytes(secret), TextFile.Utf8.GetBytes(key))) return;
        if (request.ContentType != "application/json" || request.ContentLength64 is < 2 or > MaxRequest)
        {
            response.StatusCode = (int)HttpStatusCode.BadRequest;
            return;
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stopping.Token);
        limit.CancelAfter(RequestLimit);
        if (!await slots.WaitAsync(10_000, limit.Token))
        {
            await Send(response, HttpStatusCode.TooManyRequests, Json.Write(new { error = "翻译服务繁忙，请稍后重试" }));
            return;
        }
        string answer;
        var status = HttpStatusCode.OK;
        try
        {
            using var body = new StreamReader(request.InputStream, TextFile.Utf8);
            answer = Json.Write(await requests.Handle(Json.Parse(await body.ReadToEndAsync(limit.Token)), limit.Token));
        }
        catch (Exception error)
        {
            status = HttpStatusCode.BadRequest;
            answer = Json.Write(new { error = BridgeError.Describe(error) });
        }
        finally { slots.Release(); }
        await Send(response, status, answer);
    }

    async Task Send(HttpListenerResponse response, HttpStatusCode status, string json)
    {
        var content = TextFile.Utf8.GetBytes(json);
        response.StatusCode = (int)status;
        response.ContentType = "application/json; charset=utf-8";
        response.ContentLength64 = content.Length;
        await response.OutputStream.WriteAsync(content, stopping.Token);
    }
}
