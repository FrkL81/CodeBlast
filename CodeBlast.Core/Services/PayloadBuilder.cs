using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using CodeBlast.Core.Models;

namespace CodeBlast.Core.Services;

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
    {
        // El mapa incluye todos los archivos seleccionados (incluso binarios), excluyendo solo directorios y excluidos
        var mapNodes = selectedNodes.Where(n => !n.IsExcluded && !n.IsDirectory).ToList();
        // El contenido excluye a los binarios
        var contentNodes = mapNodes.Where(n => !n.IsBinary).ToList();

        if (_outputMode == OutputMode.FileMapOnly)
        {
            return BuildFileMap(mapNodes);
        }

        var content = await BuildContentAsync(contentNodes, ct);
        var binaryBlock = BuildBinaryMetadataBlock(mapNodes, isMarkdown: false);
        var combined = content + binaryBlock;

        if (_outputMode == OutputMode.ContentOnly)
        {
            return combined;
        }

        return BuildFileMap(mapNodes) + "\n\n" + combined;
    }

    public string BuildFileMap(IEnumerable<FileNode> nodes)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Project: {_projectName}");
        sb.AppendLine($"Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine();
        sb.AppendLine($"{_projectName}\\");

        // Build a tree structure from flat relative paths
        var nodeList = nodes.ToList();

        // Use a case-insensitive dictionary to grouping by directory
        var root = new TreeEntry(_projectName);

        foreach (var node in nodeList)
        {
            var parts = node.RelativePath.Split(
                new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) continue;

            var current = root;
            for (int i = 0; i < parts.Length - 1; i++)
                current = current.GetOrAddChild(parts[i], isDir: true);
            current.GetOrAddChild(parts[^1], isDir: false);
        }

        RenderTree(root.Children, sb, prefix: "");
        return sb.ToString();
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
            sb.AppendLine($"{prefix}{(isLast ? "└── " : "├── ")}{entry.Name}{(entry.IsDir ? "\\" : "")}");
            if (entry.Children.Count > 0)
                RenderTree(entry.Children, sb, prefix + (isLast ? "    " : "│   "));
        }
    }

    private class TreeEntry
    {
        public string Name { get; }
        public bool IsDir { get; }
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

    private async Task<string> BuildContentAsync(IEnumerable<FileNode> nodes, CancellationToken ct)
    {
        var nodeList = nodes.ToList();
        var results = new string[nodeList.Count];

        await Parallel.ForEachAsync(
            nodeList.Select((node, i) => (node, i)),
            new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount, CancellationToken = ct },
            async (item, innerCt) =>
            {
                try
                {
                    results[item.i] = await FileContentReader.ReadTextAsync(item.node.FullPath, innerCt);
                }
                catch { results[item.i] = string.Empty; }
            });

        var sb = new StringBuilder();
        for (int i = 0; i < nodeList.Count; i++)
        {
            if (!string.IsNullOrEmpty(results[i]))
            {
                sb.AppendLine($"<file path=\"{nodeList[i].RelativePath}\">");
                sb.AppendLine(results[i]);
                sb.AppendLine("</file>");
                sb.AppendLine();
            }
        }
        return sb.ToString();
    }

    public async Task<string> BuildMarkdownAsync(IEnumerable<FileNode> selectedNodes, CancellationToken ct = default)
    {
        var mapNodes = selectedNodes.Where(n => !n.IsExcluded && !n.IsDirectory).ToList();
        var textSections = new StringBuilder();
        var binarySection = new StringBuilder();

        if (_outputMode != OutputMode.FileMapOnly)
        {
            var contentNodes = mapNodes.Where(n => !n.IsBinary).ToList();
            var contentResults = new string[contentNodes.Count];

            await Parallel.ForEachAsync(
                contentNodes.Select((node, i) => (node, i)),
                new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount, CancellationToken = ct },
                async (item, innerCt) =>
                {
                    try
                    {
                        contentResults[item.i] = await FileContentReader.ReadTextAsync(item.node.FullPath, innerCt);
                    }
                    catch { contentResults[item.i] = string.Empty; }
                });

            for (int i = 0; i < contentNodes.Count; i++)
            {
                if (string.IsNullOrEmpty(contentResults[i])) continue;

                var node = contentNodes[i];
                var extension = Path.GetExtension(node.Name).TrimStart('.');
                var languageHint = GetLanguageHint(extension);

                textSections.AppendLine();
                textSections.AppendLine($"### {node.RelativePath}");
                textSections.AppendLine();
                textSections.AppendLine($"```{languageHint}");
                textSections.AppendLine(contentResults[i]);
                textSections.AppendLine("```");
            }

            binarySection.Append(BuildBinaryMetadataBlock(mapNodes, isMarkdown: true));
        }

        if (_outputMode == OutputMode.ContentOnly)
        {
            return (textSections.ToString() + binarySection.ToString()).TrimStart('\r', '\n');
        }

        var sb = new StringBuilder();
        sb.AppendLine("## File Map");
        sb.AppendLine();
        sb.AppendLine("```");
        sb.Append(BuildFileMap(mapNodes));
        sb.AppendLine("```");
        sb.AppendLine();

        if (_outputMode == OutputMode.Both && (textSections.Length > 0 || binarySection.Length > 0))
        {
            sb.AppendLine("## Files");
            sb.Append(textSections);
            sb.Append(binarySection);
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
