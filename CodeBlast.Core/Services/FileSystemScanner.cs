using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CodeBlast.Core.Collections;
using CodeBlast.Core.Models;

namespace CodeBlast.Core.Services;

public class FileSystemScanner
{
    private readonly ExclusionEngine _exclusionEngine;
    private readonly string _rootPath;
    private readonly bool _treatSvgAsBinary;
    private readonly bool _allowBinarySelection;

    public FileSystemScanner(string rootPath, ExclusionEngine exclusionEngine)
        : this(rootPath, exclusionEngine, treatSvgAsBinary: false, allowBinarySelection: false)
    {
    }

    public FileSystemScanner(
        string rootPath,
        ExclusionEngine exclusionEngine,
        bool treatSvgAsBinary = false,
        bool allowBinarySelection = false)
    {
        _rootPath = rootPath;
        _exclusionEngine = exclusionEngine;
        _treatSvgAsBinary = treatSvgAsBinary;
        _allowBinarySelection = allowBinarySelection;
    }

    public async Task<BulkObservableCollection<FileNode>> ScanAsync()
    {
        var rootNodes = new BulkObservableCollection<FileNode>();
        // Ejecutar el escaneo real en el ThreadPool
        await Task.Run(() => ScanDirectoryAsync(_rootPath, null, rootNodes));
        return rootNodes;
    }

    private async Task ScanDirectoryAsync(
        string directoryPath,
        FileNode? parentNode,
        BulkObservableCollection<FileNode> nodes,
        bool ancestorExcluded = false)
    {
        try
        {
            Logger.Log($"Scanning directory: {directoryPath}");
            var options = new EnumerationOptions 
            { 
                RecurseSubdirectories = false, 
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.System | FileAttributes.ReparsePoint
            };

            var entries = Directory.EnumerateFileSystemEntries(directoryPath, "*", options).ToList();
            var filePaths = entries.Where(e => !Directory.Exists(e)).OrderBy(Path.GetFileName).ToList();
            var subDirPaths = entries.Where(e => Directory.Exists(e)).OrderBy(Path.GetFileName).ToList();

            var currentLevelNodes = new List<FileNode>();

            // Procesar archivos
            foreach (var file in filePaths)
            {
                var relativePath = GetRelativePath(_rootPath, file);
                var isExcluded = _exclusionEngine.IsExcluded(file, relativePath, false);
                
                // Early exit absoluto: si está excluido (incluyendo bajo un ancestro excluido
                // por el que se descendió por negaciones), no existe para CodeBlast.
                if (isExcluded) continue;
                
                var isBinaryFast = BinaryDetector.IsBinaryByExtension(file, _treatSvgAsBinary);
                var needsVerification = !isBinaryFast && string.IsNullOrEmpty(Path.GetExtension(file));
                long sizeBytes;
                try { sizeBytes = new FileInfo(file).Length; }
                catch { sizeBytes = 0; }

                var node = new FileNode
                {
                    Name = Path.GetFileName(file),
                    FullPath = file,
                    RelativePath = relativePath,
                    IsDirectory = false,
                    IsExcluded = false, // Siempre false porque los excluidos no llegan aquí
                    IsBinary = isBinaryFast,
                    NeedsBinaryVerification = needsVerification,
                    SizeBytes = sizeBytes,
                    AllowBinarySelection = _allowBinarySelection,
                    Parent = parentNode
                };
                currentLevelNodes.Add(node);
            }

            // Procesar directorios
            var subTasks = new List<(FileNode Node, string Path, bool AncestorExcluded)>();
            foreach (var subdir in subDirPaths)
            {
                var dirName = Path.GetFileName(subdir);
                if (dirName == ".git") continue;

                var relativePath = GetRelativePath(_rootPath, subdir);
                var isExcluded = _exclusionEngine.IsExcluded(subdir, relativePath, true);

                if (isExcluded)
                {
                    // Solo descender si puede haber negaciones (!) debajo que rescaten rutas.
                    if (!_exclusionEngine.ShouldTraverseDirectory(subdir, relativePath))
                        continue;

                    var tempNode = new FileNode
                    {
                        Name = dirName,
                        FullPath = subdir,
                        RelativePath = relativePath,
                        IsDirectory = true,
                        IsExcluded = false,
                        Parent = parentNode
                    };

                    await ScanDirectoryAsync(subdir, tempNode, tempNode.Children, ancestorExcluded: true);

                    // Evitar mostrar carpetas ignoradas vacías en el árbol
                    if (tempNode.Children.Count > 0)
                        currentLevelNodes.Add(tempNode);
                    continue;
                }

                var dirNode = new FileNode
                {
                    Name = dirName,
                    FullPath = subdir,
                    RelativePath = relativePath,
                    IsDirectory = true,
                    IsExcluded = false,
                    Parent = parentNode
                };

                currentLevelNodes.Add(dirNode);
                // El directorio dejó de estar excluido (p. ej. rescatado por !Instruc/):
                // sus descendientes ya no arrastran un ancestro excluido.
                subTasks.Add((dirNode, subdir, AncestorExcluded: false));
            }

            nodes.AddRange(currentLevelNodes);

            // Recursión paralela real usando el ThreadPool
            if (subTasks.Count > 0)
            {
                await Task.WhenAll(subTasks.Select(t =>
                    Task.Run(() => ScanDirectoryAsync(t.Path, t.Node, t.Node.Children, t.AncestorExcluded))));
            }
            Logger.Log($"Completed directory scan: {directoryPath}");
        }
        catch (UnauthorizedAccessException) { Logger.Log($"Unauthorized access: {directoryPath}", "WARN"); }
        catch (IOException ex) { Logger.Log($"IO error scanning {directoryPath}: {ex.Message}", "WARN"); }
    }

    private static string GetRelativePath(string rootPath, string fullPath)
    {
        if (!fullPath.StartsWith(rootPath, StringComparison.OrdinalIgnoreCase))
            return fullPath;

        var relative = fullPath[rootPath.Length..].TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return relative;
    }
}
