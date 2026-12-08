using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;

namespace Quota.Core;

/// <summary>Read-only JSON-RPC client. No chat turns, redemption or account mutations.</summary>
public sealed class CodexClient : IAsyncDisposable
{
    private Process? process;
    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonElement>> pending = new();
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly SemaphoreSlim writeGate = new(1, 1);
    private int nextId;
    public string? Executable { get; private set; }

    public static string FindExecutable()
    {
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenAI", "Codex", "bin");
        if (Directory.Exists(root))
        {
            var exe = Directory.EnumerateFiles(root, "codex.exe", SearchOption.AllDirectories)
                .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            if (exe != null) return exe;
        }
        foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            try { string file = Path.Combine(dir, OperatingSystem.IsWindows() ? "codex.exe" : "codex"); if (File.Exists(file)) return file; }
            catch (ArgumentException) { }
        }
        throw new FileNotFoundException("未找到 Codex。请安装并登录 Codex 桌面版或 CLI 后重试。");
    }

    public async Task<UsageSnapshot> ReadAsync(CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (process is null || process.HasExited) await StartAsync(ct);
            var result = await CallAsync("account/rateLimits/read", null, ct);
            return UsageSnapshot.Parse(result);
        }
        catch { Stop(); throw; }
        finally { gate.Release(); }
    }

    async Task StartAsync(CancellationToken ct)
    {
        Stop();
        Executable = FindExecutable();
        var start = new ProcessStartInfo(Executable) { RedirectStandardInput = true, RedirectStandardOutput = true,
            RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add("app-server"); start.ArgumentList.Add("--listen"); start.ArgumentList.Add("stdio://");
        process = Process.Start(start) ?? throw new IOException("无法启动 Codex 额度读取进程。");
        var captured = process;
        _ = Task.Run(async () => { try { while (await captured.StandardError.ReadLineAsync() != null) { } } catch { } });
        _ = PumpAsync(captured);
        await CallAsync("initialize", new { clientInfo = new { name = "codex_quota_meter", title = "额度 · Codex Meter", version = typeof(CodexClient).Assembly.GetName().Version?.ToString(3) ?? "0.0.0" }, capabilities = new { experimentalApi = true } }, ct);
        await WriteAsync(new { method = "initialized" }, ct);
    }

    async Task PumpAsync(Process source)
    {
        try
        {
            while (await source.StandardOutput.ReadLineAsync() is { } line)
            {
                using var doc = JsonDocument.Parse(line);
                var message = doc.RootElement;
                if (!message.TryGetProperty("id", out var id) || !id.TryGetInt32(out int n) || !pending.TryRemove(n, out var tcs)) continue;
                if (message.TryGetProperty("error", out _)) tcs.TrySetException(new IOException("Codex 暂时未能返回额度。请检查登录状态与网络后重试。"));
                else if (message.TryGetProperty("result", out var result)) tcs.TrySetResult(result.Clone());
            }
        }
        catch { }
        finally { if (ReferenceEquals(process, source)) foreach (var p in pending) if (pending.TryRemove(p.Key, out var tcs)) tcs.TrySetException(new IOException("Codex 连接已断开，稍后自动重连。")); }
    }

    async Task<JsonElement> CallAsync(string method, object? args, CancellationToken ct)
    {
        if (method is not ("initialize" or "account/rateLimits/read")) throw new InvalidOperationException("只允许读取额度。");
        int id = Interlocked.Increment(ref nextId);
        var tcs = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        pending[id] = tcs;
        try
        {
            await WriteAsync(new { id, method, @params = args }, ct);
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(25), ct);
        }
        finally { pending.TryRemove(id, out _); }
    }
    async Task WriteAsync(object message, CancellationToken ct)
    {
        await writeGate.WaitAsync(ct);
        try { await process!.StandardInput.WriteLineAsync(JsonSerializer.Serialize(message).AsMemory(), ct); await process.StandardInput.FlushAsync(ct); }
        finally { writeGate.Release(); }
    }
    void Stop()
    {
        try { if (process is { HasExited: false }) process.Kill(true); } catch { }
        process?.Dispose(); process = null;
    }
    public ValueTask DisposeAsync() { Stop(); return ValueTask.CompletedTask; }
}
