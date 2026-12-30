using SigxorToolbox.Core;

namespace SigxorToolbox.Tests;

/// <summary>旧数据目录只读导入：只补缺失文件、不覆盖、不删除源目录、跳过排除目录。</summary>
public sealed class LegacyDataImporterTests : IDisposable
{
    private readonly string _root;

    public LegacyDataImporterTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "sigxorde-test-legacy-import-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
                Directory.Delete(_root, recursive: true);
        }
        catch
        {
            // 临时目录清理失败不影响测试结果
        }
    }

    [Fact]
    public void Import_CopiesMissingFilesRecursivelyAndKeepsSource()
    {
        string source = Path.Combine(_root, "legacy");
        string destination = Path.Combine(_root, "new");
        Directory.CreateDirectory(Path.Combine(source, "icons"));
        File.WriteAllText(Path.Combine(source, "data.json"), "legacy");
        File.WriteAllText(Path.Combine(source, "icons", "a.png"), "png");

        int copied = LegacyDataImporter.ImportDirectoryReadOnly(source, destination);

        Assert.Equal(2, copied);
        Assert.Equal("legacy", File.ReadAllText(Path.Combine(destination, "data.json")));
        Assert.Equal("png", File.ReadAllText(Path.Combine(destination, "icons", "a.png")));
        Assert.True(File.Exists(Path.Combine(source, "data.json")));
        Assert.True(File.Exists(Path.Combine(source, "icons", "a.png")));
    }

    [Fact]
    public void Import_DoesNotOverwriteExistingDestinationAndIsIdempotent()
    {
        string source = Path.Combine(_root, "legacy");
        string destination = Path.Combine(_root, "new");
        Directory.CreateDirectory(source);
        Directory.CreateDirectory(destination);
        File.WriteAllText(Path.Combine(source, "data.json"), "legacy");
        File.WriteAllText(Path.Combine(source, "extra.json"), "legacy-extra");
        File.WriteAllText(Path.Combine(destination, "data.json"), "current");

        int first = LegacyDataImporter.ImportDirectoryReadOnly(source, destination);
        int second = LegacyDataImporter.ImportDirectoryReadOnly(source, destination);

        Assert.Equal(1, first);
        Assert.Equal(0, second);
        Assert.Equal("current", File.ReadAllText(Path.Combine(destination, "data.json")));
        Assert.Equal("legacy-extra", File.ReadAllText(Path.Combine(destination, "extra.json")));
    }

    [Fact]
    public void Import_SkipsExcludedDirectories()
    {
        string source = Path.Combine(_root, "legacy");
        string destination = Path.Combine(_root, "new");
        Directory.CreateDirectory(Path.Combine(source, "AppData"));
        File.WriteAllText(Path.Combine(source, "AppData", "cache.bin"), "cache");
        File.WriteAllText(Path.Combine(source, "data.json"), "legacy");

        int copied = LegacyDataImporter.ImportDirectoryReadOnly(source, destination, ["AppData"]);

        Assert.Equal(1, copied);
        Assert.True(File.Exists(Path.Combine(destination, "data.json")));
        Assert.False(Directory.Exists(Path.Combine(destination, "AppData")));
        Assert.True(File.Exists(Path.Combine(source, "AppData", "cache.bin")));
    }

    [Fact]
    public void Import_MissingSourceReturnsZeroWithoutThrowing()
    {
        string destination = Path.Combine(_root, "new");

        int copied = LegacyDataImporter.ImportDirectoryReadOnly(Path.Combine(_root, "missing"), destination);

        Assert.Equal(0, copied);
        Assert.False(Directory.Exists(destination));
    }

    [Fact]
    public void Import_NewerLegacyDirectoryWinsAndEarlierOneFillsMissingFiles()
    {
        string previous = Path.Combine(_root, "SigxorDevEnv");
        string earlier = Path.Combine(_root, "DevEnv");
        string destination = Path.Combine(_root, "SigxorToolbox");
        Directory.CreateDirectory(previous);
        Directory.CreateDirectory(earlier);
        File.WriteAllText(Path.Combine(previous, "data.json"), "from-SigxorDevEnv");
        File.WriteAllText(Path.Combine(earlier, "data.json"), "from-DevEnv");
        File.WriteAllText(Path.Combine(earlier, "extra.json"), "from-DevEnv-only");

        int first = LegacyDataImporter.ImportDirectoryReadOnly(previous, destination);
        int second = LegacyDataImporter.ImportDirectoryReadOnly(earlier, destination);

        Assert.Equal(1, first);
        Assert.Equal(1, second);
        Assert.Equal("from-SigxorDevEnv", File.ReadAllText(Path.Combine(destination, "data.json")));
        Assert.Equal("from-DevEnv-only", File.ReadAllText(Path.Combine(destination, "extra.json")));
        Assert.True(File.Exists(Path.Combine(previous, "data.json")));
        Assert.True(File.Exists(Path.Combine(earlier, "data.json")));
        Assert.True(File.Exists(Path.Combine(earlier, "extra.json")));
    }

    [Fact]
    public void AppPaths_LegacyDirectoriesKeepOldNames()
    {
        Assert.Equal("SigxorToolbox", AppPaths.AppDirectoryName);
        Assert.Equal(["SigxorDevEnv", "DevEnv", "DevBox"], AppPaths.LegacyAppDirectoryNames);
    }
}
