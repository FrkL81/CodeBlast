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

    private static DeltaContext MakeDelta(
        IEnumerable<FileNode> allScanned,
        IEnumerable<string>? added = null,
        IEnumerable<string>? modified = null,
        IEnumerable<string>? deleted = null,
        IEnumerable<RenamedFileInfo>? renamed = null)
        => new(
            new DateTime(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc),
            new HashSet<string>(added ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(modified ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase),
            deleted?.ToList() ?? new List<string>(),
            renamed?.ToList() ?? new List<RenamedFileInfo>(),
            allScanned.ToList());

    [Fact]
    public async Task BuildWithManifestAsync_RecordsExactHashes_AndFailedPaths()
    {
        var real = _folder.CreateFile("real.cs", "class Real {}\r\n");
        var empty = _folder.CreateFile("empty.cs", string.Empty);
        var missing = Path.Combine(_folder.Path, "missing.cs");
        var nodes = new[]
        {
            MakeNode(real, "real.cs"),
            MakeNode(empty, "empty.cs"),
            MakeNode(missing, "missing.cs")
        };

        var result = await new PayloadBuilder(OutputMode.Both, "Demo")
            .BuildWithManifestAsync(nodes, isMarkdown: false);

        Assert.Equal(2, result.SentEntries.Count);
        Assert.Equal(ProjectSnapshotService.ComputeTextHash("class Real {}\n"),
            result.SentEntries.Single(e => e.RelativePath == "real.cs").ContentHash);
        Assert.Equal(ProjectSnapshotService.EmptyTextHash,
            result.SentEntries.Single(e => e.RelativePath == "empty.cs").ContentHash);
        Assert.Equal(new[] { "missing.cs" }, result.FailedPaths);
        Assert.DoesNotContain(result.SentEntries, e => e.RelativePath == "missing.cs");
        Assert.DoesNotContain("<file path=\"missing.cs\">", result.Payload);
    }

    [Fact]
    public async Task BuildWithManifestAsync_Delta_RendersFullFileMapWithAllLabels()
    {
        var modSelected = _folder.CreateFile("src/mod-selected.cs", "M1");
        var modUnselected = _folder.CreateFile("src/mod-skipped.cs", "M2");
        var addSelected = _folder.CreateFile("src/add-selected.cs", "A1");
        var addUnselected = _folder.CreateFile("src/add-skipped.cs", "A2");
        var renamedTarget = _folder.CreateFile("src/renamed.cs", "contenido identico");
        var unchanged = _folder.CreateFile("src/unchanged.cs", "U");

        var all = new[]
        {
            MakeNode(modSelected, "src/mod-selected.cs"),
            MakeNode(modUnselected, "src/mod-skipped.cs"),
            MakeNode(addSelected, "src/add-selected.cs"),
            MakeNode(addUnselected, "src/add-skipped.cs"),
            MakeNode(renamedTarget, "src/renamed.cs"),
            MakeNode(unchanged, "src/unchanged.cs")
        };
        var selected = new[] { all[0], all[2], all[4] };
        var delta = MakeDelta(all,
            added: new[] { "src/add-selected.cs", "src/add-skipped.cs" },
            modified: new[] { "src/mod-selected.cs", "src/mod-skipped.cs" },
            renamed: new[] { new RenamedFileInfo("src/old.cs", "src/renamed.cs", ProjectSnapshotService.ComputeTextHash("contenido identico")) });

        var result = await new PayloadBuilder(OutputMode.Both, "Demo")
            .BuildWithManifestAsync(selected, isMarkdown: false, delta: delta);

        var map = result.Payload;
        Assert.Contains("Update (delta since 2026-12-30 12:00 UTC) — 2 modified, 2 new, 1 renamed, 0 deleted", map);
        Assert.Contains("mod-selected.cs [M]", map);
        Assert.Contains("mod-skipped.cs [M, no incluido]", map);
        Assert.Contains("add-selected.cs [+]", map);
        Assert.Contains("add-skipped.cs [+, no incluido]", map);
        Assert.Contains("renamed.cs [R]", map);
        Assert.Contains("unchanged.cs" + Environment.NewLine, map);
        Assert.Contains("src/old.cs", map); // sección <renamed-files>
        Assert.Equal(new[] { "src/old.cs" }, result.ReportedRenames.Select(r => r.OldRelativePath));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BuildWithManifestAsync_DeletesOnly_ProducesValidPayload(bool isMarkdown)
    {
        var delta = MakeDelta(Array.Empty<FileNode>(), deleted: new[] { "src/old.cs" });
        var result = await new PayloadBuilder(OutputMode.Both, "Demo")
            .BuildWithManifestAsync(Array.Empty<FileNode>(), isMarkdown, delta);

        Assert.Contains("src/old.cs", result.Payload);
        if (isMarkdown)
        {
            Assert.Contains("## Deleted Files", result.Payload);
            Assert.Contains("- `src/old.cs`", result.Payload);
        }
        else
        {
            Assert.Contains("<deleted-files>", result.Payload);
            Assert.Contains("<file path=\"src/old.cs\" />", result.Payload);
        }
        Assert.Equal(new[] { "src/old.cs" }, result.ReportedDeletes);
        Assert.Empty(result.SentEntries);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BuildWithManifestAsync_RenamesOnly_OmitsRenamedBody(bool isMarkdown)
    {
        var renamedFile = _folder.CreateFile("src/new.cs", "contenido identico");
        var node = MakeNode(renamedFile, "src/new.cs");
        var hash = ProjectSnapshotService.ComputeTextHash("contenido identico");
        var delta = MakeDelta(new[] { node },
            renamed: new[] { new RenamedFileInfo("src/old.cs", "src/new.cs", hash) });

        var result = await new PayloadBuilder(OutputMode.Both, "Demo")
            .BuildWithManifestAsync(new[] { node }, isMarkdown, delta);

        Assert.Contains("new.cs [R]", result.Payload);
        Assert.Contains("src/old.cs", result.Payload);
        Assert.DoesNotContain("contenido identico", result.Payload); // cuerpo omitido
        if (isMarkdown)
        {
            Assert.Contains("## Renamed Files", result.Payload);
            Assert.Contains("- `src/old.cs` → `src/new.cs`", result.Payload);
        }
        else
        {
            Assert.Contains("<renamed-files>", result.Payload);
            Assert.Contains("<rename from=\"src/old.cs\" to=\"src/new.cs\" />", result.Payload);
        }
        Assert.Equal(new[] { "src/old.cs" }, result.ReportedRenames.Select(r => r.OldRelativePath));
        Assert.Empty(result.SentEntries);
    }

    [Fact]
    public async Task BuildWithManifestAsync_FileMapOnly_LeavesReportedDeletesAndRenamesEmpty()
    {
        var delta = MakeDelta(Array.Empty<FileNode>(),
            deleted: new[] { "src/old.cs" },
            renamed: new[] { new RenamedFileInfo("src/a.cs", "src/b.cs", "abc") });

        var result = await new PayloadBuilder(OutputMode.FileMapOnly, "Demo")
            .BuildWithManifestAsync(Array.Empty<FileNode>(), isMarkdown: false, delta: delta);

        Assert.Empty(result.ReportedDeletes);
        Assert.Empty(result.ReportedRenames);
        Assert.Contains("Update (delta since", result.Payload);
        Assert.DoesNotContain("<deleted-files>", result.Payload);
        Assert.DoesNotContain("<renamed-files>", result.Payload);
    }

    public void Dispose() => _folder.Dispose();
}
