using System.Text;
using SigxorToolbox.Core.LavaEnv.Services;
using SigxorToolbox.Core.Models;

namespace SigxorToolbox.Core.Services;

/// <summary>实用小工具：Hosts 编辑。</summary>
public sealed class UtilityService
{
    public static string HostsPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.System),
        "drivers", "etc", "hosts");

    public OperationResult GetHosts(out HostsFileView? view)
    {
        view = null;
        try
        {
            var text = File.Exists(HostsPath) ? File.ReadAllText(HostsPath, Encoding.UTF8) : string.Empty;
            view = new HostsFileView
            {
                Path = HostsPath,
                Text = text,
                CanWrite = ElevationHelper.IsAdministrator(),
            };
            return OperationResult.Success();
        }
        catch (Exception ex)
        {
            return OperationResult.Fail(ex.Message);
        }
    }

    /// <summary>读取 hosts 文件内容与可写状态（同步版本，便于 ViewModel 直接用）。</summary>
    public HostsFileView ReadHosts()
    {
        var result = GetHosts(out var view);
        return result.Ok && view is not null
            ? view
            : new HostsFileView { Path = HostsPath, Text = string.Empty, CanWrite = false };
    }

    public OperationResult SaveHosts(string text)
    {
        try
        {
            File.WriteAllText(HostsPath, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return OperationResult.Success("已保存");
        }
        catch (UnauthorizedAccessException)
        {
            return OperationResult.Fail("需要管理员权限");
        }
        catch (Exception ex)
        {
            return OperationResult.Fail(ex.Message);
        }
    }

    public OperationResult ElevateHosts() =>
        ElevationHelper.TryRunElevated(ElevationHelper.EditHostsArgument)
            ? OperationResult.Success("已请求管理员权限打开 Hosts 编辑")
            : OperationResult.Fail("用户取消了 UAC 或无法提权");
}