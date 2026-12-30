using System.Text;
using SigxorToolbox.Core.LavaEnv.Models;
using SigxorToolbox.Core.LavaEnv.Services;

namespace SigxorToolbox.Core.LavaEnv;

/// <summary>
/// 熔岩环境嵌入宿主（SigxorToolbox / 燧岚工具箱）时的一次性初始化。
/// </summary>
public static class SigxorToolboxBootstrap
{
    private static int _initialized;

    public static void EnsureInitialized()
    {
        if (Interlocked.Exchange(ref _initialized, 1) != 0)
            return;

        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        LavaPaths.EnsureDirectories();
        AppServices.Config.Load();
    }
}
