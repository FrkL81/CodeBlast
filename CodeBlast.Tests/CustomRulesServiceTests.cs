using CodeBlast.Core.Services;

namespace CodeBlast.Tests;

public class CustomRulesServiceTests
{
    [Fact]
    public void DirectoryRule_Bin_ExcludesDirectoryAndDescendants()
    {
        var rules = new CustomRulesService();
        rules.SetRules(new[] { "bin/" });

        Assert.True(rules.IsExcluded("bin", isDirectory: true));
        Assert.True(rules.IsExcluded("bin/a.json", isDirectory: false));
        Assert.True(rules.IsExcluded("CodeBlast.Core/bin", isDirectory: true));
        Assert.True(rules.IsExcluded("CodeBlast.Core/bin/Debug/net10.0/a.deps.json", isDirectory: false));
        Assert.False(rules.IsExcluded("CodeBlast.Core/Program.cs", isDirectory: false));
    }

    [Fact]
    public void DirectoryRule_Obj_ExcludesDirectoryAndDescendants()
    {
        var rules = new CustomRulesService();
        rules.SetRules(new[] { "obj/" });

        Assert.True(rules.IsExcluded("obj", isDirectory: true));
        Assert.True(rules.IsExcluded("CodeBlast.App/obj/project.assets.json", isDirectory: false));
    }

    [Fact]
    public void AnchoredAndNestedDirectoryRules_Work()
    {
        var rules = new CustomRulesService();
        rules.SetRules(new[] { "/docs/", "src/temp/" });

        Assert.True(rules.IsExcluded("docs", isDirectory: true));
        Assert.True(rules.IsExcluded("docs/a.md", isDirectory: false));
        Assert.False(rules.IsExcluded("src/docs", isDirectory: true));
        Assert.True(rules.IsExcluded("src/temp", isDirectory: true));
        Assert.True(rules.IsExcluded("src/temp/b.txt", isDirectory: false));
    }
}
