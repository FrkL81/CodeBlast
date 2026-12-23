using System.IO;
using System.Threading.Tasks;
using CodeBlast.Core.Models;
using CodeBlast.Core.Services;

namespace CodeBlast.Tests;

public class PayloadBuilderTests : IDisposable
{
    private readonly TempFolder _folder = new();

    private FileNode MakeNode(string fullPath, string relativePath, bool isBinary = false, bool isExcluded = false)
    {
        return new FileNode
        {
            Name = Path.GetFileName(fullPath),
            FullPath = fullPath,
            RelativePath = relativePath,
            IsBinary = isBinary,
            IsExcluded = isExcluded
        };
    }

    [Theory]
    [InlineData(OutputMode.Both, true, true)]
    [InlineData(OutputMode.FileMapOnly, true, false)]
    [InlineData(OutputMode.ContentOnly, false, true)]
    public async Task BuildAsync_RespectsOutputMode(OutputMode mode, bool expectMap, bool expectContent)
    {
        var fileA = _folder.CreateFile("src/a.cs", "class A {}");
        var fileB = _folder.CreateFile("src/b.md", "# Title");
        var nodes = new[]
        {
            MakeNode(fileA, "src/a.cs"),
            MakeNode(fileB, "src/b.md")
        };

        var result = await new PayloadBuilder(mode, "Demo").BuildAsync(nodes);

        Assert.Equal(expectMap, result.Contains("Project: Demo"));
        Assert.Equal(expectMap, result.Contains("└── src\\"));
        Assert.Equal(expectMap, result.Contains("├── a.cs"));
        Assert.Equal(expectContent, result.Contains("<file path=\"src/a.cs\">"));
        Assert.Equal(expectContent, result.Contains("class A {}"));
        Assert.Equal(expectContent, result.Contains("<file path=\"src/b.md\">"));
    }

    [Theory]
    [InlineData(OutputMode.Both, true, true)]
    [InlineData(OutputMode.FileMapOnly, true, false)]
    [InlineData(OutputMode.ContentOnly, false, true)]
    public async Task BuildMarkdownAsync_RespectsOutputMode(OutputMode mode, bool expectMap, bool expectContent)
    {
        var fileA = _folder.CreateFile("src/a.cs", "class A {}");
        var fileB = _folder.CreateFile("src/b.md", "# Title");
        var nodes = new[]
        {
            MakeNode(fileA, "src/a.cs"),
            MakeNode(fileB, "src/b.md")
        };

        var result = await new PayloadBuilder(mode, "Demo").BuildMarkdownAsync(nodes);

        Assert.Equal(expectMap, result.Contains("## File Map"));
        Assert.Equal(expectMap, result.Contains("└── src\\"));
        Assert.Equal(expectMap, result.Contains("├── a.cs"));
        if (expectMap) Assert.Contains("```", result);

        Assert.Equal(expectContent, result.Contains("### src/a.cs"));
        Assert.Equal(expectContent, result.Contains("```csharp"));
        Assert.Equal(expectContent, result.Contains("```markdown"));
        Assert.Equal(expectContent, result.Contains("class A {}"));
        Assert.Equal(expectContent, result.Contains("# Title"));
        Assert.Equal(expectMap && expectContent, result.Contains("## Files"));
    }

    [Fact]
    public async Task BinaryFiles_AppearInFileMap_ButAreOmittedFromContent()
    {
        var textFile = _folder.CreateFile("src/code.cs", "public class Code {}");
        var binaryFile = _folder.CreateFile("src/logo.png", "not really binary content");
        var nodes = new[]
        {
            MakeNode(textFile, "src/code.cs"),
            MakeNode(binaryFile, "src/logo.png", isBinary: true)
        };

        var xmlLike = await new PayloadBuilder(OutputMode.Both, "Demo").BuildAsync(nodes);
        Assert.Contains("logo.png", xmlLike);
        Assert.Contains("<file path=\"src/code.cs\">", xmlLike);
        Assert.DoesNotContain("<file path=\"src/logo.png\">", xmlLike);

        var markdown = await new PayloadBuilder(OutputMode.Both, "Demo").BuildMarkdownAsync(nodes);
        Assert.Contains("logo.png", markdown);
        Assert.Contains("### src/code.cs", markdown);
        Assert.DoesNotContain("### src/logo.png", markdown);

        var contentOnly = await new PayloadBuilder(OutputMode.ContentOnly, "Demo").BuildMarkdownAsync(nodes);
        Assert.DoesNotContain("logo.png", contentOnly);
        Assert.Contains("public class Code {}", contentOnly);
    }

    [Fact]
    public void BuildFileMap_RendersPathsWithBothSlashStyles()
    {
        var fileA = _folder.CreateFile("src/lib/A.cs", "class A {}");
        var fileB = _folder.CreateFile(@"src\lib\B.cs", "class B {}");
        var nodes = new[]
        {
            MakeNode(fileA, "src/lib/A.cs"),
            MakeNode(fileB, @"src\lib\B.cs")
        };

        var map = new PayloadBuilder(OutputMode.Both, "Demo").BuildFileMap(nodes);

        Assert.Contains("└── src\\" + Environment.NewLine, map);
        Assert.Contains("    └── lib\\" + Environment.NewLine, map);
        Assert.Contains("        ├── A.cs" + Environment.NewLine, map);
        Assert.Contains("        └── B.cs" + Environment.NewLine, map);
        Assert.DoesNotContain("src/lib", map);
    }

    public void Dispose() => _folder.Dispose();
}
