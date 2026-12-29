using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace DevEnv.Host.Infrastructure;

/// <summary>单实例：二次启动时通过命名事件唤醒已有主窗（WPF 下由 Dispatcher 回到 UI 线程）。</summary>
internal static class SingleInstance
{
    private const string MutexName = @"Local\FNSoftware.DevEnv.SingleInstance";
    private const string ActivateEventName = @"Local\FNSoftware.DevEnv.Activate";

    private static Mutex? _mutex;
    private static EventWaitHandle? _activateEvent;
    private static CancellationTokenSource? _cts;

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(uint dwProcessId);

    public static bool TryStartAsPrimary()
    {
        _mutex = new Mutex(true, MutexName, out var createdNew);
        if (createdNew)
        {
            _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
            return true;
        }

        try
        {
            using var activate = EventWaitHandle.OpenExisting(ActivateEventName);
            AllowSetForegroundWindow(0xffffffff);
            activate.Set();
        }
        catch
        {
            // ignore
        }

        _mutex.Dispose();
        _mutex = null;
        return false;
    }

    /// <summary>
    /// 是否有正式实例正在运行（持有单实例互斥锁）。开发模式用它判断要不要注册
    /// 全局热键：没有正式实例时可以正常注册，和正式版并存时让出热键避免两边同时响应。
    /// </summary>
    public static bool IsPrimaryRunning()
    {
        try
        {
            using var existing = Mutex.OpenExisting(MutexName);
            return true;
        }
        catch (WaitHandleCannotBeOpenedException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            // 名称存在但当前权限打不开，保守视为正式实例已在运行
            return true;
        }
    }

    /// <summary>后台等待唤醒事件，命中后经 <paramref name="dispatcher"/> 回到 UI 线程执行。</summary>
    public static void StartActivateListener(Dispatcher dispatcher, Action activate)
    {
        if (_activateEvent is null)
            return;

        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _ = Task.Run(() =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    if (!_activateEvent.WaitOne(500))
                        continue;
                    if (token.IsCancellationRequested)
                        break;
                    dispatcher.InvokeAsync(activate, DispatcherPriority.Normal);
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }, token);
    }

    public static void Dispose()
    {
        try { _cts?.Cancel(); } catch { /* ignore */ }
        try { _cts?.Dispose(); } catch { /* ignore */ }
        try { _activateEvent?.Dispose(); } catch { /* ignore */ }
        try
        {
            _mutex?.ReleaseMutex();
            _mutex?.Dispose();
        }
        catch
        {
            // ignore
        }

        _cts = null;
        _activateEvent = null;
        _mutex = null;
    }
}