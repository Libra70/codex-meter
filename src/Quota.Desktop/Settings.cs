using System;
using System.IO;
using System.Text.Json;

namespace Quota.Desktop;
public sealed class Settings
{
    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodexMeter");
    public double? Left { get; set; }
    public double? Top { get; set; }
    public bool Topmost { get; set; } = true;
    public bool AutoStart { get; set; }
    public bool SyncEnabled { get; set; }
    public bool WorkBuddyEnabled { get; set; } = true;
    public int Port { get; set; } = 28443;
    public int RefreshSeconds { get; set; } = 30;
    public static Settings Load() { try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(Path.Combine(Folder, "settings.json"))) ?? new(); } catch { return new(); } }
    public void Save() { Directory.CreateDirectory(Folder); File.WriteAllText(Path.Combine(Folder, "settings.json"), JsonSerializer.Serialize(this)); }
}
