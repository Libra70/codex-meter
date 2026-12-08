using System.Text.Json;
using Quota.Core;

int checks = 0;
void Check(bool condition, string name) { if (!condition) throw new Exception("FAIL: " + name); checks++; Console.WriteLine("PASS: " + name); }
UsageSnapshot Parse(string json) { using var d = JsonDocument.Parse(json); return UsageSnapshot.Parse(d.RootElement, 1000); }

var s = Parse("""{"rateLimitsByLimitId":{"codex":{"planType":"plus","primary":{"usedPercent":23,"windowDurationMins":300,"resetsAt":2000},"secondary":{"usedPercent":45.5,"windowDurationMins":10080,"resetsAt":3000}}},"rateLimits":{"primary":{"usedPercent":99,"windowDurationMins":300}}} """);
Check(s.FiveHour?.RemainingPercent == 77 && s.Weekly?.RemainingPercent == 54.5, "multi bucket preferred; used converted to remaining");
Check(s.FiveHour?.ResetsAt == 2000 && s.Plan == "plus", "server timestamps preserved");
var missing = Parse("""{"rateLimits":{"primary":{"usedPercent":null,"windowDurationMins":300}}} """);
Check(missing.FiveHour?.RemainingPercent == null && missing.FiveHour?.ResetsAt == null, "unknown values stay unknown");
Check(Parse("{}").FiveHour == null && Parse("{}").Stale, "absent account data is stale");
Check(Parse("""{"rateLimits":{"primary":{"usedPercent":12,"windowDurationMins":60}}} """).FiveHour == null, "unrelated time windows not mislabeled");
Check(Parse("""{"rateLimitsByLimitId":{"other":{"primary":{"usedPercent":10,"windowDurationMins":300}}}} """).FiveHour == null, "unrelated buckets not substituted");
var clamp = Parse("""{"rateLimits":{"primary":{"usedPercent":-5,"windowDurationMins":300},"secondary":{"usedPercent":110,"windowDurationMins":10080}}} """);
Check(clamp.FiveHour?.RemainingPercent == 100 && clamp.Weekly?.RemainingPercent == 0, "percentages clamped safely");
var cards = Parse("""{"rateLimitResetCredits":{"availableCount":3,"credits":[{"title":"later","status":"available","expiresAt":6000},{"title":"earlier","status":"available","expiresAt":4000},{"status":"available","expiresAt":null}]}} """);
Check(cards.AvailableCards == 3 && cards.Cards?[0].Title == "earlier" && cards.Cards?[2].ExpiresAt == null, "cards ordered; unknown expiry preserved");
Check(Parse("""{"rateLimitResetCredits":{"availableCount":2,"credits":null}} """).Cards == null, "count-only card response distinct from empty list");
Check(Parse("""{"rateLimitResetCredits":{"availableCount":0,"credits":[]}} """).Cards?.Length == 0, "empty list means no card details");
Check((UsageSnapshot.Empty with { SampledAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds()-181, Stale=false }).IsStale, "old snapshots marked stale");
Check((UsageSnapshot.Empty with { SampledAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds(), Stale=false }).ForDelivery().Stale == false, "fresh snapshots delivered as fresh");
Check(JsonSerializer.Deserialize<UsageSnapshot>(JsonSerializer.Serialize(s,UsageSnapshot.JsonOptions),UsageSnapshot.JsonOptions)?.Weekly?.RemainingPercent == 54.5, "desktop/phone contract roundtrip");
WorkBuddySnapshot WorkBuddy(string json, string summary = "{\"Packages\":[]}")
{
    using var rows = JsonDocument.Parse(json); using var totals = JsonDocument.Parse(summary);
    return WorkBuddySnapshot.Create(totals.RootElement, rows.RootElement.EnumerateArray(), 1_800_000_000);
}
const long wbNow = 1_800_000_000;
string Pack(string id, decimal? remaining, long? expiry, int status = 0) => JsonSerializer.Serialize(new { ResourceId=id, Status=status,
    CycleCapacityRemainPrecise=remaining, DeductionEndTime=expiry is long t ? (object)(t*1000) : null });
var wb = WorkBuddy("["+string.Join(',', new[] { Pack("due", 5.25m, wbNow+72*3600), Pack("later", 9, wbNow+72*3600+1),
    Pack("past", 8, wbNow-1), Pack("justExpired", 8, wbNow), Pack("used", 0, wbNow+10), Pack("unknown", null, wbNow+10),
    Pack("refunded", 9, wbNow+10,1), Pack("expiredStatus",9,wbNow+10,2), Pack("usedStatus",9,wbNow+10,3),
    Pack("due", 5.25m, wbNow+72*3600), Pack("unknownTime", 12, null) })+"]");
Check(wb.ExpiringSoon(wbNow).Length == 1 && wb.ExpiringSoon(wbNow)[0].Id == "due", "WorkBuddy 72-hour boundary; expired, empty and invalid packages excluded");
Check(wb.ExpiringSoon(wbNow+1)[0].Remaining == 5.25m, "WorkBuddy decimal remaining retained");
Check(wb.ExpiringSoon(wbNow+72*3600+1).Length == 0, "WorkBuddy reminder disappears at expiration");
Check(WorkBuddy("["+Pack("far",1,wbNow+4*86400)+"]").ExpiringSoon(wbNow).Length == 0, "WorkBuddy hidden outside three days");
Check(wb.Packages.Count(p=>p.Id=="due") == 1, "WorkBuddy duplicate resources deduplicated");
Check(wb.Packages.Single(p=>p.Id=="unknownTime").ExpiresAt == null, "WorkBuddy unknown expiry is not invented");
var cycle = WorkBuddy("""[{"ResourceId":"cycle","Status":0,"CapacityType":4,"CycleCapacityRemainPrecise":"500","DeductionEndTime":2049117964000,"CycleEndTime":"2026-11-30 23:59:59"}]""");
Check(cycle.Packages[0].ExpiresAt == new DateTimeOffset(2026,11,30,23,59,59,TimeSpan.FromHours(8)).ToUnixTimeSeconds(), "WorkBuddy cycle date uses China time and not distant subscription end");
var slice = WorkBuddy("""[{"ResourceId":"slice","Status":0,"CapacityType":4,"CycleCapacityRemainPrecise":"500","CycleEndTime":"2026-11-30 23:59:59","SlicePeriodUsageDetails":[{"SlicePeriodCapacityRemainPrecise":"18.5","SlicePeriodEndTime":"2026-11-01 23:59:59"}]}]""");
Check(slice.Packages[0].Remaining == 18.5m && slice.Packages[0].ExpiresAt == new DateTimeOffset(2026,11,1,23,59,59,TimeSpan.FromHours(8)).ToUnixTimeSeconds(), "WorkBuddy sliced credits use current slice balance and deadline");
var summary = WorkBuddy("[]", """{"Packages":[{"CycleRemainCapacity":"98.32000001"},{"CycleRemainCapacity":100}]}""");
Check(summary.TotalRemaining == 198.32000001m, "WorkBuddy precise summary aggregation");
Check((wb with { SampledAt=wbNow-901 }).IsStale(wbNow) && !(wb with { SampledAt=wbNow }).IsStale(wbNow), "WorkBuddy freshness tracked separately");
if (args.Contains("--live"))
{
    await using var client = new CodexClient();
    var live = await client.ReadAsync();
    Check(live.SampledAt != null && live.FiveHour != null && live.Weekly != null, "live Codex read succeeded");
    var again = await client.ReadAsync();
    Check(again.SampledAt != null, "persistent RPC supports another read");
}
if (args.Contains("--workbuddy-live"))
{
    var result = await new WorkBuddyClient().ReadAsync();
    Check(result.SampledAt != null && !result.Stale && result.TotalRemaining != null, "live WorkBuddy authenticated local IPC read succeeded");
    Console.WriteLine("WorkBuddy live result: " + JsonSerializer.Serialize(new { packageCount=result.Packages.Length,
        urgentCount=result.ExpiringSoon(DateTimeOffset.UtcNow.ToUnixTimeSeconds()).Length,
        nextExpiry=result.NextExpiry(DateTimeOffset.UtcNow.ToUnixTimeSeconds())?.ExpiresAt }));
}
Console.WriteLine($"{checks} checks passed.");
