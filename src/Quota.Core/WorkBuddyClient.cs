using System.Buffers.Binary;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Quota.Core;

/// <summary>Authenticated local WorkBuddy IPC. No login-token extraction and only three read-only billing queries.</summary>
public sealed class WorkBuddyClient
{
    const string SummaryPath = "/billing/meter/get-user-resource-summary";
    const string PaidPath = "/billing/meter/get-user-resource-paid-packages";
    const string FreePath = "/billing/meter/get-user-resource-free-packages";
    static readonly string[] FallbackCodes = [
        "TCACA_code_001_PqouKr6QWV", "TCACA_code_008_cfWoLwvjU4", "TCACA_code_035_ArVxJcGDsm", "TCACA_code_006_DbXS0lrypC",
        "TCACA_code_039_KRcQj7wUat", "TCACA_code_040_mi9rCYg46x", "TCACA_code_007_nzdH5h4Nl0", "TCACA_code_028_NtpWi0jzXs",
        "TCACA_code_037_WxOD3MpI2o", "TCACA_code_029_6wCGEWquYy", "TCACA_code_030_BjSt89qTvr", "TCACA_code_002_AkiJS3ZHF5",
        "TCACA_code_005_maRGyrHhw1", "TCACA_code_003_FAnt7lcmRT", "TCACA_code_023_4xbGhMrE6q", "TCACA_code_026_BaESVICNoi",
        "TCACA_code_027_0FCGVA6vSa", "TCACA_code_043_6oIkxT7Z0S", "TCACA_code_009_0XmEQc2xOf", "TCACA_code_038_OhvqZtiPKr",
        "TCACA_code_036_lupO5WgNdG"];

    public static string FindDiscoveryFile()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var roots = new[] { Environment.GetEnvironmentVariable("WORKBUDDY_CONFIG_DIR"), Path.Combine(home, ".workbuddy"), Path.Combine(home, ".workbuddy-ai") };
        var candidates = new List<string>();
        foreach (var root in roots)
        {
            if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root)) continue;
            string file = Path.Combine(root, "wbipc", "endpoint.json");
            if (File.Exists(file)) candidates.Add(file);
        }
        if (candidates.Count > 0) return candidates.OrderByDescending(File.GetLastWriteTimeUtc).First();
        throw new FileNotFoundException("请先启动并登录 WorkBuddy；当前版本需提供本机 wbipc 接口。");
    }

    public async Task<WorkBuddySnapshot> ReadAsync(CancellationToken ct = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));
        try
        {
            string file = FindDiscoveryFile();
            if (new FileInfo(file).Length > 8192) throw new IOException("WorkBuddy 本机连接文件格式异常。");
            using var discovery = JsonDocument.Parse(await File.ReadAllTextAsync(file, timeout.Token));
            string endpoint = discovery.RootElement.GetProperty("endpoint").GetString() ?? "";
            string ticket = discovery.RootElement.GetProperty("ticket").GetString() ?? "";
            if (!Regex.IsMatch(endpoint, @"^\\\\\.\\pipe\\wbipc-[a-f0-9]+$", RegexOptions.IgnoreCase) || ticket.Length is < 16 or > 256)
                throw new IOException("WorkBuddy 本机连接格式不兼容。");
            using var pipe = new NamedPipeClientStream(".", endpoint[9..], PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(2500, timeout.Token);
            await using var rpc = new Session(pipe, timeout.Token);
            await rpc.AuthenticateAsync(endpoint, ticket);
            var channel = await rpc.CallAsync("broker/GetPipe", new { pipe = "wb.request" });
            if (channel.GetProperty("channel").GetString() != "c:wb.request"
                || !channel.GetProperty("methods").EnumerateArray().Any(x => x.GetString() == "http.fetch"))
                throw new IOException("WorkBuddy 未提供积分查询通道，请更新客户端。");
            var summary = await rpc.QueryAsync(SummaryPath, new { });
            // Include new package codes returned by the service so future package types are covered.
            var codes = new HashSet<string>(FallbackCodes);
            if (summary.TryGetProperty("Packages", out var groups) && groups.ValueKind == JsonValueKind.Array)
                foreach (var group in groups.EnumerateArray()) if (group.TryGetProperty("PackageCode", out var c) && c.GetString() is { Length: > 0 } code) codes.Add(code);
            var rows = new List<JsonElement>();
            DateTime china = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)).Date;
            foreach (string path in new[] { PaidPath, FreePath })
            {
                bool complete = false;
                int fetched = 0;
                for (int page = 1; page <= 20; page++)
                {
                    var body = new Dictionary<string, object> { ["PageNumber"] = page, ["PageSize"] = 200,
                        ["PackageCodes"] = codes.ToArray(), ["Status"] = new[] { 0, 3 } };
                    if (path == PaidPath) body["NeedRenewInfo"] = true;
                    else { body["SlicePeriodStartTime"] = china.ToString("yyyy-MM-dd 00:00:00", System.Globalization.CultureInfo.InvariantCulture); body["SlicePeriodEndTime"] = china.ToString("yyyy-MM-dd 23:59:59", System.Globalization.CultureInfo.InvariantCulture); }
                    var result = await rpc.QueryAsync(path, body);
                    if (!result.TryGetProperty("Accounts", out var accounts) || accounts.ValueKind != JsonValueKind.Array)
                        throw new IOException("WorkBuddy 未返回完整的积分包列表。");
                    var items = accounts.EnumerateArray().Select(x => x.Clone()).ToArray();
                    rows.AddRange(items); fetched += items.Length;
                    int? total = result.TryGetProperty("TotalCount", out var count) && count.TryGetInt32(out int n) ? n : null;
                    if ((total is not null && fetched >= total) || (total is null && items.Length < 200)) { complete = true; break; }
                    if (items.Length == 0) throw new IOException("WorkBuddy 积分分页不完整，稍后重试。");
                }
                if (!complete) throw new IOException("WorkBuddy 积分包过多，未读取全部分页。");
            }
            return WorkBuddySnapshot.Create(summary, rows);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new IOException("WorkBuddy 查询超时，稍后自动重试。"); }
        catch (JsonException) { throw new IOException("WorkBuddy 返回的数据格式发生变化，请更新悬浮窗。"); }
        catch (InvalidOperationException) { throw new IOException("WorkBuddy 返回的数据不完整，请检查登录状态。"); }
        catch (KeyNotFoundException) { throw new IOException("WorkBuddy 本机接口版本不兼容，请更新客户端。"); }
        catch (TimeoutException) { throw new IOException("无法连接 WorkBuddy，请确认客户端正在运行。"); }
    }

    sealed class Session(Stream stream, CancellationToken ct) : IAsyncDisposable
    {
        const int MaxFrame = 1_500_000;
        int nextId;
        readonly byte[] buffer = new byte[8192];
        int offset, length;
        async Task SendAsync(object message) { byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message) + "\n"); await stream.WriteAsync(bytes, ct); await stream.FlushAsync(ct); }
        async Task<JsonElement> ReceiveAsync()
        {
            using var bytes = new MemoryStream();
            while (true)
            {
                if (offset == length) { length = await stream.ReadAsync(buffer, ct); offset = 0; if (length == 0) throw new IOException("WorkBuddy 连接已断开，请稍后重试。"); }
                int end = Array.IndexOf(buffer, (byte)'\n', offset, length - offset);
                int size = (end < 0 ? length : end) - offset;
                if (bytes.Length + size > MaxFrame) throw new IOException("WorkBuddy 响应过大，已停止读取。");
                bytes.Write(buffer, offset, size); offset += size;
                if (end < 0) continue;
                offset++;
                if (bytes.Length == 0) continue;
                using var doc = JsonDocument.Parse(bytes.ToArray()); return doc.RootElement.Clone();
            }
        }
        public async Task AuthenticateAsync(string endpoint, string ticket)
        {
            string nonce = Base64Url(RandomNumberGenerator.GetBytes(16));
            await SendAsync(new { type = "session_hello", protocol_min = 1, protocol_max = 1, client_nonce = nonce,
                ticket_id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ticket)))[..16].ToLowerInvariant(),
                client = new { kind = "codex-meter", id = "quota-readonly", version = typeof(WorkBuddyClient).Assembly.GetName().Version?.ToString(3) ?? "0.0.0" } });
            var challenge = await ReceiveAsync();
            if (challenge.GetProperty("type").GetString() != "session_challenge") throw new IOException("WorkBuddy 本机认证失效，请重启客户端。");
            string serverNonce = challenge.GetProperty("server_nonce").GetString() ?? "";
            string expected = Proof(ticket, "server", endpoint, nonce, serverNonce);
            string actual = challenge.GetProperty("server_proof").GetString() ?? "";
            if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(actual)))
                throw new IOException("WorkBuddy 本机身份验证失败，已停止读取。");
            await SendAsync(new { type = "session_prove", client_proof = Proof(ticket, "client", endpoint, nonce, serverNonce) });
            var ack = await ReceiveAsync();
            if (ack.GetProperty("type").GetString() != "session_hello_ack" || ack.GetProperty("protocol").GetInt32() != 1)
                throw new IOException("WorkBuddy 本机协议不兼容。");
        }
        static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        static string Proof(string ticket, string role, string endpoint, string clientNonce, string serverNonce)
        {
            using var data = new MemoryStream();
            Span<byte> len = stackalloc byte[4];
            foreach (string part in new[] { role == "server" ? "wbipc-s" : "wbipc-c", "1", endpoint, clientNonce, serverNonce })
            {
                byte[] bytes = Encoding.UTF8.GetBytes(part);
                BinaryPrimitives.WriteInt32BigEndian(len, bytes.Length); data.Write(len); data.Write(bytes);
            }
            return Base64Url(HMACSHA256.HashData(Encoding.UTF8.GetBytes(ticket), data.ToArray()));
        }
        public async Task<JsonElement> CallAsync(string method, object args)
        {
            if (method is not ("broker/GetPipe" or "c:wb.request/http.fetch")) throw new InvalidOperationException("只允许积分查询。");
            int id = ++nextId;
            await SendAsync(new { jsonrpc = "2.0", id, method, @params = args, mode = "call" });
            while (true)
            {
                var response = await ReceiveAsync();
                if (!response.TryGetProperty("id", out var key) || key.ValueKind != JsonValueKind.Number || key.GetInt32() != id) continue;
                if (response.TryGetProperty("error", out _)) throw new IOException("WorkBuddy 查询未完成，请确认已登录并检查网络。");
                return response.GetProperty("result").Clone();
            }
        }
        public async Task<JsonElement> QueryAsync(string path, object body)
        {
            if (path is not (SummaryPath or PaidPath or FreePath)) throw new InvalidOperationException("只允许三个积分只读接口。");
            var result = await CallAsync("c:wb.request/http.fetch", new { method = "POST", path,
                headers = new Dictionary<string, string> { ["content-type"] = "application/json" },
                body_b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(body))) });
            if (result.GetProperty("status").GetInt32() != 200) throw new IOException("WorkBuddy 积分服务暂不可用，请检查登录与网络。");
            string encoded = result.GetProperty("body_b64").GetString() ?? "";
            if (encoded.Length > 900_000) throw new IOException("WorkBuddy 积分数据过大。");
            byte[] bytes;
            try { bytes = Convert.FromBase64String(encoded); } catch (FormatException) { throw new IOException("WorkBuddy 积分数据格式不兼容。"); }
            using var doc = JsonDocument.Parse(bytes);
            var root = doc.RootElement;
            if (!root.TryGetProperty("code", out var code) || code.GetInt32() != 0 || !root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
                throw new IOException("WorkBuddy 未返回积分数据，请在客户端确认登录状态。");
            return data.Clone();
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
