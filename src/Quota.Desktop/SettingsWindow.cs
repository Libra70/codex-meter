using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Quota.Desktop;
public sealed class SettingsWindow : Window
{
    public SettingsWindow(Settings settings, SyncServer sync, Action<bool> setTopmost, Func<string> workBuddyStatus, Action workBuddyChanged)
    {
        Title = "额度 · 设置与手机同步"; Width = 470; SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize; Background = new SolidColorBrush(Color.FromRgb(21, 34, 42));
        WindowStartupLocation = WindowStartupLocation.CenterScreen; FontFamily = new FontFamily("Microsoft YaHei UI");
        MaxHeight = Math.Max(400, SystemParameters.WorkArea.Height - 40);
        var panel = new StackPanel { Margin = new Thickness(24) };
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        void Text(string t, int size = 12) => panel.Children.Add(new TextBlock { Text = t, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 6) });
        Text("让额度留在视线里", 20);
        var top = new CheckBox { Content = "悬浮窗始终置顶", IsChecked = settings.Topmost }; panel.Children.Add(top);
        top.Click += (_, _) => { settings.Topmost = top.IsChecked == true; setTopmost(settings.Topmost); settings.Save(); };
        var auto = new CheckBox { Content = "登录 Windows 时启动", IsChecked = settings.AutoStart }; panel.Children.Add(auto);
        auto.Click += (_, _) =>
        {
            using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
            if (auto.IsChecked == true) key.SetValue("CodexMeter", "\"" + Environment.ProcessPath + "\""); else key.DeleteValue("CodexMeter", false);
            settings.AutoStart = auto.IsChecked == true; settings.Save();
        };
        Text("WorkBuddy 临期提醒", 17);
        var buddy = new CheckBox { Content = "仅在积分将于 72 小时内到期时显示", IsChecked = settings.WorkBuddyEnabled }; panel.Children.Add(buddy);
        buddy.Click += (_, _) => { settings.WorkBuddyEnabled = buddy.IsChecked == true; settings.Save(); workBuddyChanged(); };
        var buddyStatus = new TextBlock { Text = workBuddyStatus(), TextWrapping = TextWrapping.Wrap, FontSize = 11, Margin = new Thickness(0, 4, 0, 8) }; panel.Children.Add(buddyStatus);
        var buddyRefresh = new Button { Content = "检查 WorkBuddy", HorizontalAlignment = HorizontalAlignment.Left }; panel.Children.Add(buddyRefresh);
        buddyRefresh.Click += (_, _) => workBuddyChanged();
        Text("需保持 WorkBuddy 客户端已启动并登录。每 5 分钟只读检查；没有临期积分时不占小窗空间。", 10);
        var statusClock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        statusClock.Tick += (_, _) => buddyStatus.Text = workBuddyStatus();
        Loaded += (_, _) => statusClock.Start(); Closed += (_, _) => statusClock.Stop();
        Text("手机同步", 17);
        Text("电脑与手机需能互相访问（同一 Wi-Fi，或同一私人 VPN）。同步只包含额度和重置时间。电脑休眠或程序退出时，手机会标记数据过期。");
        var enable = new CheckBox { Content = "启用加密手机同步", IsChecked = sync.Running }; panel.Children.Add(enable);
        var address = new ComboBox { IsEditable = true, ItemsSource = SyncServer.Addresses(), SelectedIndex = 0, Margin = new Thickness(0, 8, 0, 8) }; panel.Children.Add(address);
        var code = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Height = 82, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(8), Background = new SolidColorBrush(Color.FromRgb(29, 48, 56)), Foreground = Brushes.White, BorderThickness = new Thickness(0), FontSize = 10 }; panel.Children.Add(code);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 11, Margin = new Thickness(0, 8, 0, 10) }; panel.Children.Add(status);
        void Update() { code.Text = sync.Running ? sync.PairingCode(address.Text.Trim(), settings.Port) : "启用同步后显示配对码"; status.Text = sync.Running ? $"监听端口 {settings.Port}。在安卓 App 中粘贴此配对码。若 Windows 询问防火墙权限，请仅允许专用网络。" : "手机同步已关闭。"; }
        address.SelectionChanged += (_, _) => Dispatcher.BeginInvoke(Update); address.LostFocus += (_, _) => Update();
        enable.Click += (_, _) =>
        {
            try { if (enable.IsChecked == true) sync.Start(settings.Port); else sync.Stop(); settings.SyncEnabled = sync.Running; settings.Save(); Update(); }
            catch { enable.IsChecked = false; status.Text = "无法启用同步，端口可能已被其他程序占用。"; }
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal }; panel.Children.Add(row);
        var copy = new Button { Content = "复制配对码", Margin = new Thickness(0, 0, 10, 0) }; row.Children.Add(copy);
        copy.Click += async (_, _) =>
        {
            if (!sync.Running) return;
            Update();
            string value = code.Text;
            copy.IsEnabled = false;
            try
            {
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    if (!sync.Running || code.Text != value) { status.Text = "同步状态或地址已变化，请重新复制。"; return; }
                    try { Clipboard.SetText(value); status.Text = "配对码已复制。只发送给你自己的手机。"; return; }
                    catch (ExternalException) when (attempt < 4) { await Task.Delay(200); }
                }
            }
            catch (ExternalException)
            {
                code.Focus(); code.SelectAll();
                status.Text = "剪贴板正被其他程序占用，已选中配对码。稍后点击复制，或按 Ctrl+C 手动复制。";
            }
            finally { copy.IsEnabled = true; }
        };
        var rotate = new Button { Content = "撤销旧配对" }; row.Children.Add(rotate);
        rotate.Click += (_, _) => { sync.RotateToken(); Update(); status.Text = "旧配对已失效，请用新配对码重新连接手机。"; };
        Text("桌面每 30 秒读取一次；倒计时每秒更新。重置卡仅展示有效期。", 10);
        Text($"版本 {typeof(SettingsWindow).Assembly.GetName().Version?.ToString(3)} · 额度 / Codex Meter", 10);
        Loaded += (_, _) => Update();
    }
}
