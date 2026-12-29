using Forms = System.Windows.Forms;

namespace DevEnv.Host.SigXor.Services;

/// <summary>
/// 截图前临时隐藏本程序会挡住画面的原生窗口（更新窗），截图结束或取消后恢复。
/// 主界面是 WebView2 窗口，捕获逻辑按「前台是否属于本进程」决定是否隐藏。
/// </summary>
public sealed class WindowVisibilityScope : IDisposable
{
    private readonly List<Forms.Form> _hidden = [];

    public int HiddenCount => _hidden.Count;

    public static WindowVisibilityScope HideOwnedWindows()
    {
        var scope = new WindowVisibilityScope();
        UpdateWindow? window = UpdateWindow.Current;
        if (window is null || window.IsDisposed || !window.Visible)
            return scope;

        try
        {
            window.Hide();
            scope._hidden.Add(window);
        }
        catch
        {
            // 窗口已销毁：忽略
        }
        return scope;
    }

    public void Restore()
    {
        foreach (Forms.Form window in _hidden)
        {
            try
            {
                if (!window.IsDisposed)
                    window.Show();
            }
            catch
            {
            }
        }
        _hidden.Clear();
    }

    public void Dispose() => Restore();
}
