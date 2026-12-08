using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Quota.Core;
using Forms = System.Windows.Forms;

namespace Quota.Desktop;
public partial class MainWindow : Window
{
    readonly Settings settings = Settings.Load();
    readonly CodexClient codex = new();
    readonly WorkBuddyClient workBuddy = new();
    readonly CancellationTokenSource cancel = new();
    readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly Forms.NotifyIcon tray;
    readonly System.Drawing.Icon trayIcon;
    readonly SyncServer sync;
    UsageSnapshot current = UsageSnapshot.Empty;
    WorkBuddySnapshot workBuddyCurrent = WorkBuddySnapshot.Empty;
    bool workBuddyRefreshing;
    DateTime nextWorkBuddyPoll = DateTime.MinValue;
    bool refreshing;
    bool exiting;
    DateTime nextPoll = DateTime.MinValue;
    Window? settingsWindow;
    internal UsageSnapshot Current => current;
    public MainWindow()
    {
        InitializeComponent();
        Topmost = settings.Topmost;
        Directory.CreateDirectory(Settings.Folder);
        try { current = JsonSerializer.Deserialize<UsageSnapshot>(File.ReadAllText(Path.Combine(Settings.Folder, "usage-cache.json")), UsageSnapshot.JsonOptions) ?? current; } catch { }
        sync = new SyncServer(() => {
            var wb = workBuddyCurrent;
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            return current with { WorkBuddy = settings.WorkBuddyEnabled
                ? new WorkBuddyDelivery(wb.TotalRemaining, wb.NextExpiry(now)?.ExpiresAt, wb.SampledAt, wb.IsStale(now)) : null };
        }, () => Dispatcher.InvokeAsync(async () => { _ = RefreshWorkBuddyAsync(); await RefreshAsync(); }).Task.Unwrap());
        using (var iconStream = typeof(MainWindow).Assembly.GetManifestResourceStream("CodexMeter.TrayIcon") ?? throw new InvalidOperationException("缺少应用图标"))
        using (var icon = new System.Drawing.Icon(iconStream)) trayIcon = (System.Drawing.Icon)icon.Clone();
        tray = new Forms.NotifyIcon { Text = "额度 · Codex Meter", Visible = true, Icon = trayIcon };
        tray.DoubleClick += (_, _) => Dispatcher.Invoke(ShowMeter);
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("显示额度", null, (_, _) => Dispatcher.Invoke(ShowMeter));
        menu.Items.Add("立即刷新", null, (_, _) => Dispatcher.InvokeAsync(RefreshAllAsync));
        menu.Items.Add("设置 / 手机同步", null, (_, _) => Dispatcher.Invoke(OpenSettings));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出", null, (_, _) => Dispatcher.Invoke(Exit));
        tray.ContextMenuStrip = menu;
        clock.Tick += (_, _) => { RenderTime(); if (DateTime.UtcNow >= nextPoll) _ = RefreshAsync();
            if (DateTime.UtcNow >= nextWorkBuddyPoll) _ = RefreshWorkBuddyAsync(); };
        Closing += (_, e) => { if (!exiting) { e.Cancel = true; Hide(); } };
        LocationChanged += (_, _) => { if (IsLoaded) { settings.Left = Left; settings.Top = Top; settings.Save(); } };
    }
    async void OnLoaded(object sender, RoutedEventArgs e)
    {
        var area = SystemParameters.WorkArea;
        Left = Math.Clamp(settings.Left ?? area.Right - Width - 25, area.Left, Math.Max(area.Left, area.Right - Width));
        Top = Math.Clamp(settings.Top ?? area.Top + 70, area.Top, Math.Max(area.Top, area.Bottom - ActualHeight));
        Render();
        if (settings.SyncEnabled) { try { sync.Start(settings.Port); } catch { current = current with { Stale = true, Error = "手机同步端口无法启动，请在设置中重新启用。" }; } }
        if (Environment.GetCommandLineArgs().Contains("--open-settings")) OpenSettings();
        await Task.WhenAll(RefreshAsync(), RefreshWorkBuddyAsync()); clock.Start();
        if (Environment.GetCommandLineArgs().Contains("--smoke-test")) await SmokeTestAsync();
    }
    async Task RefreshWorkBuddyAsync()
    {
        if (workBuddyRefreshing || exiting || !settings.WorkBuddyEnabled) return;
        workBuddyRefreshing = true;
        try { workBuddyCurrent = await workBuddy.ReadAsync(cancel.Token); }
        catch (OperationCanceledException) { }
        catch (Exception e) { workBuddyCurrent = workBuddyCurrent with { Stale = true,
            Error = e is IOException ? e.Message : "WorkBuddy 查询失败，请确认客户端已启动并登录。" }; }
        finally
        {
            nextWorkBuddyPoll = DateTime.UtcNow.AddSeconds(workBuddyCurrent.Stale ? 60 : 300);
            workBuddyRefreshing = false; RenderWorkBuddy();
        }
    }
    void RenderWorkBuddy()
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var urgent = workBuddyCurrent.ExpiringSoon(now);
        WorkBuddyPanel.Visibility = settings.WorkBuddyEnabled && urgent.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (urgent.Length == 0) return;
        bool stale = workBuddyCurrent.IsStale(now);
        long at = urgent[0].ExpiresAt!.Value;
        decimal nextAmount = urgent.Where(p => p.ExpiresAt == at).Sum(p => p.Remaining);
        static string Amount(decimal value) => value < .01m ? "<0.01" : value.ToString("0.##");
        WorkBuddyText.Text = stale ? "WB · 临期积分待更新" : $"WB · {Amount(nextAmount)} 分 · {LocalTime(at, "MM/dd HH:mm")} 到期";
        string lines = string.Join("\n", urgent.Take(6).Select(p => $"{Amount(p.Remaining)} 分 · {LocalTime(p.ExpiresAt!.Value, "yyyy-MM-dd HH:mm")} 到期"));
        WorkBuddyPanel.ToolTip = "WorkBuddy · 未来 72 小时内到期\n" + lines + (urgent.Length > 6 ? $"\n另有 {urgent.Length - 6} 个临期积分包" : "")
            + "\n" + (stale ? "旧数据，余额待确认。" + workBuddyCurrent.Error : "最近检查：" + LocalTime(workBuddyCurrent.SampledAt!.Value, "MM-dd HH:mm:ss"));
    }
    string WorkBuddyStatus()
    {
        if (!settings.WorkBuddyEnabled) return "临期提醒已关闭";
        if (workBuddyRefreshing) return "正在检查 WorkBuddy…";
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (workBuddyCurrent.SampledAt is not long sampled) return workBuddyCurrent.Error ?? "尚未连接，请启动并登录 WorkBuddy";
        string check = "最近检查 " + LocalTime(sampled, "MM-dd HH:mm:ss");
        if (workBuddyCurrent.IsStale(now)) return (workBuddyCurrent.Error ?? "数据已超过 15 分钟") + "\n" + check;
        var next = workBuddyCurrent.NextExpiry(now);
        return check + "\n" + (next?.ExpiresAt is long at ? "最近到期 " + LocalTime(at, "MM-dd HH:mm") + "；仅在 72 小时内显示" : "没有已知到期时间且有余额的积分包");
    }
    async Task RefreshAsync()
    {
        if (refreshing || exiting) return;
        refreshing = true; RefreshMenuItem.IsEnabled = false;
        try
        {
            current = await codex.ReadAsync(cancel.Token);
            File.WriteAllText(Path.Combine(Settings.Folder, "usage-cache.json"), JsonSerializer.Serialize(current, UsageSnapshot.JsonOptions));
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { current = current with { Stale = true, Error = e is FileNotFoundException ? e.Message : "读取失败，30 秒后重试；请检查 Codex 登录与网络。" }; }
        finally { nextPoll = DateTime.UtcNow.AddSeconds(Math.Clamp(settings.RefreshSeconds, 15, 300)); refreshing = false; RefreshMenuItem.IsEnabled = true; Render(); }
    }
    void Render()
    {
        FivePercent.Text = Percent(current.FiveHour); WeekPercent.Text = Percent(current.Weekly);
        FiveBar.Value = current.FiveHour?.RemainingPercent ?? 0; WeekBar.Value = current.Weekly?.RemainingPercent ?? 0;
        FiveBar.Opacity = current.FiveHour?.RemainingPercent == null ? 0.25 : 1;
        WeekBar.Opacity = current.Weekly?.RemainingPercent == null ? 0.25 : 1;
        FiveBar.Foreground = Brush(current.FiveHour?.RemainingPercent <= 15 ? "#F5B879" : "#6EE7C2");
        WeekBar.Foreground = Brush(current.Weekly?.RemainingPercent <= 15 ? "#F5B879" : "#8FBAF7");
        FiveReset.Text = ResetText(current.FiveHour); WeekReset.Text = ResetText(current.Weekly);
        CardSummary.Text = $"重置卡 {current.AvailableCards?.ToString() ?? "—"} {(CardPanel.Visibility == Visibility.Visible ? "⌄" : "›")}";
        CardRows.Children.Clear();
        if (current.Cards == null) AddCardText(current.AvailableCards > 0 ? "暂未返回到期明细" : "暂未返回重置卡信息");
        else if (current.Cards.Length == 0) AddCardText("暂无可用重置卡");
        else foreach (var card in current.Cards)
        {
            AddCardText(card.Title.Contains("Full reset", StringComparison.OrdinalIgnoreCase) ? "五小时 + 周额度重置卡" : card.Title);
            AddCardText(card.ExpiresAt is long at ? LocalTime(at, "yyyy-MM-dd HH:mm") + " 到期" + (at <= DateTimeOffset.UtcNow.ToUnixTimeSeconds() ? "（已过期）" : "") : "到期时间未知", "#96B2BD");
        }
        if (current.Cards != null && current.AvailableCards > current.Cards.Length) AddCardText("仅显示服务已返回的部分卡片");
        AddCardText("仅查看有效期", "#748B96");
        RenderTime();
        tray.Text = $"Codex · 5h {Percent(current.FiveHour)} · 周 {Percent(current.Weekly)}";
    }
    void AddCardText(string text, string color = "#D8E4E7") => CardRows.Children.Add(new TextBlock { Text = text, Foreground = Brush(color), FontSize = 10, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) });
    static SolidColorBrush Brush(string color) => new((Color)ColorConverter.ConvertFromString(color));
    internal static string Percent(UsageWindow? w) => w?.RemainingPercent is double value ? value.ToString("0.#") + "%" : "—";
    internal static string LocalTime(long at, string fmt) { try { return DateTimeOffset.FromUnixTimeSeconds(at).ToLocalTime().ToString(fmt); } catch { return "时间未知"; } }
    static string ResetText(UsageWindow? w)
    {
        if (w?.ResetsAt is not long at) return "时间未知";
        try { return DateTimeOffset.FromUnixTimeSeconds(at).ToLocalTime().Date == DateTime.Today ? LocalTime(at, "HH:mm") + " 重置" : LocalTime(at, "MM/dd HH:mm"); }
        catch { return "时间未知"; }
    }
    static string Countdown(UsageWindow? w)
    {
        if (w?.ResetsAt is not long at) return "";
        long remaining = at - DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (remaining <= 0) return "已到重置时间，等待服务更新";
        var t = TimeSpan.FromSeconds(remaining);
        return t.TotalDays >= 1 ? $"还有 {t.Days} 天 {t.Hours} 小时 {t.Minutes} 分钟" : $"还有 {t.Hours} 小时 {t.Minutes} 分 {t.Seconds:00} 秒";
    }
    void RenderTime()
    {
        FiveReset.ToolTip = "五小时额度 · " + Countdown(current.FiveHour) + "\n重置于 " + (current.FiveHour?.ResetsAt is long fiveAt ? LocalTime(fiveAt, "yyyy-MM-dd HH:mm:ss") : "未知");
        WeekReset.ToolTip = "周额度 · " + Countdown(current.Weekly) + "\n重置于 " + (current.Weekly?.ResetsAt is long weekAt ? LocalTime(weekAt, "yyyy-MM-dd HH:mm:ss") : "未知");
        bool stale = current.IsStale;
        StatusDot.Fill = Brush(stale ? "#F5B879" : "#6EE7C2");
        string age = current.SampledAt is long at ? $"{Math.Max(0, DateTimeOffset.UtcNow.ToUnixTimeSeconds() - at)} 秒前更新" : "尚未更新";
        StatusText.Text = stale ? (current.SampledAt is null ? "未连接" : "旧数据") : age;
        string detail = stale ? (current.Error ?? "数据已超过 3 分钟，请检查网络") + " · " + age : age + " · 每 30 秒同步";
        StatusText.ToolTip = detail; StatusDot.ToolTip = detail;
        RenderWorkBuddy();
    }
    void DragHeader(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source)
            for (DependencyObject? node = source; node != null; node = VisualTreeHelper.GetParent(node))
                if (node is System.Windows.Controls.Primitives.ButtonBase) return;
        try { DragMove(); } catch { }
    }
    void MenuClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.ContextMenu is { } menu) { menu.PlacementTarget = button; menu.IsOpen = true; }
    }
    void ExitClick(object sender, RoutedEventArgs e) => Exit();
    Task RefreshAllAsync() => Task.WhenAll(RefreshAsync(), RefreshWorkBuddyAsync());
    async void RefreshClick(object sender, RoutedEventArgs e) => await RefreshAllAsync();
    void HideClick(object sender, RoutedEventArgs e) => Hide();
    void SettingsClick(object sender, RoutedEventArgs e) => OpenSettings();
    void CardsClick(object sender, RoutedEventArgs e) { CardPanel.Visibility = CardPanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible; Render(); }
    void ShowMeter() { Show(); WindowState = WindowState.Normal; Activate(); }
    void OpenSettings()
    {
        if (settingsWindow != null) { settingsWindow.Activate(); return; }
        var w = new SettingsWindow(settings, sync, value => Topmost = value, WorkBuddyStatus, () =>
        { RenderWorkBuddy(); if (settings.WorkBuddyEnabled) _ = RefreshWorkBuddyAsync(); });
        settingsWindow = w; w.Closed += (_, _) => settingsWindow = null; w.Show();
    }
    void Exit()
    {
        exiting = true; clock.Stop(); cancel.Cancel(); sync.Dispose(); _ = codex.DisposeAsync(); tray.Visible = false; tray.Dispose(); trayIcon.Dispose();
        settingsWindow?.Close(); Application.Current.Shutdown();
    }
    async Task SmokeTestAsync()
    {
        string output = Path.Combine(AppContext.BaseDirectory, "smoke-result.json");
        try
        {
            string folder = Path.Combine(AppContext.BaseDirectory, "preview"); Directory.CreateDirectory(folder);
            void Capture(string filename)
            {
                UpdateLayout();
                var bmp = new RenderTargetBitmap((int)Math.Ceiling(ActualWidth * 2), (int)Math.Ceiling(ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
                bmp.Render(this); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp));
                using var f = File.Create(Path.Combine(folder, filename)); png.Save(f);
            }
            CardPanel.Visibility = Visibility.Collapsed; Render(); Capture("desktop.png");
            double compactWidth = ActualWidth, compactHeight = ActualHeight;
            CardPanel.Visibility = Visibility.Visible; Render(); Capture("desktop-details.png");
            // Synthetic data is confined to preview generation; it never enters the real monitor state.
            var actualWorkBuddy = workBuddyCurrent;
            workBuddyCurrent = new WorkBuddySnapshot(DateTimeOffset.UtcNow.ToUnixTimeSeconds(), null,
                [new WorkBuddyPackage("preview-later", "未来积分示例", 12.5m, DateTimeOffset.UtcNow.AddDays(4).ToUnixTimeSeconds())]);
            CardPanel.Visibility = Visibility.Collapsed; RenderWorkBuddy(); Capture("desktop-quiet-example.png");
            bool workBuddyHiddenOutsideWindow = WorkBuddyPanel.Visibility == Visibility.Collapsed;
            workBuddyCurrent = new WorkBuddySnapshot(DateTimeOffset.UtcNow.ToUnixTimeSeconds(), null,
                [new WorkBuddyPackage("preview", "临期示例", 12.5m, DateTimeOffset.UtcNow.AddDays(2).ToUnixTimeSeconds())]);
            CardPanel.Visibility = Visibility.Collapsed; RenderWorkBuddy(); Capture("desktop-workbuddy-example.png");
            bool workBuddyVisibleWhenDue = WorkBuddyPanel.Visibility == Visibility.Visible;
            workBuddyCurrent = workBuddyCurrent with { Packages = [workBuddyCurrent.Packages[0] with { Remaining = 0 }] };
            RenderWorkBuddy(); bool workBuddyHiddenWhenSpent = WorkBuddyPanel.Visibility == Visibility.Collapsed;
            workBuddyCurrent = actualWorkBuddy; RenderWorkBuddy();
            bool wasRunning = sync.Running;
            if (!wasRunning) sync.Start(settings.Port);
            using var client = new System.Net.Http.HttpClient(new System.Net.Http.HttpClientHandler { UseProxy = false, ServerCertificateCustomValidationCallback = (_, c, _, _) => c != null && Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(c.RawData)).Equals(sync.Fingerprint, StringComparison.OrdinalIgnoreCase) });
            string url = $"https://127.0.0.1:{settings.Port}/v1/usage";
            var unauth = await client.GetAsync(url);
            client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", new string('0', 64));
            var wrongToken = await client.GetAsync(url);
            var pair = new Uri(sync.PairingCode("127.0.0.1", settings.Port));
            string token = pair.Query.Split('&').First(x => x.StartsWith("token=")).Substring(6);
            client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            string body = await client.GetStringAsync(url);
            using var parsed = JsonDocument.Parse(body);
            var writeAttempt = await client.PostAsync($"https://127.0.0.1:{settings.Port}/v1/reset", new System.Net.Http.StringContent("{}"));
            var otherRoute = await client.GetAsync($"https://127.0.0.1:{settings.Port}/anything");
            var result = new { readSucceeded = current.SampledAt != null && !current.IsStale, unauthenticatedRejected = unauth.StatusCode == System.Net.HttpStatusCode.Unauthorized,
                wrongTokenRejected = wrongToken.StatusCode == System.Net.HttpStatusCode.Unauthorized,
                noWriteRoute = writeAttempt.StatusCode == System.Net.HttpStatusCode.NotFound,
                unknownRouteRejected = otherRoute.StatusCode == System.Net.HttpStatusCode.NotFound,
                mobileReadSucceeded = parsed.RootElement.GetProperty("schemaVersion").GetInt32() == 1,
                noCredentialsInResponse = !body.Contains("access_token") && !body.Contains("refresh_token") && !body.Contains(token),
                compactWidth, compactHeight, cardCount = current.AvailableCards,
                workBuddyReadSucceeded = workBuddyCurrent.SampledAt != null && !workBuddyCurrent.Stale,
                workBuddyUrgentCount = workBuddyCurrent.ExpiringSoon(DateTimeOffset.UtcNow.ToUnixTimeSeconds()).Length,
                workBuddyHiddenOutsideWindow, workBuddyVisibleWhenDue, workBuddyHiddenWhenSpent,
                progressBarWidth = FiveBar.ActualWidth };
            File.WriteAllText(output, JsonSerializer.Serialize(result));
            if (!wasRunning) sync.Stop();
        }
        catch (Exception e) { File.WriteAllText(output, JsonSerializer.Serialize(new { error = e.GetType().Name, message = e.Message, inner = e.InnerException?.Message })); }
        Exit();
    }
}
