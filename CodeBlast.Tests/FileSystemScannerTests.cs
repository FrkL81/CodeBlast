using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CodeBlast.Core.Collections;
using CodeBlast.Core.Models;
using CodeBlast.Core.Services;

namespace CodeBlast.Tests;

public class FileSystemScannerTests : IDisposable
{
    private readonly TempFolder _folder = new();

    private async Task<BulkObservableCollection<FileNode>> ScanAsync(string gitIgnore, string codeBlastIgnore)
    {
        _folder.CreateFile(".gitignore", gitIgnore);
        _folder.CreateFile(".codeblastignore", codeBlastIgnore);

        var gitParser = new GitIgnoreParser();
        await gitParser.LoadFromDirectoryAsync(_folder.Path, ".gitignore");
        var cbParser = new GitIgnoreParser();
        await cbParser.LoadFromDirectoryAsync(_folder.Path, ".codeblastignore");
        var engine = new ExclusionEngine(gitParser, cbParser, new CustomRulesService());

        return await new FileSystemScanner(_folder.Path, engine).ScanAsync();
    }

    private static List<FileNode> Flatten(IEnumerable<FileNode> nodes)
    {
        var result = new List<FileNode>();
        foreach (var node in nodes)
        {
            result.Add(node);
            result.AddRange(Flatten(node.Children));
        }
        return result;
    }

    [Fact]
    public async Task Scan_RescuedDirectoryAndItsFilesAppear()
    {
        _folder.CreateFile("Instruc/_Reportes/Reporte.md", "# Reporte");
        _folder.CreateFile("Instruc/nota.txt", "nota");

        var nodes = await ScanAsync("Instruc/\n", "!Instruc/\n");
        var all = Flatten(nodes);

        var paths = all.Select(n => n.RelativePath.Replace('\\', '/')).ToList();
        Assert.Contains("Instruc", paths);
        Assert.Contains("Instruc/nota.txt", paths);
        Assert.Contains("Instruc/_Reportes/Reporte.md", paths);
    }

    [Fact]
    public async Task Scan_SpecificNegation_OnlyRescuedFileAppears()
    {
        _folder.CreateFile("Instruc/_Reportes/Reporte.md", "# Reporte");
        _folder.CreateFile("Instruc/_Reportes/Otro.md", "# Otro");
        _folder.CreateFile("Instruc/secreto.txt", "secreto");

        var nodes = await ScanAsync(
            "Instruc/\nInstruc/**\n",
            "!Instruc/_Reportes/Reporte.md\n");
        var all = Flatten(nodes);

        var paths = all.Select(n => n.RelativePath.Replace('\\', '/')).ToList();
        Assert.Contains("Instruc/_Reportes/Reporte.md", paths);
        Assert.DoesNotContain("Instruc/_Reportes/Otro.md", paths);
        Assert.DoesNotContain("Instruc/secreto.txt", paths);
    }

    [Fact]
    public async Task Scan_IgnoredDirectoryWithNoRescuedChildren_IsNotAddedEmpty()
    {
        _folder.CreateFile("EmptyIgnored/oculto.txt", "oculto");

        var nodes = await ScanAsync(
            "EmptyIgnored/\nEmptyIgnored/**\n",
            "!EmptyIgnored/no_existe.md\n");
        var all = Flatten(nodes);

        var paths = all.Select(n => n.RelativePath.Replace('\\', '/')).ToList();
        Assert.DoesNotContain("EmptyIgnored", paths);
        Assert.DoesNotContain("EmptyIgnored/oculto.txt", paths);
    }

    public void Dispose() => _folder.Dispose();
}
