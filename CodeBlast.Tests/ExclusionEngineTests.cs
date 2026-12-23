using System.Text.Json;
using CodeBlast.Core.Services;

namespace CodeBlast.Tests;

public class ExclusionEngineTests : IDisposable
{
    private readonly TempFolder _folder = new();

    private async Task<ExclusionEngine> CreateEngineAsync(string gitIgnore, string codeBlastIgnore)
    {
        _folder.CreateFile(".gitignore", gitIgnore);
        _folder.CreateFile(".codeblastignore", codeBlastIgnore);

        var gitParser = new GitIgnoreParser();
        await gitParser.LoadFromDirectoryAsync(_folder.Path, ".gitignore");
        var cbParser = new GitIgnoreParser();
        await cbParser.LoadFromDirectoryAsync(_folder.Path, ".codeblastignore");

        return new ExclusionEngine(gitParser, cbParser, new CustomRulesService());
    }

    [Fact]
    public async Task OnlyRespectGitIgnore_ExcludesGitIgnoreAndIgnoresCodeBlastIgnore()
    {
        var engine = await CreateEngineAsync("*.log\n", "*.tmp\n");
        engine.SetRespectGitIgnore(true);
        engine.SetRespectCodeBlastIgnore(false);

        Assert.True(engine.IsExcluded("x", "a.log", isDirectory: false));
        Assert.False(engine.IsExcluded("x", "a.tmp", isDirectory: false));
    }

    [Fact]
    public async Task OnlyRespectCodeBlastIgnore_ExcludesCodeBlastIgnoreAndIgnoresGitIgnore()
    {
        var engine = await CreateEngineAsync("*.log\n", "*.tmp\n");
        engine.SetRespectGitIgnore(false);
        engine.SetRespectCodeBlastIgnore(true);

        Assert.False(engine.IsExcluded("x", "a.log", isDirectory: false));
        Assert.True(engine.IsExcluded("x", "a.tmp", isDirectory: false));
    }

    [Fact]
    public async Task BothDisabled_StillAppliesGlobalExclusions()
    {
        _folder.CreateFile(".gitignore", "*.log\n");
        _folder.CreateFile(".codeblastignore", "*.tmp\n");
        var customRules = new CustomRulesService();
        customRules.SetRules(new[] { "*.bak" });

        var gitParser = new GitIgnoreParser();
        await gitParser.LoadFromDirectoryAsync(_folder.Path, ".gitignore");
        var cbParser = new GitIgnoreParser();
        await cbParser.LoadFromDirectoryAsync(_folder.Path, ".codeblastignore");
        var engine = new ExclusionEngine(gitParser, cbParser, customRules);
        engine.SetRespectGitIgnore(false);
        engine.SetRespectCodeBlastIgnore(false);

        Assert.False(engine.IsExcluded("x", "a.log", isDirectory: false));
        Assert.False(engine.IsExcluded("x", "a.tmp", isDirectory: false));
        Assert.True(engine.IsExcluded("x", "a.bak", isDirectory: false));
    }

    [Fact]
    public async Task NegationInCodeBlastIgnore_RescuesDirectoryExcludedByGitIgnore()
    {
        var engine = await CreateEngineAsync("Instruc/\n", "!Instruc/\n");

        Assert.False(engine.IsExcluded("Instruc", "Instruc", isDirectory: true));
        Assert.False(engine.IsExcluded("Instruc/a.md", "Instruc/a.md", isDirectory: false));
        Assert.True(engine.ShouldTraverseDirectory("Instruc", "Instruc"));
    }

    [Fact]
    public async Task SpecificNegation_RescuesOnlyTargetFileAndAllowsTraversal()
    {
        var engine = await CreateEngineAsync(
            "Instruc/\nInstruc/**\n",
            "!Instruc/_Reportes/Reporte_Tarea_01.md\n");

        Assert.True(engine.ShouldTraverseDirectory("Instruc", "Instruc"));
        Assert.True(engine.ShouldTraverseDirectory("Instruc/_Reportes", "Instruc/_Reportes"));
        Assert.False(engine.IsExcluded(
            "Instruc/_Reportes/Reporte_Tarea_01.md",
            "Instruc/_Reportes/Reporte_Tarea_01.md",
            isDirectory: false));
        Assert.True(engine.IsExcluded("Instruc/secreto.txt", "Instruc/secreto.txt", isDirectory: false));
        Assert.True(engine.IsExcluded("Instruc/_Reportes/Otro.md", "Instruc/_Reportes/Otro.md", isDirectory: false));
    }

    [Fact]
    public void AppSettings_RoundTrip_PreservesFlagsAndDefaults()
    {
        var settings = new AppSettings
        {
            RespectGitIgnore = false,
            RespectCodeBlastIgnore = false,
            IncludeBinariesInOutput = true,
            TreatSvgAsBinary = true
        };
        var json = JsonSerializer.Serialize(settings);
        var restored = JsonSerializer.Deserialize<AppSettings>(json)!;

        Assert.False(restored.RespectGitIgnore);
        Assert.False(restored.RespectCodeBlastIgnore);
        Assert.True(restored.IncludeBinariesInOutput);
        Assert.True(restored.TreatSvgAsBinary);

        var legacy = JsonSerializer.Deserialize<AppSettings>("{}")!;
        Assert.True(legacy.RespectGitIgnore);
        Assert.True(legacy.RespectCodeBlastIgnore);
        Assert.False(legacy.IncludeBinariesInOutput);
        Assert.False(legacy.TreatSvgAsBinary);
    }

    public void Dispose() => _folder.Dispose();
}
