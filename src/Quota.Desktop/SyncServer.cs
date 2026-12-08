using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.AccessControl;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Quota.Core;

namespace Quota.Desktop;

public sealed class SyncServer : IDisposable
{
    readonly X509Certificate2 cert;
    readonly Func<UsageSnapshot> snapshot;
    readonly Func<Task>? refresh;
    readonly SemaphoreSlim slots = new(8, 8);
    TcpListener? listener;
    CancellationTokenSource? cancel;
    string token;
    public string Fingerprint => Convert.ToHexString(SHA256.HashData(cert.RawData)).ToLowerInvariant();
    public bool Running => listener != null;

    public SyncServer(Func<UsageSnapshot> snapshot, Func<Task>? refresh = null)
    {
        this.snapshot = snapshot;
        this.refresh = refresh;
        Directory.CreateDirectory(Settings.Folder);
        // Pairing token and private key are accessible only to this Windows user and SYSTEM.
        var acl = new DirectorySecurity();
        acl.SetAccessRuleProtection(true, false);
        acl.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(Settings.Folder).SetAccessControl(acl);
        string keyFile = Path.Combine(Settings.Folder, "sync-key.pfx");
        if (!File.Exists(keyFile))
        {
            using var rsa = RSA.Create(2048);
            var request = new CertificateRequest("CN=CodexMeter Local Sync", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
            using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
            File.WriteAllBytes(keyFile, created.Export(X509ContentType.Pfx));
        }
        // Windows Schannel needs a user key container for server-side TLS.
        cert = X509CertificateLoader.LoadPkcs12FromFile(keyFile, null, X509KeyStorageFlags.UserKeySet);
        string tokenFile = Path.Combine(Settings.Folder, "sync-token.txt");
        if (!File.Exists(tokenFile)) File.WriteAllText(tokenFile, NewToken());
        token = File.ReadAllText(tokenFile).Trim();
    }
    static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
    public void RotateToken() { token = NewToken(); File.WriteAllText(Path.Combine(Settings.Folder, "sync-token.txt"), token); }
    public string PairingCode(string host, int port) => $"codexmeter://pair?host={Uri.EscapeDataString(host)}&port={port}&token={token}&fp={Fingerprint}";
    public static string[] Addresses() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
        .SelectMany(n => n.GetIPProperties().UnicastAddresses)
        .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address))
        .Select(a => a.Address.ToString()).Distinct().DefaultIfEmpty("127.0.0.1").ToArray();

    public void Start(int port)
    {
        if (Running) return;
        cancel = new CancellationTokenSource();
        var server = new TcpListener(IPAddress.Any, port);
        server.Start(8); listener = server;
        _ = AcceptAsync(server, cancel.Token);
    }
    async Task AcceptAsync(TcpListener server, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var client = await server.AcceptTcpClientAsync(ct);
                if (!slots.Wait(0)) { client.Dispose(); continue; }
                _ = HandleAsync(client, ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (SocketException) { }
        catch (ObjectDisposedException) { }
    }
    async Task HandleAsync(TcpClient client, CancellationToken parent)
    {
        using (client)
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(parent))
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(35));
            try
            {
                using var ssl = new SslStream(client.GetStream(), false);
                await ssl.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = cert,
                    EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13, ClientCertificateRequired = false }, timeout.Token);
                // Bound request headers so an unauthenticated client cannot consume unlimited memory.
                var buffer = new byte[8192]; int size = 0;
                while (size < buffer.Length)
                {
                    int n = await ssl.ReadAsync(buffer.AsMemory(size, 1), timeout.Token);
                    if (n == 0) return;
                    size += n;
                    if (size >= 4 && buffer[size - 4] == 13 && buffer[size - 3] == 10 && buffer[size - 2] == 13 && buffer[size - 1] == 10) break;
                }
                if (size == buffer.Length) return;
                string[] lines = Encoding.ASCII.GetString(buffer, 0, size).Split("\r\n");
                var auth = lines.FirstOrDefault(x => x.StartsWith("Authorization:", StringComparison.OrdinalIgnoreCase));
                var expected = Encoding.ASCII.GetBytes("Bearer " + token);
                var provided = Encoding.ASCII.GetBytes(auth?.Substring(14).Trim() ?? "");
                bool allowed = CryptographicOperations.FixedTimeEquals(expected, provided);
                bool forceRefresh = lines[0] == "GET /v1/refresh HTTP/1.1" || lines[0] == "GET /v1/refresh HTTP/1.0";
                bool correctRoute = forceRefresh || lines[0] == "GET /v1/usage HTTP/1.1" || lines[0] == "GET /v1/usage HTTP/1.0";
                if (allowed && forceRefresh && refresh != null) await refresh().WaitAsync(timeout.Token);
                string status = !allowed ? "401 Unauthorized" : !correctRoute ? "404 Not Found" : "200 OK";
                string body = !allowed ? "{\"error\":\"unauthorized\"}" : !correctRoute ? "{\"error\":\"not_found\"}" : JsonSerializer.Serialize(snapshot().ForDelivery(), UsageSnapshot.JsonOptions);
                byte[] data = Encoding.UTF8.GetBytes(body);
                byte[] header = Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: application/json; charset=utf-8\r\nCache-Control: no-store\r\nContent-Length: {data.Length}\r\nConnection: close\r\n\r\n");
                await ssl.WriteAsync(header, timeout.Token); await ssl.WriteAsync(data, timeout.Token);
            }
            catch (Exception e) when (e is IOException or AuthenticationException or OperationCanceledException or SocketException or ObjectDisposedException) { }
            finally { slots.Release(); }
        }
    }
    public void Stop() { cancel?.Cancel(); listener?.Stop(); listener = null; cancel?.Dispose(); cancel = null; }
    public void Dispose() { Stop(); cert.Dispose(); }
}
