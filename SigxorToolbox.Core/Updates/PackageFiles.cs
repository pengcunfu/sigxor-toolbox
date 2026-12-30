using System.IO.Compression;
using System.Security.Cryptography;

namespace SigxorToolbox.Core.Updates;

/// <summary>更新包校验与安全解压工具（原可选组件安装器里的通用实现）。</summary>
public static class PackageFiles
{
    public static async Task<bool> MatchesSha256Async(
        string filePath,
        string expectedSha256,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(expectedSha256))
            return true;

        await using FileStream stream = File.OpenRead(filePath);
        byte[] hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        string actual = Convert.ToHexString(hash).ToLowerInvariant();
        return string.Equals(actual, expectedSha256.Trim().ToLowerInvariant(), StringComparison.Ordinal);
    }

    /// <summary>解压 zip，并拒绝任何逃逸到目标目录之外的条目（zip-slip）。</summary>
    public static void ExtractZipSafe(string zipPath, string destination)
    {
        Directory.CreateDirectory(destination);
        string root = Path.GetFullPath(destination);
        string rootWithSeparator = root.EndsWith(Path.DirectorySeparatorChar)
            ? root
            : root + Path.DirectorySeparatorChar;

        using ZipArchive archive = ZipFile.OpenRead(zipPath);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name))
            {
                string directory = Path.GetFullPath(Path.Combine(root, entry.FullName));
                if (!directory.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(directory, root, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException($"更新包包含非法路径：{entry.FullName}");
                }
                Directory.CreateDirectory(directory);
                continue;
            }

            string fullPath = Path.GetFullPath(Path.Combine(root, entry.FullName));
            if (!fullPath.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"更新包包含非法路径：{entry.FullName}");

            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            entry.ExtractToFile(fullPath, overwrite: true);
        }
    }
}
