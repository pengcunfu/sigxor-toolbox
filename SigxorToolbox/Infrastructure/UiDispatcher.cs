using System.Windows.Threading;

namespace SigxorToolbox.Host.Infrastructure;

/// <summary>
/// UI 线程调度：后台线程（钩子回调 / 下载任务 / 定时器 / WebView2 事件续延）
/// 把工作投递回 WPF Dispatcher。在 <see cref="App"/> 构造时（消息循环启动前）初始化，
/// 进程内只有一个 UI 线程。
/// </summary>
internal static class UiDispatcher
{
    private static Dispatcher? _dispatcher;

    /// <summary>记录当前线程的 WPF Dispatcher 并安装 Dispatcher 同步上下文。</summary>
    public static void Initialize()
    {
        _dispatcher = Dispatcher.CurrentDispatcher;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(_dispatcher));
    }

    /// <summary>当前是否已在 UI 线程。</summary>
    public static bool CheckAccess() => _dispatcher is null || _dispatcher.CheckAccess();

    /// <summary>把动作排进 UI 线程消息队列（总是异步，等价于 Dispatcher.BeginInvoke）。</summary>
    public static void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var dispatcher = _dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted)
        {
            action();
            return;
        }

        dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() => Run(action)));
    }

    /// <summary>把动作交给 UI 线程执行；已在 UI 线程时直接执行，否则阻塞等待。</summary>
    public static void Send(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var dispatcher = _dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess() || dispatcher.HasShutdownStarted)
        {
            action();
            return;
        }

        dispatcher.Invoke(DispatcherPriority.Normal, new Action(() => Run(action)));
    }

    private static void Run(Action action)
    {
        try
        {
            action();
        }
        catch
        {
            // 后台线程投递的 UI 动作异常不能冒泡到消息循环
        }
    }
}
