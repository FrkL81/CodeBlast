using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CodeBlast.Core.Models;

namespace CodeBlast.Core.Services;

public sealed record SnapshotFileEntry(
    string RelativePath,
    long SizeBytes,
    DateTime LastWriteUtc,
    string ContentHash,
    bool IsBinary,
    bool WasSent);

public sealed class ProjectSnapshot
{
    public int SchemaVersion { get; set; } = 1;
    public DateTime CapturedAtUtc { get; set; }
    public Dictionary<string, SnapshotFileEntry> Entries { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed record RenamedFileInfo(string OldRelativePath, string NewRelativePath, string ContentHash);

public sealed record SnapshotDiffResult(
    bool HasBaseline,
    DateTime? BaselineCapturedAtUtc,
    List<string> AddedPaths,
    List<string> ModifiedPaths,
    List<string> UnchangedPaths,
    List<string> KnownUnsentPaths,
    List<string> DeletedPaths,
    List<RenamedFileInfo> Renamed);

public sealed record PendingSnapshotManifest(
    IReadOnlyList<SentFileManifestEntry> SentEntries,
    IReadOnlyList<SnapshotFileEntry> UnselectedNewEntries,
    IReadOnlyList<string> ReportedDeletes,
    IReadOnlyList<RenamedFileInfo> ReportedRenames);

/// <summary>Línea base SHA-256 por proyecto, diff y fusión de envíos parciales (sin tocar el repo).</summary>
public sealed class ProjectSnapshotService
{
    public static readonly string EmptyTextHash = ComputeTextHash(string.Empty);

    private readonly SettingsService _settingsService;
    private readonly string? _explicitStatePath;
    private string? _statePath;

    public ProjectSnapshotService(string? statePath = null, SettingsService? settingsService = null)
    {
        _explicitStatePath = statePath;
        _statePath = statePath;
        _settingsService = settingsService ?? new SettingsService();
    }

    /// <summary>Selecciona el state.json del proyecto actual (ignorado si se construyó con ruta explícita).</summary>
    public void SetProject(string projectPath)
    {
        if (_explicitStatePath == null && !string.IsNullOrWhiteSpace(projectPath))
            _statePath = _settingsService.GetProjectStatePath(projectPath);
    }

    private string StatePath => _statePath
        ?? throw new InvalidOperationException("No se ha seleccionado ningún proyecto para el snapshot.");

    private static string GetPrevStatePath(string statePath)
        => Path.Combine(Path.GetDirectoryName(statePath)!, "state.prev.json");

    public bool CanUndo() => File.Exists(GetPrevStatePath(StatePath));

    public bool UndoLastCommit()
    {
        var prev = GetPrevStatePath(StatePath);
        if (!File.Exists(prev)) return false;

        var dir = Path.GetDirectoryName(StatePath)!;
        Directory.CreateDirectory(dir);
        File.Copy(prev, StatePath, overwrite: true);
        File.Delete(prev);
        return true;
    }

    public async Task<ProjectSnapshot?> LoadAsync()
    {
        var path = StatePath;
        if (!File.Exists(path)) return null;

        try
        {
            var json = await File.ReadAllTextAsync(path);
            var snapshot = JsonSerializer.Deserialize<ProjectSnapshot>(json);
            if (snapshot == null || snapshot.SchemaVersion != 1 || snapshot.Entries == null)
                return null;

            // System.Text.Json no respeta el comparador del diccionario: reconstruimos sin distinguir mayúsculas.
            var entries = new Dictionary<string, SnapshotFileEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in snapshot.Entries)
            {
                var key = NormalizeRelativePath(kv.Key);
                if (!string.IsNullOrEmpty(key))
                    entries[key] = kv.Value with { RelativePath = key };
            }
            snapshot.Entries = entries;
            return snapshot;
        }
        catch
        {
            return null;
        }
    }

    public async Task SaveAsync(ProjectSnapshot snapshot)
    {
        var path = StatePath;
        var dir = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(dir);

        // Respaldo de 1 nivel para Deshacer.
        if (File.Exists(path))
            File.Copy(path, GetPrevStatePath(path), overwrite: true);

        var json = JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true });
        var tmp = path + ".tmp";
        try
        {
            await File.WriteAllTextAsync(tmp, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(tmp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmp))
            {
                try { File.Delete(tmp); } catch { /* best-effort */ }
            }
        }
    }

    public static string NormalizeRelativePath(string path)
        => path.Replace('\\', '/').TrimStart('/');

    public static string ComputeTextHash(string content)
    {
        var normalized = content.Replace("\r\n", "\n").Replace('\r', '\n');
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized))).ToLowerInvariant();
    }

    public static async Task<string> ComputeBinaryHash(string fullPath, CancellationToken ct = default)
    {
        using var sha = SHA256.Create();
        await using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var hash = await sha.ComputeHashAsync(stream, ct);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static async Task<string> ComputeContentHashAsync(string fullPath, bool isBinary, CancellationToken ct = default)
        => isBinary
            ? await ComputeBinaryHash(fullPath, ct)
            : ComputeTextHash(await FileContentReader.ReadTextAsync(fullPath, ct));

    public async Task<SnapshotDiffResult> CompareAsync(
        string rootPath,
        IEnumerable<FileNode> scannedFiles,
        ProjectSnapshot? baseline,
        CancellationToken ct = default)
    {
        var added = new List<string>();
        var modified = new List<string>();
        var unchanged = new List<string>();
        var knownUnsent = new List<string>();
        var deleted = new List<string>();
        var renamed = new List<RenamedFileInfo>();

        if (baseline == null)
            return new SnapshotDiffResult(false, null, added, modified, unchanged, knownUnsent, deleted, renamed);

        var nodes = scannedFiles
            .Where(n => !n.IsDirectory && !n.IsExcluded)
            .ToList();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var scannedByPath = new Dictionary<string, FileNode>(StringComparer.OrdinalIgnoreCase);

        foreach (var node in nodes)
        {
            var rel = NormalizeRelativePath(node.RelativePath);
            if (string.IsNullOrEmpty(rel)) continue;
            seen.Add(rel);
            scannedByPath[rel] = node;

            if (!baseline.Entries.TryGetValue(rel, out var entry))
            {
                added.Add(rel);
                node.ChangeStatus = FileChangeStatus.Added;
                continue;
            }

            var fi = new FileInfo(node.FullPath);
            bool fastMatch = fi.Exists
                && entry.SizeBytes == fi.Length
                && Math.Abs((entry.LastWriteUtc - fi.LastWriteTimeUtc).TotalSeconds) < 1;

            bool hashEqual;
            if (fastMatch)
            {
                hashEqual = true;
            }
            else
            {
                string? hash = null;
                try { hash = await ComputeContentHashAsync(node.FullPath, node.IsBinary, ct); }
                catch { /* lectura fallida: no se considera idéntico */ }
                hashEqual = hash != null
                    && string.Equals(hash, entry.ContentHash, StringComparison.OrdinalIgnoreCase);
            }

            if (hashEqual)
            {
                if (entry.WasSent)
                {
                    unchanged.Add(rel);
                    node.ChangeStatus = FileChangeStatus.Unchanged;
                }
                else
                {
                    knownUnsent.Add(rel);
                    node.ChangeStatus = FileChangeStatus.KnownUnsent;
                }
            }
            else
            {
                modified.Add(rel);
                node.ChangeStatus = FileChangeStatus.Modified;
            }
        }

        // Un archivo ausente en el escaneo solo es "eliminado" si tampoco existe en disco
        // (si sigue ahí, está excluido por .gitignore/.codeblastignore).
        foreach (var entry in baseline.Entries.Values)
        {
            var rel = NormalizeRelativePath(entry.RelativePath);
            if (seen.Contains(rel)) continue;
            var fullPath = Path.Combine(rootPath, rel.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(fullPath))
                deleted.Add(rel);
        }

        if (deleted.Count > 0 && added.Count > 0)
        {
            var deletedByHash = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in deleted)
            {
                if (!baseline.Entries.TryGetValue(d, out var entry)) continue;
                var hash = entry.ContentHash;
                if (string.IsNullOrEmpty(hash) || string.Equals(hash, EmptyTextHash, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!deletedByHash.TryGetValue(hash, out var list))
                    deletedByHash[hash] = list = new List<string>();
                list.Add(d);
            }

            var addedByHash = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in added)
            {
                if (!scannedByPath.TryGetValue(a, out var node)) continue;
                string hash;
                try { hash = await ComputeContentHashAsync(node.FullPath, node.IsBinary, ct); }
                catch { continue; }
                if (string.IsNullOrEmpty(hash) || string.Equals(hash, EmptyTextHash, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!addedByHash.TryGetValue(hash, out var list))
                    addedByHash[hash] = list = new List<string>();
                list.Add(a);
            }

            var matchedDeleted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var matchedAdded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (hash, deletedList) in deletedByHash)
            {
                if (deletedList.Count != 1) continue; // ambigüedad entre eliminados
                if (!addedByHash.TryGetValue(hash, out var addedList) || addedList.Count != 1) continue; // ambigüedad entre nuevos

                var oldPath = deletedList[0];
                var newPath = addedList[0];
                renamed.Add(new RenamedFileInfo(oldPath, newPath, hash));
                matchedDeleted.Add(oldPath);
                matchedAdded.Add(newPath);
            }

            deleted.RemoveAll(p => matchedDeleted.Contains(p));
            added.RemoveAll(p => matchedAdded.Contains(p));
        }

        return new SnapshotDiffResult(true, baseline.CapturedAtUtc,
            added, modified, unchanged, knownUnsent, deleted, renamed);
    }

    public ProjectSnapshot BuildMergedSnapshot(ProjectSnapshot? baseline, PendingSnapshotManifest manifest, string rootPath)
    {
        var entries = new Dictionary<string, SnapshotFileEntry>(StringComparer.OrdinalIgnoreCase);
        if (baseline?.Entries != null)
        {
            foreach (var kv in baseline.Entries)
            {
                var key = NormalizeRelativePath(kv.Key);
                if (!string.IsNullOrEmpty(key))
                    entries[key] = kv.Value with { RelativePath = key };
            }
        }

        // Enviados: upsert con el hash calculado durante la construcción del payload (sin releer disco).
        foreach (var sent in manifest.SentEntries)
        {
            var rel = NormalizeRelativePath(sent.RelativePath);
            if (string.IsNullOrEmpty(rel)) continue;
            entries[rel] = new SnapshotFileEntry(
                rel, sent.SizeBytes, sent.LastWriteUtc, sent.ContentHash, sent.IsBinary, true);
        }

        // No seleccionados: nunca degradar un archivo previamente enviado a WasSent=false.
        foreach (var unselected in manifest.UnselectedNewEntries)
        {
            var rel = NormalizeRelativePath(unselected.RelativePath);
            if (string.IsNullOrEmpty(rel)) continue;
            if (entries.TryGetValue(rel, out var existing) && existing.WasSent) continue;
            entries[rel] = unselected with { RelativePath = rel, WasSent = false };
        }

        // Renombrados: mover entrada conservando el hash del contenido idéntico.
        foreach (var rename in manifest.ReportedRenames)
        {
            var oldRel = NormalizeRelativePath(rename.OldRelativePath);
            var newRel = NormalizeRelativePath(rename.NewRelativePath);
            entries.Remove(oldRel);

            var fullPath = Path.Combine(rootPath, newRel.Replace('/', Path.DirectorySeparatorChar));
            long size = 0;
            var lastWriteUtc = DateTime.UtcNow;
            bool isBinary = baseline != null && baseline.Entries.TryGetValue(oldRel, out var oldEntry) && oldEntry.IsBinary;
            if (File.Exists(fullPath))
            {
                var fi = new FileInfo(fullPath);
                size = fi.Length;
                lastWriteUtc = fi.LastWriteTimeUtc;
                isBinary = BinaryDetector.IsBinaryByExtension(fullPath);
            }
            entries[newRel] = new SnapshotFileEntry(newRel, size, lastWriteUtc, rename.ContentHash, isBinary, true);
        }

        foreach (var del in manifest.ReportedDeletes)
            entries.Remove(NormalizeRelativePath(del));

        return new ProjectSnapshot
        {
            SchemaVersion = 1,
            CapturedAtUtc = DateTime.UtcNow,
            Entries = entries
        };
    }
}
