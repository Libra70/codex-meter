using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using Quota.Core;
using Quota.Desktop;

// Exercise the actual TLS handler without printing the existing pairing credential.
int calls = 0;
long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
var data = UsageSnapshot.Empty with { SampledAt = now, Stale = false,
    WorkBuddy = new WorkBuddyDelivery(860, now + 86400, now, false) };
using var server = new SyncServer(() => data, () => { Interlocked.Increment(ref calls); return Task.CompletedTask; });
using var reservation = new TcpListener(IPAddress.Loopback, 0);
reservation.Start(); int port = ((IPEndPoint)reservation.LocalEndpoint).Port; reservation.Stop();
server.Start(port);
using var http = new HttpClient(new HttpClientHandler { UseProxy = false,
    ServerCertificateCustomValidationCallback = (_, cert, _, _) => cert != null &&
        Convert.ToHexString(SHA256.HashData(cert.RawData)).Equals(server.Fingerprint, StringComparison.OrdinalIgnoreCase) });
string root = $"https://127.0.0.1:{port}";
var forbidden = await http.GetAsync(root + "/v1/refresh");
if (forbidden.StatusCode != HttpStatusCode.Unauthorized || calls != 0) throw new Exception("unauthenticated refresh was not rejected");
var pair = new Uri(server.PairingCode("127.0.0.1", port));
string token = pair.Query.Split('&').First(x => x.StartsWith("token=")).Substring(6);
http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
using var normal = JsonDocument.Parse(await http.GetStringAsync(root + "/v1/usage"));
if (calls != 0 || normal.RootElement.GetProperty("workBuddy").GetProperty("totalRemaining").GetInt32() != 860)
    throw new Exception("usage changed refresh state or lost WorkBuddy data");
using var refreshed = JsonDocument.Parse(await http.GetStringAsync(root + "/v1/refresh"));
if (calls != 1 || refreshed.RootElement.GetProperty("schemaVersion").GetInt32() != 1) throw new Exception("authorized refresh failed");
Console.WriteLine("PASS: authenticated TLS, unauthorized refresh rejection, source refresh callback, WorkBuddy delivery");
