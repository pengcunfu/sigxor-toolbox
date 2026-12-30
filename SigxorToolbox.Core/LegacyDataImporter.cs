namespace SigxorToolbox.Core;

/// <summary>
/// 旧数据目录的只读导入：只把目标目录里缺失的文件复制过去，不覆盖已有文件，
/// 不修改、不删除源目录中的任何内容。失败不抛异常，不阻塞启动。
/// </summary>
public static class LegacyDataImporter
{
    /// <summary>
    /// 把 <paramref name="source"/> 下缺失于 <paramref name="destination"/> 的文件复制过去。
    /// 幂等：重复调用不会重复复制；<paramref name="excludedDirectoryNames"/> 中的子目录跳过。
    /// 返回本次复制的文件数。
    /// </summary>
    public static int ImportDirectoryReadOnly(
        string source,
        string destination,
        IReadOnlyCollection<string>? excludedDirectoryNames = null)
    {
        if (string.IsNullOrWhiteSpace(source)
            || string.IsNullOrWhiteSpace(destination)
            || !Directory.Exists(source))
        {
            return 0;
        }

        var excluded = new HashSet<string>(
            excludedDirectoryNames ?? [],
            StringComparer.OrdinalIgnoreCase);

        try
        {
            return ImportCore(source, destination, excluded);
        }
        catch
        {
            // 导入失败不影响启动
            return 0;
        }
    }

    private static int ImportCore(string source, string destination, HashSet<string> excluded)
    {
        int copied = 0;
        try
        {
            Directory.CreateDirectory(destination);
        }
        catch
        {
            return 0;
        }

        IEnumerable<string> files;
        try
        {
            files = Directory.EnumerateFiles(source);
        }
        catch
        {
            files = [];
        }

        foreach (string file in files)
        {
            try
            {
                string target = Path.Combine(destination, Path.GetFileName(file));
                if (File.Exists(target))
                    continue;

                File.Copy(file, target, overwrite: false);
                copied++;
            }
            catch
            {
                // 单个文件失败（被占用、无权限等）不影响其余文件
            }
        }

        IEnumerable<string> directories;
        try
        {
            directories = Directory.EnumerateDirectories(source);
        }
        catch
        {
            directories = [];
        }

        foreach (string directory in directories)
        {
            string name = Path.GetFileName(directory);
            if (excluded.Contains(name))
                continue;

            copied += ImportCore(directory, Path.Combine(destination, name), excluded);
        }

        return copied;
    }
}
