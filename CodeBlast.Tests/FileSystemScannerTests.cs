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

    private async Task<BulkObservableCollection<FileNode>> ScanAsync(
        string gitIgnore,
        string codeBlastIgnore,
        string[]? globalExclusions = null)
    {
        _folder.CreateFile(".gitignore", gitIgnore);
        _folder.CreateFile(".codeblastignore", codeBlastIgnore);

        var gitParser = new GitIgnoreParser();
        await gitParser.LoadFromDirectoryAsync(_folder.Path, ".gitignore");
        var cbParser = new GitIgnoreParser();
        await cbParser.LoadFromDirectoryAsync(_folder.Path, ".codeblastignore");
        var customRules = new CustomRulesService();
        if (globalExclusions != null) customRules.SetRules(globalExclusions);
        var engine = new ExclusionEngine(gitParser, cbParser, customRules);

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

    [Theory]
    [InlineData("!Instruc/\n")]
    [InlineData("!Instruc/_Reportes/Reporte.md\n")]
    public async Task Scan_RealCodeBlastScenario_DoesNotLeakBinOrObjWithNegations(string codeBlastIgnore)
    {
        _folder.CreateFile("CodeBlast.Core/bin/Debug/net10.0/big.json", "{}");
        _folder.CreateFile("CodeBlast.Core/obj/project.assets.json", "{}");
        _folder.CreateFile("CodeBlast.Core/Program.cs", "class Program {}");
        _folder.CreateFile("Instruc/_Reportes/Reporte.md", "# Reporte");

        var nodes = await ScanAsync(
            "[Bb]in/\n[Oo]bj/\nInstruc/\n",
            codeBlastIgnore,
            new[] { "bin/", "obj/" });
        var paths = Flatten(nodes).Select(n => n.RelativePath.Replace('\\', '/')).ToList();

        Assert.Contains("CodeBlast.Core/Program.cs", paths);
        Assert.Contains("Instruc/_Reportes/Reporte.md", paths);
        Assert.DoesNotContain("CodeBlast.Core/bin", paths);
        Assert.DoesNotContain("CodeBlast.Core/obj", paths);
        Assert.DoesNotContain("CodeBlast.Core/bin/Debug/net10.0/big.json", paths);
        Assert.DoesNotContain("CodeBlast.Core/obj/project.assets.json", paths);
    }

    public void Dispose() => _folder.Dispose();
}
