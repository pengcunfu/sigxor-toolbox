namespace DevEnv.Host.Infrastructure;

/// <summary>
/// UI 线程调度：后台线程（钩子回调 / 下载任务 / 定时器）把工作投递回 WinForms 消息循环。
/// 在 <see cref="Program.Main"/> 启动消息循环前初始化，进程内只有一个 UI 线程。
/// </summary>
internal static class UiDispatcher
{
    private static SynchronizationContext? _context;
    private static int _uiThreadId = Environment.CurrentManagedThreadId;

    /// <summary>记录当前线程为 UI 线程并安装 WinForms 同步上下文。</summary>
    public static void Initialize()
    {
        _uiThreadId = Environment.CurrentManagedThreadId;
        _context = new System.Windows.Forms.WindowsFormsSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(_context);
    }

    /// <summary>当前是否已在 UI 线程。</summary>
    public static bool CheckAccess() => Environment.CurrentManagedThreadId == _uiThreadId;

    /// <summary>把动作排进 UI 消息队列（总是异步，与 WPF Dispatcher.BeginInvoke 行为一致）。</summary>
    public static void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var context = _context;
        if (context is null)
        {
            action();
            return;
        }

        context.Post(static state => Run((Action)state!), action);
    }

    /// <summary>把动作交给 UI 线程执行；已在 UI 线程时直接执行，否则阻塞等待。</summary>
    public static void Send(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (CheckAccess() || _context is null)
        {
            action();
            return;
        }

        _context.Send(static state => Run((Action)state!), action);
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
