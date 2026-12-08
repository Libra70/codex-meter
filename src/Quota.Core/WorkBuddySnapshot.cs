using System.Globalization;
using System.Text.Json;

namespace Quota.Core;

public sealed record WorkBuddyPackage(string Id, string Name, decimal Remaining, long? ExpiresAt);
public sealed record WorkBuddySnapshot(long? SampledAt, decimal? TotalRemaining, WorkBuddyPackage[] Packages,
    bool Stale = false, string? Error = null)
{
    public static WorkBuddySnapshot Empty => new(null, null, [], true, "尚未连接 WorkBuddy");
    public bool IsStale(long now) => Stale || SampledAt is null || now - SampledAt > 900;
    public WorkBuddyPackage[] ExpiringSoon(long now) => Packages
        .Where(p => p.Remaining > 0 && p.ExpiresAt > now && p.ExpiresAt <= now + 72 * 3600)
        .OrderBy(p => p.ExpiresAt).ToArray();
    public WorkBuddyPackage? NextExpiry(long now) => Packages.Where(p => p.Remaining > 0 && p.ExpiresAt > now)
        .OrderBy(p => p.ExpiresAt).FirstOrDefault();
    public static WorkBuddySnapshot Create(JsonElement summary, IEnumerable<JsonElement> rows, long? sampledAt = null)
    {
        decimal? total = null;
        if (summary.TryGetProperty("Packages", out var groups) && groups.ValueKind == JsonValueKind.Array)
        {
            decimal sum = 0; bool complete = true;
            foreach (var group in groups.EnumerateArray())
            {
                decimal? remain = Number(group, "CycleRemainCapacity");
                if (remain is null) complete = false; else sum += Math.Max(0, remain.Value);
            }
            if (complete) total = sum;
        }
        var result = new Dictionary<string, WorkBuddyPackage>();
        int anonymous = 0;
        foreach (var row in rows)
        {
            if (row.ValueKind != JsonValueKind.Object) continue;
            // 0 = valid; used-up, refunded and expired resources must never trigger reminders.
            if (Number(row, "Status") != 0) continue;
            string? code = Text(row, "PackageCode");
            bool sliced = Number(row, "CapacityType") == 4;
            decimal? remaining = Number(row, "CycleCapacityRemainPrecise");
            long? expiry = Epoch(row, "DeductionEndTime") ?? Epoch(row, "ExpiredTime") ?? Epoch(row, "CycleEndTime");
            if (sliced || code == "TCACA_code_001_PqouKr6QWV")
            {
                // Recurring credits belong to their current cycle, not the subscription's long end date.
                expiry = Epoch(row, "CycleEndTime") ?? expiry;
                if (sliced && row.TryGetProperty("SlicePeriodUsageDetails", out var slices) && slices.ValueKind == JsonValueKind.Array && slices.GetArrayLength() > 0)
                {
                    var slice = slices[0];
                    remaining = Number(slice, "SlicePeriodCapacityRemainPrecise");
                    expiry = Epoch(slice, "SlicePeriodEndTime") ?? expiry;
                }
            }
            if (remaining is null or <= 0) continue;
            string id = Text(row, "ResourceId") ?? "unknown-" + (++anonymous).ToString(CultureInfo.InvariantCulture);
            result.TryAdd(id, new(id, Text(row, "PackageName") ?? "积分包", remaining.Value, expiry));
        }
        return new(sampledAt ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds(), total, result.Values.OrderBy(p => p.ExpiresAt ?? long.MaxValue).ToArray());
    }
    static string? Text(JsonElement row, string key) => row.ValueKind == JsonValueKind.Object && row.TryGetProperty(key, out var v)
        && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    static decimal? Number(JsonElement row, string key)
    {
        if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty(key, out var value)) return null;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var n)) return n;
        return value.ValueKind == JsonValueKind.String && decimal.TryParse(value.GetString(), NumberStyles.Number,
            CultureInfo.InvariantCulture, out n) ? n : null;
    }
    static long? Epoch(JsonElement row, string key)
    {
        if (!row.TryGetProperty(key, out var v)) return null;
        string? s = v.ValueKind == JsonValueKind.String ? v.GetString() : v.ValueKind == JsonValueKind.Number ? v.GetRawText() : null;
        if (string.IsNullOrWhiteSpace(s)) return null;
        if (decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var raw))
        {
            if (raw > 100_000_000_000) raw /= 1000;
            return raw > 0 && raw <= 253_402_300_799 ? (long)raw : null;
        }
        // WorkBuddy's unzoned billing strings use China time. Explicit offsets retain their own time.
        if (DateTime.TryParseExact(s, ["yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm:ss.fff"], CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var china)) return new DateTimeOffset(DateTime.SpecifyKind(china, DateTimeKind.Unspecified), TimeSpan.FromHours(8)).ToUnixTimeSeconds();
        return DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date.ToUnixTimeSeconds() : null;
    }
}
