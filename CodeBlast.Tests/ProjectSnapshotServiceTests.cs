using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CodeBlast.Core.Models;
using CodeBlast.Core.Services;

namespace CodeBlast.Tests;

public class ProjectSnapshotServiceTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly string _statePath;

    public ProjectSnapshotServiceTests()
        => _statePath = Path.Combine(_folder.Path, "state.json");

    private static FileNode MakeNode(string fullPath, string relativePath, bool isBinary = false, bool isExcluded = false)
        => new()
        {
            Name = Path.GetFileName(fullPath),
            FullPath = fullPath,
            RelativePath = relativePath,
            IsBinary = isBinary,
            IsExcluded = isExcluded
        };

    private static void WriteAndTouch(string path, string content)
    {
        File.WriteAllText(path, content);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(2));
    }

    private static async Task<SnapshotFileEntry> EntryAsync(string fullPath, string rel, bool wasSent, bool isBinary = false)
    {
        var fi = new FileInfo(fullPath);
        var hash = await ProjectSnapshotService.ComputeContentHashAsync(fullPath, isBinary);
        return new SnapshotFileEntry(rel, fi.Length, fi.LastWriteTimeUtc, hash, isBinary, wasSent);
    }

    private static async Task<SentFileManifestEntry> SentAsync(string fullPath, string rel, bool isBinary = false)
    {
        var fi = new FileInfo(fullPath);
        var hash = await ProjectSnapshotService.ComputeContentHashAsync(fullPath, isBinary);
        return new SentFileManifestEntry(rel, fi.Length, fi.LastWriteTimeUtc, hash, isBinary);
    }

    private static PendingSnapshotManifest Manifest(
        IEnumerable<SentFileManifestEntry>? sent = null,
        IEnumerable<SnapshotFileEntry>? unselected = null,
        IEnumerable<string>? deletes = null,
        IEnumerable<RenamedFileInfo>? renames = null)
        => new(
            sent?.ToList() ?? new List<SentFileManifestEntry>(),
            unselected?.ToList() ?? new List<SnapshotFileEntry>(),
            deletes?.ToList() ?? new List<string>(),
            renames?.ToList() ?? new List<RenamedFileInfo>());

    [Fact]
    public async Task PartialSend_OnlySentFileBecomesUnchanged()
    {
        var fa = _folder.CreateFile("A.cs", "A");
        var fb = _folder.CreateFile("B.cs", "B1");
        var fc = _folder.CreateFile("C.cs", "C1");
        var nodes = new[] { MakeNode(fa, "A.cs"), MakeNode(fb, "B.cs"), MakeNode(fc, "C.cs") };
        var service = new ProjectSnapshotService(_statePath);

        var baseline = service.BuildMergedSnapshot(null, Manifest(sent: new[]
        {
            await SentAsync(fa, "A.cs"), await SentAsync(fb, "B.cs"), await SentAsync(fc, "C.cs")
        }), _folder.Path);

        WriteAndTouch(fb, "B2");
        WriteAndTouch(fc, "C2");
        var before = await service.CompareAsync(_folder.Path, nodes, baseline);
        Assert.Contains("B.cs", before.ModifiedPaths);
        Assert.Contains("C.cs", before.ModifiedPaths);
        Assert.Contains("A.cs", before.UnchangedPaths);

        var after = service.BuildMergedSnapshot(baseline,
            Manifest(sent: new[] { await SentAsync(fb, "B.cs") }), _folder.Path);
        var diff = await service.CompareAsync(_folder.Path, nodes, after);

        Assert.Contains("B.cs", diff.UnchangedPaths);
        Assert.Contains("C.cs", diff.ModifiedPaths);
        Assert.DoesNotContain("C.cs", diff.UnchangedPaths);
        Assert.Equal(FileChangeStatus.Modified, nodes[2].ChangeStatus);
    }

    [Fact]
    public async Task EmptiedFile_IsModified_ThenUnchangedAfterCommitWithEmptyTextHash()
    {
        var fa = _folder.CreateFile("A.cs", "contenido inicial");
        var nodes = new[] { MakeNode(fa, "A.cs") };
        var service = new ProjectSnapshotService(_statePath);

        var baseline = service.BuildMergedSnapshot(null,
            Manifest(sent: new[] { await SentAsync(fa, "A.cs") }), _folder.Path);

        WriteAndTouch(fa, string.Empty);
        var diff = await service.CompareAsync(_folder.Path, nodes, baseline);
        Assert.Contains("A.cs", diff.ModifiedPaths);

        var after = service.BuildMergedSnapshot(baseline,
            Manifest(sent: new[] { await SentAsync(fa, "A.cs") }), _folder.Path);
        Assert.Equal(ProjectSnapshotService.EmptyTextHash, after.Entries["A.cs"].ContentHash);

        var diffAfter = await service.CompareAsync(_folder.Path, nodes, after);
        Assert.Contains("A.cs", diffAfter.UnchangedPaths);
        Assert.DoesNotContain("A.cs", diffAfter.ModifiedPaths);
    }

    [Fact]
    public async Task ExcludedFileOnDisk_IsNotDeleted_WhileMissingFileIsDeleted()
    {
        var fa = _folder.CreateFile("A.cs", "A");
        var fb = _folder.CreateFile("B.cs", "B");
        var service = new ProjectSnapshotService(_statePath);
        var baseline = service.BuildMergedSnapshot(null, Manifest(sent: new[]
        {
            await SentAsync(fa, "A.cs"), await SentAsync(fb, "B.cs")
        }), _folder.Path);

        File.Delete(fb);
        // A.cs sigue en disco pero el escáner lo marca como excluido.
        var nodes = new[] { MakeNode(fa, "A.cs", isExcluded: true) };

        var diff = await service.CompareAsync(_folder.Path, nodes, baseline);
        Assert.DoesNotContain("A.cs", diff.DeletedPaths);
        Assert.Contains("B.cs", diff.DeletedPaths);
    }

    [Fact]
    public async Task CrLfVsLf_WithDifferentTimestamp_RemainsUnchanged()
    {
        var fa = _folder.CreateFile("A.cs", "linea1\r\nlinea2\r\n");
        var service = new ProjectSnapshotService(_statePath);
        var baseline = service.BuildMergedSnapshot(null,
            Manifest(sent: new[] { await SentAsync(fa, "A.cs") }), _folder.Path);
        File.SetLastWriteTimeUtc(fa, DateTime.UtcNow.AddDays(-2));

        WriteAndTouch(fa, "linea1\nlinea2\n");
        var nodes = new[] { MakeNode(fa, "A.cs") };
        var diff = await service.CompareAsync(_folder.Path, nodes, baseline);

        Assert.Contains("A.cs", diff.UnchangedPaths);
        Assert.DoesNotContain("A.cs", diff.ModifiedPaths);
        Assert.Equal(FileChangeStatus.Unchanged, nodes[0].ChangeStatus);
    }

    [Fact]
    public async Task KnownUnsent_StaysKnownUnsent_ThenBecomesModified_AndSentNeverDegrades()
    {
        var license = _folder.CreateFile("LICENSE", "GPLv3");
        var code = _folder.CreateFile("A.cs", "class A {}");
        var nodes = new[] { MakeNode(license, "LICENSE"), MakeNode(code, "A.cs") };
        var service = new ProjectSnapshotService(_statePath);

        var baseline = service.BuildMergedSnapshot(null, Manifest(
            sent: new[] { await SentAsync(code, "A.cs") },
            unselected: new[] { await EntryAsync(license, "LICENSE", wasSent: false) }), _folder.Path);

        var diff = await service.CompareAsync(_folder.Path, nodes, baseline);
        Assert.Contains("LICENSE", diff.KnownUnsentPaths);
        Assert.DoesNotContain("LICENSE", diff.AddedPaths);
        Assert.Contains("A.cs", diff.UnchangedPaths);
        Assert.Equal(FileChangeStatus.KnownUnsent, nodes[0].ChangeStatus);

        WriteAndTouch(license, "GPLv3 modificado");
        var diff2 = await service.CompareAsync(_folder.Path, nodes, baseline);
        Assert.Contains("LICENSE", diff2.ModifiedPaths);

        // A.cs (WasSent=true) se deja desmarcado en un envío parcial: no debe degradarse.
        var after = service.BuildMergedSnapshot(baseline, Manifest(), _folder.Path);
        Assert.True(after.Entries["A.cs"].WasSent);
        Assert.False(after.Entries["LICENSE"].WasSent);
    }

    [Fact]
    public async Task UnambiguousRename_IsDetectedAndRemovedFromAddedAndDeleted()
    {
        var oldFile = _folder.CreateFile("A.cs", "public class A {}");
        var service = new ProjectSnapshotService(_statePath);
        var baseline = service.BuildMergedSnapshot(null,
            Manifest(sent: new[] { await SentAsync(oldFile, "A.cs") }), _folder.Path);

        File.Delete(oldFile);
        var newFile = _folder.CreateFile("B.cs", "public class A {}");
        var nodes = new[] { MakeNode(newFile, "B.cs") };

        var diff = await service.CompareAsync(_folder.Path, nodes, baseline);
        var rename = Assert.Single(diff.Renamed);
        Assert.Equal("A.cs", rename.OldRelativePath);
        Assert.Equal("B.cs", rename.NewRelativePath);
        Assert.False(string.IsNullOrEmpty(rename.ContentHash));
        Assert.DoesNotContain("A.cs", diff.DeletedPaths);
        Assert.DoesNotContain("B.cs", diff.AddedPaths);
    }

    [Fact]
    public async Task EmptyOrAmbiguousRename_IsNotDetected()
    {
        // Caso 1: archivo vacío eliminado + archivo vacío nuevo
        var emptyOld = _folder.CreateFile("EmptyOld.cs", string.Empty);
        var service = new ProjectSnapshotService(_statePath);
        var baseline = service.BuildMergedSnapshot(null,
            Manifest(sent: new[] { await SentAsync(emptyOld, "EmptyOld.cs") }), _folder.Path);
        File.Delete(emptyOld);
        var emptyNew = _folder.CreateFile("EmptyNew.cs", string.Empty);

        var diff = await service.CompareAsync(_folder.Path,
            new[] { MakeNode(emptyNew, "EmptyNew.cs") }, baseline);
        Assert.Empty(diff.Renamed);
        Assert.Contains("EmptyOld.cs", diff.DeletedPaths);
        Assert.Contains("EmptyNew.cs", diff.AddedPaths);

        // Caso 2: 1 eliminado + 2 copias idénticas nuevas
        var old = _folder.CreateFile("Old.cs", "contenido duplicado");
        var baseline2 = service.BuildMergedSnapshot(null,
            Manifest(sent: new[] { await SentAsync(old, "Old.cs") }), _folder.Path);
        File.Delete(old);
        var copy1 = _folder.CreateFile("Copy1.cs", "contenido duplicado");
        var copy2 = _folder.CreateFile("Copy2.cs", "contenido duplicado");

        var diff2 = await service.CompareAsync(_folder.Path,
            new[] { MakeNode(copy1, "Copy1.cs"), MakeNode(copy2, "Copy2.cs") }, baseline2);
        Assert.Empty(diff2.Renamed);
        Assert.Contains("Old.cs", diff2.DeletedPaths);
        Assert.Contains("Copy1.cs", diff2.AddedPaths);
        Assert.Contains("Copy2.cs", diff2.AddedPaths);
    }

    [Fact]
    public async Task Undo_RestoresPreviousCommitState()
    {
        var fa = _folder.CreateFile("A.cs", "A");
        var service = new ProjectSnapshotService(_statePath);

        var first = service.BuildMergedSnapshot(null,
            Manifest(sent: new[] { await SentAsync(fa, "A.cs") }), _folder.Path);
        await service.SaveAsync(first);
        Assert.False(service.CanUndo());

        var fb = _folder.CreateFile("B.cs", "B");
        var second = service.BuildMergedSnapshot(first,
            Manifest(sent: new[] { await SentAsync(fb, "B.cs") }), _folder.Path);
        await service.SaveAsync(second);
        Assert.True(service.CanUndo());

        Assert.True(service.UndoLastCommit());
        var restored = await service.LoadAsync();
        Assert.NotNull(restored);
        Assert.True(restored!.Entries.ContainsKey("A.cs"));
        Assert.False(restored.Entries.ContainsKey("B.cs"));
        Assert.False(service.CanUndo());
    }

    [Fact]
    public async Task LoadAsync_CorruptFile_ReturnsNull()
    {
        await File.WriteAllTextAsync(_statePath, "{ json inválido");
        var service = new ProjectSnapshotService(_statePath);
        Assert.Null(await service.LoadAsync());
    }

    [Fact]
    public void GetProjectStatePath_NormalizesPath_WhileGetCustomRulesPathRemainsUntouched()
    {
        var settings = new SettingsService();
        var path = _folder.Path;
        var withSlash = path + Path.DirectorySeparatorChar;
        var upper = path.ToUpperInvariant();

        Assert.Equal(settings.GetProjectStatePath(path), settings.GetProjectStatePath(withSlash));
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(settings.GetProjectStatePath(path), settings.GetProjectStatePath(upper));
            // GetCustomRulesPath NO se normaliza (restricción de la tarea)
            Assert.NotEqual(settings.GetCustomRulesPath(path), settings.GetCustomRulesPath(upper));
        }
        Assert.EndsWith("state.json", settings.GetProjectStatePath(path));
        Assert.EndsWith("custom_rules.json", settings.GetCustomRulesPath(path));
    }

    public void Dispose() => _folder.Dispose();
}
