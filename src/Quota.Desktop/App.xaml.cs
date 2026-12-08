using System;
using System.Threading;
using System.Windows;

namespace Quota.Desktop;
public partial class App : Application
{
    Mutex? mutex;
    protected override void OnStartup(StartupEventArgs e)
    {
        mutex = new Mutex(true, "Local\\CodexMeter.Desktop", out bool created);
        if (!created) { MessageBox.Show("额度悬浮窗已在运行，可从系统托盘打开。", "额度"); Shutdown(); return; }
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) => { MessageBox.Show("操作未完成：" + args.Exception.Message, "额度"); args.Handled = true; };
        MainWindow = new MainWindow(); MainWindow.Show();
    }
    protected override void OnExit(ExitEventArgs e) { mutex?.Dispose(); base.OnExit(e); }
}
