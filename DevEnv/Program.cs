using DevEnv.Core.Updates;
using DevEnv.Host.Infrastructure;
using Forms = System.Windows.Forms;

namespace DevEnv.Host;

/// <summary>
/// 自定义入口：先分发 <c>--updater</c> 助手模式（不创建窗体、不抢单实例锁），
/// 否则解析更新重启参数并启动 WinForms + WebView2 宿主。
/// </summary>
public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (args.Length > 0 && string.Equals(args[0], "--updater", StringComparison.OrdinalIgnoreCase))
        {
            Environment.ExitCode = Updater.Run(args.Skip(1).ToArray());
            return;
        }

        UpdateStartupHooks.ParseArgs(args);

        Forms.Application.SetHighDpiMode(Forms.HighDpiMode.PerMonitorV2);
        Forms.Application.EnableVisualStyles();
        Forms.Application.SetCompatibleTextRenderingDefault(false);
        Forms.Application.SetUnhandledExceptionMode(Forms.UnhandledExceptionMode.CatchException);
        UiDispatcher.Initialize();

        using var app = new HostApplication(args);
        Forms.Application.Run(app);
    }
}
