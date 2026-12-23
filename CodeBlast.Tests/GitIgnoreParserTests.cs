using System.Threading.Tasks;
using CodeBlast.Core.Services;

namespace CodeBlast.Tests;

public class GitIgnoreParserTests : IDisposable
{
    private readonly TempFolder _folder = new();

    [Fact]
    public async Task LoadFromDirectoryAsync_IgnoresBasicPatterns_Directories_AndNegation()
    {
        _folder.CreateFile(".gitignore", "*.log\n!important.log\nbuild/\n");

        var parser = new GitIgnoreParser();
        await parser.LoadFromDirectoryAsync(_folder.Path);

        Assert.True(parser.IsIgnored("x", "debug.log", isDirectory: false));
        Assert.True(parser.IsIgnored("x", "nested/debug.log", isDirectory: false));
        Assert.True(parser.IsIgnored("x", "build", isDirectory: true));
        Assert.False(parser.IsIgnored("x", "build", isDirectory: false));
        Assert.False(parser.IsIgnored("x", "important.log", isDirectory: false));
        Assert.False(parser.IsIgnored("x", "Program.cs", isDirectory: false));
    }

    [Fact]
    public async Task LoadFromDirectoryAsync_LoadsNestedIgnoreFiles()
    {
        _folder.CreateFile(".gitignore", "*.tmp\n");
        _folder.CreateFile("src/.gitignore", "*.gen.cs\n");

        var parser = new GitIgnoreParser();
        await parser.LoadFromDirectoryAsync(_folder.Path);

        Assert.True(parser.IsIgnored("x", "cache.tmp", isDirectory: false));
        Assert.True(parser.IsIgnored("x", "src/auto.gen.cs", isDirectory: false));
        Assert.False(parser.IsIgnored("x", "auto.gen.cs", isDirectory: false));
    }

    [Theory]
    [InlineData("node_modules")]
    [InlineData("bin")]
    [InlineData("obj")]
    [InlineData("dist")]
    [InlineData("build")]
    [InlineData(".vs")]
    [InlineData("__pycache__")]
    [InlineData(".git")]
    public async Task LoadFromDirectoryAsync_DoesNotLoadTrapIgnoreFilesInSkippedDirectories(string skippedDir)
    {
        _folder.CreateFile($"{skippedDir}/.gitignore", "*.cs\n");
        _folder.CreateFile("Program.cs", "class Program {}");

        var parser = new GitIgnoreParser();
        await parser.LoadFromDirectoryAsync(_folder.Path);

        Assert.False(parser.IsIgnored("x", "Program.cs", isDirectory: false));
        Assert.False(parser.IsIgnored("x", $"{skippedDir}/Program.cs", isDirectory: false));
    }

    public void Dispose() => _folder.Dispose();
}
