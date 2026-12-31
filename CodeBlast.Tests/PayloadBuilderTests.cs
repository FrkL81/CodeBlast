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

    private string WriteMinimalPng(string relativePath, int width, int height)
    {
        var bytes = new byte[32];
        byte[] sig = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        sig.CopyTo(bytes, 0);
        System.Text.Encoding.ASCII.GetBytes("IHDR").CopyTo(bytes, 12);
        bytes[16] = (byte)(width >> 24); bytes[17] = (byte)(width >> 16);
        bytes[18] = (byte)(width >> 8); bytes[19] = (byte)width;
        bytes[20] = (byte)(height >> 24); bytes[21] = (byte)(height >> 16);
        bytes[22] = (byte)(height >> 8); bytes[23] = (byte)height;

        var fullPath = Path.Combine(_folder.Path, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllBytes(fullPath, bytes);
        return fullPath;
    }

    [Theory]
    [InlineData(OutputMode.Both, true)]
    [InlineData(OutputMode.ContentOnly, true)]
    [InlineData(OutputMode.FileMapOnly, false)]
    public async Task BuildAsync_IncludeBinaryMetadata_XmlLike(OutputMode mode, bool expectMetadata)
    {
        var text = _folder.CreateFile("src/code.cs", "class A {}");
        var png = WriteMinimalPng("assets/logo.png", 320, 200);
        var nodes = new[]
        {
            MakeNode(text, "src/code.cs"),
            MakeNode(png, "assets/logo.png", isBinary: true)
        };

        var result = await new PayloadBuilder(mode, "Demo", includeBinaryMetadata: true).BuildAsync(nodes);

        Assert.Equal(expectMetadata, result.Contains("binary=\"true\""));
        if (expectMetadata)
        {
            Assert.Contains("category=\"image\"", result);
            Assert.Contains("size=\"32 B\"", result);
            Assert.Contains("dimensions=\"320x200\"", result);
            Assert.Contains("path=\"assets/logo.png\"", result);
        }
        Assert.Contains("logo.png", result); // FileMap siempre incluye binarios
        if (mode == OutputMode.FileMapOnly)
            Assert.DoesNotContain("class A {}", result);
        else
            Assert.Contains("class A {}", result);
    }

    [Theory]
    [InlineData(OutputMode.Both, true)]
    [InlineData(OutputMode.ContentOnly, true)]
    [InlineData(OutputMode.FileMapOnly, false)]
    public async Task BuildMarkdownAsync_IncludeBinaryMetadata(OutputMode mode, bool expectMetadata)
    {
        var text = _folder.CreateFile("src/code.cs", "class A {}");
        var png = WriteMinimalPng("assets/logo.png", 320, 200);
        var nodes = new[]
        {
            MakeNode(text, "src/code.cs"),
            MakeNode(png, "assets/logo.png", isBinary: true)
        };

        var result = await new PayloadBuilder(mode, "Demo", includeBinaryMetadata: true).BuildMarkdownAsync(nodes);

        Assert.Equal(expectMetadata, result.Contains("> Binary (image) · 32 B · 320x200"));
        if (expectMetadata) Assert.Contains("### assets/logo.png", result);
        Assert.Contains("logo.png", result);
        if (mode == OutputMode.Both) Assert.Contains("## Files", result);
        if (mode == OutputMode.ContentOnly) Assert.DoesNotContain("## File Map", result);
        if (mode == OutputMode.FileMapOnly) Assert.DoesNotContain("## Files", result);
    }

    [Fact]
    public async Task IncludeBinaryMetadataFalse_KeepsPreviousBehavior()
    {
        var text = _folder.CreateFile("src/code.cs", "class A {}");
        var png = WriteMinimalPng("assets/logo.png", 320, 200);
        var nodes = new[]
        {
            MakeNode(text, "src/code.cs"),
            MakeNode(png, "assets/logo.png", isBinary: true)
        };

        var xmlLike = await new PayloadBuilder(OutputMode.Both, "Demo", includeBinaryMetadata: false).BuildAsync(nodes);
        Assert.Contains("logo.png", xmlLike);
        Assert.DoesNotContain("binary=\"true\"", xmlLike);

        var markdown = await new PayloadBuilder(OutputMode.Both, "Demo", includeBinaryMetadata: false).BuildMarkdownAsync(nodes);
        Assert.Contains("logo.png", markdown);
        Assert.DoesNotContain("> Binary (image)", markdown);
    }

    [Theory]
    [InlineData(OutputMode.Both)]
    [InlineData(OutputMode.ContentOnly)]
    public async Task BuildAsync_IncludesEmptyFile_AsEmptyBlock(OutputMode mode)
    {
        var empty = _folder.CreateFile("src/empty.cs", string.Empty);
        Assert.Equal(0, new FileInfo(empty).Length);
        var nodes = new[] { MakeNode(empty, "src/empty.cs") };

        var result = await new PayloadBuilder(mode, "Demo").BuildAsync(nodes);

        Assert.Contains("<file path=\"src/empty.cs\">", result);
        Assert.Contains("</file>", result);
        Assert.Equal(mode == OutputMode.Both, result.Contains("Project: Demo"));
    }

    [Theory]
    [InlineData(OutputMode.Both)]
    [InlineData(OutputMode.ContentOnly)]
    public async Task BuildMarkdownAsync_IncludesEmptyFile_AsEmptyBlock(OutputMode mode)
    {
        var empty = _folder.CreateFile("src/empty.cs", string.Empty);
        Assert.Equal(0, new FileInfo(empty).Length);
        var nodes = new[] { MakeNode(empty, "src/empty.cs") };

        var result = await new PayloadBuilder(mode, "Demo").BuildMarkdownAsync(nodes);

        Assert.Contains("### src/empty.cs", result);
        Assert.Contains("```csharp", result);
        var afterLanguage = result[(result.IndexOf("```csharp", StringComparison.Ordinal) + "```csharp".Length)..];
        Assert.Contains("```", afterLanguage); // bloque de código cerrado
        Assert.Equal(mode == OutputMode.Both, result.Contains("## File Map"));
    }

    [Fact]
    public async Task MissingFile_IsOmitted_NotEmittedAsEmpty()
    {
        var realFile = _folder.CreateFile("src/real.cs", "class Real {}");
        var missingPath = Path.Combine(_folder.Path, "src", "deleted.cs");
        var nodes = new[]
        {
            MakeNode(realFile, "src/real.cs"),
            MakeNode(missingPath, "src/deleted.cs")
        };

        var xmlLike = await new PayloadBuilder(OutputMode.Both, "Demo").BuildAsync(nodes);
        Assert.DoesNotContain("<file path=\"src/deleted.cs\">", xmlLike);
        Assert.Contains("<file path=\"src/real.cs\">", xmlLike);

        var markdown = await new PayloadBuilder(OutputMode.Both, "Demo").BuildMarkdownAsync(nodes);
        Assert.DoesNotContain("### src/deleted.cs", markdown);
        Assert.Contains("### src/real.cs", markdown);
    }

    public void Dispose() => _folder.Dispose();
}
