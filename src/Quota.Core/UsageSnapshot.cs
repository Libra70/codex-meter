using System.Text.Json;

namespace Quota.Core;

public sealed record UsageWindow(double? RemainingPercent, long? ResetsAt, int? WindowMinutes);
public sealed record ResetCard(string Title, string Status, long? ExpiresAt);
public sealed record WorkBuddyDelivery(decimal? TotalRemaining, long? NextExpiry, long? SampledAt, bool Stale);
public sealed record UsageSnapshot(
    int SchemaVersion, long? SampledAt, string? Plan, UsageWindow? FiveHour,
    UsageWindow? Weekly, int? AvailableCards, ResetCard[]? Cards,
    bool Stale = false, string? Error = null, WorkBuddyDelivery? WorkBuddy = null)
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    public static UsageSnapshot Empty => new(1, null, null, null, null, null, null, true, "尚未取得额度，正在连接 Codex…");
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsStale => Stale || SampledAt is null || DateTimeOffset.UtcNow.ToUnixTimeSeconds() - SampledAt > 180;
    public UsageSnapshot ForDelivery() => this with { Stale = IsStale };

    public static UsageSnapshot Parse(JsonElement root, long? now = null)
    {
        JsonElement bucket = default;
        if (root.TryGetProperty("rateLimitsByLimitId", out var buckets) && buckets.ValueKind == JsonValueKind.Object)
            buckets.TryGetProperty("codex", out bucket);
        if (bucket.ValueKind != JsonValueKind.Object && root.TryGetProperty("rateLimits", out var fallback)
            && fallback.ValueKind == JsonValueKind.Object
            && (Text(fallback, "limitId") is null or "codex")) bucket = fallback;
        UsageWindow? five = null, week = null;
        if (bucket.ValueKind == JsonValueKind.Object)
        {
            foreach (string key in new[] { "primary", "secondary" })
            {
                if (!bucket.TryGetProperty(key, out var w) || w.ValueKind != JsonValueKind.Object) continue;
                long? minutes = Integer(w, "windowDurationMins");
                double? remaining = w.TryGetProperty("usedPercent", out var u) && u.ValueKind == JsonValueKind.Number && u.TryGetDouble(out double used)
                    && double.IsFinite(used) ? Math.Clamp(100 - used, 0, 100) : null;
                var window = new UsageWindow(remaining, Integer(w, "resetsAt"), minutes is null ? null : (int)minutes);
                if (minutes == 300) five = window;
                if (minutes == 10080) week = window;
            }
        }
        int? count = null;
        ResetCard[]? cards = null;
        if (root.TryGetProperty("rateLimitResetCredits", out var rc) && rc.ValueKind == JsonValueKind.Object)
        {
            var n = Integer(rc, "availableCount");
            count = n is null ? null : (int)Math.Clamp(n.Value, 0, int.MaxValue);
            if (rc.TryGetProperty("credits", out var rows) && rows.ValueKind == JsonValueKind.Array)
                cards = rows.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object)
                    .Select(x => new ResetCard(Text(x, "title") ?? "额度重置卡", Text(x, "status") ?? "unknown", Integer(x, "expiresAt")))
                    .OrderBy(x => x.ExpiresAt ?? long.MaxValue).ToArray();
        }
        // Never invent a zero or a reset time when a service field is absent.
        return new(1, now ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds(), Text(bucket, "planType"), five, week, count, cards,
            five is null && week is null, five is null && week is null ? "服务未返回五小时/周额度，请确认 Codex 使用 ChatGPT 登录。" : null);
    }
    static long? Integer(JsonElement e, string key) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v)
        && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out long n) ? n : null;
    static string? Text(JsonElement e, string key) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v)
        && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
