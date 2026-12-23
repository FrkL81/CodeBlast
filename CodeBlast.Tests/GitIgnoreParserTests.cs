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

    [Fact]
    public async Task LoadFromDirectoryAsync_WithSpecificFileName_LoadsOnlyThatFile()
    {
        _folder.CreateFile(".gitignore", "*.log\n");
        _folder.CreateFile(".codeblastignore", "*.tmp\n");

        var gitParser = new GitIgnoreParser();
        await gitParser.LoadFromDirectoryAsync(_folder.Path, ".gitignore");
        Assert.True(gitParser.IsIgnored("x", "a.log", isDirectory: false));
        Assert.False(gitParser.IsIgnored("x", "a.tmp", isDirectory: false));

        var cbParser = new GitIgnoreParser();
        await cbParser.LoadFromDirectoryAsync(_folder.Path, ".codeblastignore");
        Assert.True(cbParser.IsIgnored("x", "a.tmp", isDirectory: false));
        Assert.False(cbParser.IsIgnored("x", "a.log", isDirectory: false));
    }

    [Fact]
    public async Task Evaluate_ReturnsNone_Ignore_And_Unignore()
    {
        _folder.CreateFile(".codeblastignore", "*.log\n!important.log\n");

        var parser = new GitIgnoreParser();
        await parser.LoadFromDirectoryAsync(_folder.Path, ".codeblastignore");

        Assert.Equal(IgnoreMatch.None, parser.Evaluate("Program.cs", isDirectory: false));
        Assert.Equal(IgnoreMatch.Ignore, parser.Evaluate("debug.log", isDirectory: false));
        Assert.Equal(IgnoreMatch.Unignore, parser.Evaluate("important.log", isDirectory: false));
    }

    [Fact]
    public async Task LoadFromDirectoryAsync_NestedRulesPrecedeRootRules()
    {
        _folder.CreateFile(".gitignore", "!keep.cs\n");
        _folder.CreateFile("src/.gitignore", "keep.cs\n");

        var parser = new GitIgnoreParser();
        await parser.LoadFromDirectoryAsync(_folder.Path, ".gitignore");

        Assert.Equal(IgnoreMatch.Unignore, parser.Evaluate("keep.cs", isDirectory: false));
        Assert.Equal(IgnoreMatch.Ignore, parser.Evaluate("src/keep.cs", isDirectory: false));
    }

    [Theory]
    [InlineData("!Instruc/")]
    [InlineData("!Instruc/_Reportes/Reporte.md")]
    [InlineData("!**/Instruc/**")]
    public async Task HasNegationUnder_TrueForNegationsTargetingDirOrDescendants(string pattern)
    {
        _folder.CreateFile(".codeblastignore", pattern + "\n");

        var parser = new GitIgnoreParser();
        await parser.LoadFromDirectoryAsync(_folder.Path, ".codeblastignore");

        Assert.True(parser.HasNegationUnder("Instruc"));
        Assert.True(parser.HasNegationUnder("Instruc/_Reportes"));
    }

    [Fact]
    public async Task HasNegationUnder_FalseWhenNoNegationApplies()
    {
        _folder.CreateFile(".codeblastignore", "Instruc/\n!src/Instruc/keep.md\n");

        var parser = new GitIgnoreParser();
        await parser.LoadFromDirectoryAsync(_folder.Path, ".codeblastignore");

        Assert.False(parser.HasNegationUnder("Instruc"));
        Assert.True(parser.HasNegationUnder("src/Instruc"));
    }

    [Fact]
    public async Task DirectoryRule_PropagatesToDescendants_ButNotToFileWithSameName()
    {
        _folder.CreateFile(".gitignore", "[Bb]in/\n");

        var parser = new GitIgnoreParser();
        await parser.LoadFromDirectoryAsync(_folder.Path, ".gitignore");

        Assert.Equal(IgnoreMatch.Ignore, parser.Evaluate("CodeBlast.Core/bin", isDirectory: true));
        Assert.Equal(
            IgnoreMatch.Ignore,
            parser.Evaluate("CodeBlast.Core/bin/Debug/net10.0/app.deps.json", isDirectory: false));
        Assert.Equal(IgnoreMatch.None, parser.Evaluate("bin", isDirectory: false));
    }

    [Fact]
    public async Task NegatedDirectoryRule_UnignoresDirectoryAndDescendants()
    {
        _folder.CreateFile(".codeblastignore", "!Instruc/\n");

        var parser = new GitIgnoreParser();
        await parser.LoadFromDirectoryAsync(_folder.Path, ".codeblastignore");

        Assert.Equal(IgnoreMatch.Unignore, parser.Evaluate("Instruc", isDirectory: true));
        Assert.Equal(IgnoreMatch.Unignore, parser.Evaluate("Instruc/_Reportes/Reporte.md", isDirectory: false));
    }

    [Fact]
    public async Task HasNegationUnder_UnanchoredFalse_IgnoresUnrelatedUnanchoredNegation()
    {
        _folder.CreateFile(".codeblastignore", "!Instruc/\n");

        var parser = new GitIgnoreParser();
        await parser.LoadFromDirectoryAsync(_folder.Path, ".codeblastignore");

        Assert.False(parser.HasNegationUnder("CodeBlast.Core/bin", allowUnanchored: false));
        Assert.True(parser.HasNegationUnder("Instruc", allowUnanchored: false));
    }

    public void Dispose() => _folder.Dispose();
}
