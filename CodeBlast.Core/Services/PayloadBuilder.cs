using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CodeBlast.Core.Models;

namespace CodeBlast.Core.Services;

public sealed record SentFileManifestEntry(
    string RelativePath,
    long SizeBytes,
    DateTime LastWriteUtc,
    string ContentHash,
    bool IsBinary);

public sealed record DeltaContext(
    DateTime BaselineCapturedAtUtc,
    IReadOnlySet<string> AddedPaths,
    IReadOnlySet<string> ModifiedPaths,
    IReadOnlyList<string> DeletedPaths,
    IReadOnlyList<RenamedFileInfo> Renamed,
    IReadOnlyList<FileNode> AllScannedFiles);

public sealed record PayloadBuildResult(
    string Payload,
    IReadOnlyList<SentFileManifestEntry> SentEntries,
    IReadOnlyList<string> FailedPaths,
    IReadOnlyList<string> ReportedDeletes,
    IReadOnlyList<RenamedFileInfo> ReportedRenames);

public class PayloadBuilder
{
    private readonly OutputMode _outputMode;
    private readonly string _projectName;
    private readonly bool _includeBinaryMetadata;

    public PayloadBuilder(OutputMode outputMode, string projectName, bool includeBinaryMetadata = false)
    {
        _outputMode = outputMode;
        _projectName = projectName;
        _includeBinaryMetadata = includeBinaryMetadata;
    }

    /// <summary>Formatea la entrada de metadatos de un archivo binario (reutilizable para conteo de tokens).</summary>
    public static string FormatBinaryEntry(FileNode node, BinaryMetadata metadata, bool isMarkdown)
    {
        if (isMarkdown)
        {
            return $"### {node.RelativePath}\n\n> {metadata.ToSummaryText()}";
        }

        var sb = new StringBuilder();
        sb.Append($"<file path=\"{SecurityElement.Escape(node.RelativePath)}\" binary=\"true\" ");
        sb.Append($"category=\"{SecurityElement.Escape(metadata.Category)}\" ");
        sb.Append($"size=\"{SecurityElement.Escape(metadata.FormatSize())}\"");

        var dimensions = metadata.FormatDimensions();
        if (!string.IsNullOrEmpty(dimensions))
            sb.Append($" dimensions=\"{SecurityElement.Escape(dimensions!)}\"");

        if (!string.IsNullOrWhiteSpace(metadata.FileVersion))
            sb.Append($" version=\"{SecurityElement.Escape(metadata.FileVersion!)}\"");

        sb.Append(" />");
        return sb.ToString();
    }

    public async Task<string> BuildAsync(IEnumerable<FileNode> selectedNodes, CancellationToken ct = default)
        => (await BuildWithManifestAsync(selectedNodes, isMarkdown: false, delta: null, ct)).Payload;

    public async Task<string> BuildMarkdownAsync(IEnumerable<FileNode> selectedNodes, CancellationToken ct = default)
        => (await BuildWithManifestAsync(selectedNodes, isMarkdown: true, delta: null, ct)).Payload;

    public string BuildFileMap(IEnumerable<FileNode> nodes)
        => RenderFileMap(nodes.Select(n => (n.RelativePath, string.Empty)), headerLines: null);

    private string BuildDeltaFileMap(DeltaContext delta, HashSet<string> selectedPaths)
    {
        var renameTargets = new HashSet<string>(
            delta.Renamed.Select(r => ProjectSnapshotService.NormalizeRelativePath(r.NewRelativePath)),
            StringComparer.OrdinalIgnoreCase);

        var items = delta.AllScannedFiles
            .Where(n => !n.IsExcluded && !n.IsDirectory)
            .Select(n =>
            {
                var rel = ProjectSnapshotService.NormalizeRelativePath(n.RelativePath);
                return (n.RelativePath, Label: GetDeltaLabel(rel, selectedPaths, delta, renameTargets));
            });

        var header = $"Update (delta since {delta.BaselineCapturedAtUtc:yyyy-MM-dd HH:mm} UTC) — "
            + $"{delta.ModifiedPaths.Count} modified, {delta.AddedPaths.Count} new, "
            + $"{delta.Renamed.Count} renamed, {delta.DeletedPaths.Count} deleted";

        return RenderFileMap(items, headerLines: new[] { header });
    }

    private static string GetDeltaLabel(
        string rel,
        HashSet<string> selectedPaths,
        DeltaContext delta,
        HashSet<string> renameTargets)
    {
        if (renameTargets.Contains(rel)) return " [R]";
        bool isSelected = selectedPaths.Contains(rel);
        if (delta.AddedPaths.Contains(rel)) return isSelected ? " [+]" : " [+, no incluido]";
        if (delta.ModifiedPaths.Contains(rel)) return isSelected ? " [M]" : " [M, no incluido]";
        return string.Empty;
    }

    private string RenderFileMap(IEnumerable<(string RelativePath, string Label)> items, string[]? headerLines)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Project: {_projectName}");
        sb.AppendLine($"Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        if (headerLines != null)
            foreach (var line in headerLines)
                sb.AppendLine(line);
        sb.AppendLine();
        sb.AppendLine($"{_projectName}\\");

        var root = BuildTreeRoot(items);
        RenderTree(root.Children, sb, prefix: "");
        return sb.ToString();
    }

    private static TreeEntry BuildTreeRoot(IEnumerable<(string RelativePath, string Label)> items)
    {
        var root = new TreeEntry(string.Empty);
        foreach (var (relativePath, label) in items)
        {
            var parts = relativePath.Split(
                new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) continue;

            var current = root;
            for (int i = 0; i < parts.Length - 1; i++)
                current = current.GetOrAddChild(parts[i], isDir: true);
            current.GetOrAddChild(parts[^1], isDir: false).Label = label;
        }
        return root;
    }

    private string BuildBinaryMetadataBlock(List<FileNode> mapNodes, bool isMarkdown)
    {
        if (!_includeBinaryMetadata || _outputMode == OutputMode.FileMapOnly) return string.Empty;

        var sb = new StringBuilder();
        foreach (var node in mapNodes.Where(n => n.IsBinary))
        {
            var metadata = BinaryMetadataReader.Read(node.FullPath);
            var entry = FormatBinaryEntry(node, metadata, isMarkdown);
            sb.AppendLine(entry);
            if (isMarkdown) sb.AppendLine();
        }
        return sb.ToString();
    }

    private static void RenderTree(List<TreeEntry> entries, StringBuilder sb, string prefix)
    {
        var sortedEntries = entries.OrderByDescending(e => e.IsDir).ThenBy(e => e.Name).ToList();
        for (int i = 0; i < sortedEntries.Count; i++)
        {
            var entry = sortedEntries[i];
            bool isLast = i == sortedEntries.Count - 1;
            sb.AppendLine($"{prefix}{(isLast ? "└── " : "├── ")}{entry.Name}{(entry.IsDir ? "\\" : "")}{entry.Label}");
            if (entry.Children.Count > 0)
                RenderTree(entry.Children, sb, prefix + (isLast ? "    " : "│   "));
        }
    }

    private class TreeEntry
    {
        public string Name { get; }
        public bool IsDir { get; }
        public string Label { get; set; } = string.Empty;
        public List<TreeEntry> Children { get; } = new();

        public TreeEntry(string name, bool isDir = true) { Name = name; IsDir = isDir; }

        public TreeEntry GetOrAddChild(string name, bool isDir)
        {
            var existing = Children.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase) && c.IsDir == isDir);
            if (existing != null) return existing;
            var entry = new TreeEntry(name, isDir);
            Children.Add(entry);
            return entry;
        }
    }

    private readonly record struct ContentReadResult(bool Success, string Content);

    /// <summary>Lee todos los nodos conservando la distinción entre lectura exitosa (incluso vacía) y error.</summary>
    private static async Task<ContentReadResult[]> ReadContentsAsync(IReadOnlyList<FileNode> nodes, CancellationToken ct)
    {
        var results = new ContentReadResult[nodes.Count];

        await Parallel.ForEachAsync(
            nodes.Select((node, i) => (node, i)),
            new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount, CancellationToken = ct },
            async (item, innerCt) =>
            {
                try
                {
                    var content = await FileContentReader.ReadTextAsync(item.node.FullPath, innerCt);
                    results[item.i] = new ContentReadResult(true, content);
                }
                catch
                {
                    results[item.i] = new ContentReadResult(false, string.Empty);
                }
            });

        return results;
    }

    private static SentFileManifestEntry CreateManifestEntry(FileNode node, string rel, string hash, bool isBinary)
    {
        var fi = new FileInfo(node.FullPath);
        return new SentFileManifestEntry(
            rel,
            fi.Exists ? fi.Length : node.SizeBytes,
            fi.Exists ? fi.LastWriteTimeUtc : DateTime.UtcNow,
            hash,
            isBinary);
    }

    /// <summary>Construye el payload y el manifiesto exacto de archivos enviados (sin releer disco al confirmar).</summary>
    public async Task<PayloadBuildResult> BuildWithManifestAsync(
        IEnumerable<FileNode> selectedNodes,
        bool isMarkdown,
        DeltaContext? delta = null,
        CancellationToken ct = default)
    {
        var selectedList = selectedNodes.Where(n => !n.IsExcluded && !n.IsDirectory).ToList();
        var selectedPaths = new HashSet<string>(
            selectedList.Select(n => ProjectSnapshotService.NormalizeRelativePath(n.RelativePath)),
            StringComparer.OrdinalIgnoreCase);

        var renameTargets = delta == null
            ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(
                delta.Renamed.Select(r => ProjectSnapshotService.NormalizeRelativePath(r.NewRelativePath)),
                StringComparer.OrdinalIgnoreCase);

        // En modo delta, los destinos de renombrado no llevan cuerpo (evita reenviar código idéntico).
        var contentNodes = selectedList
            .Where(n => !n.IsBinary && !renameTargets.Contains(ProjectSnapshotService.NormalizeRelativePath(n.RelativePath)))
            .ToList();
        var contentResults = await ReadContentsAsync(contentNodes, ct);

        var sentEntries = new List<SentFileManifestEntry>();
        var failedPaths = new List<string>();
        for (int i = 0; i < contentNodes.Count; i++)
        {
            var node = contentNodes[i];
            var rel = ProjectSnapshotService.NormalizeRelativePath(node.RelativePath);
            if (!contentResults[i].Success)
            {
                failedPaths.Add(rel);
                continue;
            }
            sentEntries.Add(CreateManifestEntry(node, rel,
                ProjectSnapshotService.ComputeTextHash(contentResults[i].Content), isBinary: false));
        }

        if (_includeBinaryMetadata && _outputMode != OutputMode.FileMapOnly)
        {
            foreach (var node in selectedList.Where(n => n.IsBinary))
            {
                var rel = ProjectSnapshotService.NormalizeRelativePath(node.RelativePath);
                try
                {
                    sentEntries.Add(CreateManifestEntry(node, rel,
                        await ProjectSnapshotService.ComputeBinaryHash(node.FullPath, ct), isBinary: true));
                }
                catch
                {
                    failedPaths.Add(rel);
                }
            }
        }

        var reportedDeletes = new List<string>();
        var reportedRenames = new List<RenamedFileInfo>();
        if (delta != null && _outputMode != OutputMode.FileMapOnly)
        {
            reportedDeletes.AddRange(delta.DeletedPaths);
            reportedRenames.AddRange(delta.Renamed);
        }

        var payload = isMarkdown
            ? BuildMarkdownPayload(selectedList, contentNodes, contentResults, delta, selectedPaths)
            : BuildXmlPayload(selectedList, contentNodes, contentResults, delta, selectedPaths);

        return new PayloadBuildResult(payload, sentEntries, failedPaths, reportedDeletes, reportedRenames);
    }

    private string BuildXmlPayload(
        List<FileNode> mapNodes,
        List<FileNode> contentNodes,
        ContentReadResult[] contentResults,
        DeltaContext? delta,
        HashSet<string> selectedPaths)
    {
        var content = new StringBuilder();
        for (int i = 0; i < contentNodes.Count; i++)
        {
            // Un archivo leído correctamente siempre se emite, aunque esté vacío.
            if (!contentResults[i].Success) continue;
            content.AppendLine($"<file path=\"{contentNodes[i].RelativePath}\">");
            if (!string.IsNullOrEmpty(contentResults[i].Content))
                content.AppendLine(contentResults[i].Content);
            content.AppendLine("</file>");
            content.AppendLine();
        }

        var combined = new StringBuilder(content.ToString());
        combined.Append(BuildBinaryMetadataBlock(mapNodes, isMarkdown: false));

        if (delta != null && _outputMode != OutputMode.FileMapOnly)
        {
            if (delta.Renamed.Count > 0)
            {
                combined.AppendLine("<renamed-files>");
                foreach (var r in delta.Renamed)
                    combined.AppendLine($"<rename from=\"{SecurityElement.Escape(r.OldRelativePath)}\" to=\"{SecurityElement.Escape(r.NewRelativePath)}\" />");
                combined.AppendLine("</renamed-files>");
            }
            if (delta.DeletedPaths.Count > 0)
            {
                combined.AppendLine("<deleted-files>");
                foreach (var d in delta.DeletedPaths)
                    combined.AppendLine($"<file path=\"{SecurityElement.Escape(d)}\" />");
                combined.AppendLine("</deleted-files>");
            }
        }

        var fileMap = _outputMode == OutputMode.ContentOnly
            ? string.Empty
            : (delta != null ? BuildDeltaFileMap(delta, selectedPaths) : BuildFileMap(mapNodes));

        return _outputMode switch
        {
            OutputMode.FileMapOnly => fileMap,
            OutputMode.ContentOnly => combined.ToString(),
            _ => fileMap + "\n\n" + combined.ToString()
        };
    }

    private string BuildMarkdownPayload(
        List<FileNode> mapNodes,
        List<FileNode> contentNodes,
        ContentReadResult[] contentResults,
        DeltaContext? delta,
        HashSet<string> selectedPaths)
    {
        var textSections = new StringBuilder();
        if (_outputMode != OutputMode.FileMapOnly)
        {
            for (int i = 0; i < contentNodes.Count; i++)
            {
                if (!contentResults[i].Success) continue;
                var node = contentNodes[i];
                var extension = Path.GetExtension(node.Name).TrimStart('.');
                var languageHint = GetLanguageHint(extension);

                textSections.AppendLine();
                textSections.AppendLine($"### {node.RelativePath}");
                textSections.AppendLine();
                textSections.AppendLine($"```{languageHint}");
                if (!string.IsNullOrEmpty(contentResults[i].Content))
                    textSections.AppendLine(contentResults[i].Content);
                textSections.AppendLine("```");
            }
        }

        var binarySection = new StringBuilder();
        if (_outputMode != OutputMode.FileMapOnly)
            binarySection.Append(BuildBinaryMetadataBlock(mapNodes, isMarkdown: true));

        var changeSections = new StringBuilder();
        if (delta != null && _outputMode != OutputMode.FileMapOnly)
        {
            if (delta.Renamed.Count > 0)
            {
                changeSections.AppendLine();
                changeSections.AppendLine("## Renamed Files");
                changeSections.AppendLine();
                foreach (var r in delta.Renamed)
                    changeSections.AppendLine($"- `{r.OldRelativePath}` → `{r.NewRelativePath}`");
            }
            if (delta.DeletedPaths.Count > 0)
            {
                changeSections.AppendLine();
                changeSections.AppendLine("## Deleted Files");
                changeSections.AppendLine();
                foreach (var d in delta.DeletedPaths)
                    changeSections.AppendLine($"- `{d}`");
            }
        }

        var body = textSections.ToString() + binarySection.ToString() + changeSections.ToString();

        if (_outputMode == OutputMode.ContentOnly)
            return body.TrimStart('\r', '\n');

        var sb = new StringBuilder();
        sb.AppendLine("## File Map");
        sb.AppendLine();
        sb.AppendLine("```");
        sb.Append(delta != null ? BuildDeltaFileMap(delta, selectedPaths) : BuildFileMap(mapNodes));
        sb.AppendLine("```");
        sb.AppendLine();

        if (_outputMode == OutputMode.Both && body.Length > 0)
        {
            sb.AppendLine("## Files");
            sb.Append(body);
        }

        return sb.ToString();
    }

    private static string GetLanguageHint(string extension)
    {
        return extension.ToLowerInvariant() switch
        {
            "cs" => "csharp",
            "vb" => "vb",
            "fs" => "fsharp",
            "js" => "javascript",
            "ts" => "typescript",
            "jsx" => "jsx",
            "tsx" => "tsx",
            "py" => "python",
            "java" => "java",
            "cpp" => "cpp",
            "c" => "c",
            "h" => "c",
            "go" => "go",
            "rs" => "rust",
            "swift" => "swift",
            "kt" => "kotlin",
            "rb" => "ruby",
            "php" => "php",
            "html" => "html",
            "css" => "css",
            "scss" => "scss",
            "xml" => "xml",
            "json" => "json",
            "yaml" => "yaml",
            "yml" => "yaml",
            "md" => "markdown",
            "sh" => "bash",
            "ps1" => "powershell",
            "bat" => "batch",
            "sql" => "sql",
            _ => string.Empty
        };
    }
}
