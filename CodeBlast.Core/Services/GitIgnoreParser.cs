using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DotNet.Globbing;

namespace CodeBlast.Core.Services;

public enum IgnoreMatch
{
    None,     // Ninguna regla coincidió
    Ignore,   // La última regla coincidente excluyó la ruta
    Unignore  // La última regla coincidente re-incluyó la ruta (!patrón)
}

public class GitIgnoreParser
{
    private readonly List<IgnoreRule> _rules = new();

    private static readonly HashSet<string> SkippedDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", "node_modules", "bin", "obj", "dist", "build", ".vs", "__pycache__"
    };

    private record IgnoreRule(
        Glob GlobPattern,
        bool IsNegation,
        bool IsDirectoryOnly,
        string RawPattern,
        string GlobString,
        Glob? DescendantGlobPattern = null);

    public Task LoadFromDirectoryAsync(string rootPath)
        => LoadFromDirectoryAsync(rootPath, ".gitignore", ".codeblastignore");

    public async Task LoadFromDirectoryAsync(string rootPath, params string[] fileNames)
    {
        _rules.Clear();
        if (fileNames == null || fileNames.Length == 0) return;

        var ignoreFiles = FindIgnoreFiles(rootPath, fileNames)
            .OrderBy(f => GetDepth(rootPath, f))
            .ThenBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var tasks = ignoreFiles.Select(async file =>
        {
            var basePath = Path.GetDirectoryName(file)!;
            var lines = await File.ReadAllLinesAsync(file);
            return (basePath, lines);
        });

        var results = await Task.WhenAll(tasks);

        foreach (var (basePath, lines) in results)
        {
            foreach (var line in lines)
            {
                var trimmed = line.Trim();
                if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith('#')) continue;

                var isNegation = trimmed.StartsWith('!');
                var rawPattern = isNegation ? trimmed[1..] : trimmed;

                // Normalizar backslashes (Windows) a forward slashes
                rawPattern = rawPattern.Replace('\\', '/');
                var isDirectoryOnly = rawPattern.EndsWith('/');
                if (isDirectoryOnly) rawPattern = rawPattern.TrimEnd('/');
                if (string.IsNullOrEmpty(rawPattern)) continue;

                // Generar el patrón Glob
                string globString;
                if (rawPattern.StartsWith('/'))
                {
                    // Relativo a la ubicación del archivo ignore
                    globString = rawPattern[1..];
                }
                else if (!rawPattern.Contains('/'))
                {
                    // Aplica en cualquier subdirectorio
                    globString = "**/" + rawPattern;
                }
                else
                {
                    globString = rawPattern;
                }

                // Ajustar ruta relativa a la raíz del proyecto para el Glob
                var relativeBase = GetRelativePath(rootPath, basePath).Replace('\\', '/');
                if (!string.IsNullOrEmpty(relativeBase))
                {
                    globString = relativeBase + "/" + globString;
                }

                try
                {
                    var glob = Glob.Parse(globString);
                    // Semántica real de Git: "dir/" también excluye/incluye todo lo descendiente
                    var descendantGlob = isDirectoryOnly ? Glob.Parse(globString + "/**") : null;
                    _rules.Add(new IgnoreRule(glob, isNegation, isDirectoryOnly, rawPattern, globString, descendantGlob));
                }
                catch { /* Ignorar patrones malformados */ }
            }
        }
    }

    public IgnoreMatch Evaluate(string relativePath, bool isDirectory)
    {
        var normalizedPath = relativePath.Replace('\\', '/');
        var result = IgnoreMatch.None;

        foreach (var rule in _rules)
        {
            bool matched;
            if (rule.IsDirectoryOnly)
            {
                // Un archivo llamado "build" no coincide con "build/", pero "build/output.dll" sí
                matched = (isDirectory && rule.GlobPattern.IsMatch(normalizedPath))
                    || (rule.DescendantGlobPattern != null && rule.DescendantGlobPattern.IsMatch(normalizedPath));
            }
            else
            {
                matched = rule.GlobPattern.IsMatch(normalizedPath);
            }

            if (matched)
            {
                result = rule.IsNegation ? IgnoreMatch.Unignore : IgnoreMatch.Ignore;
            }
        }

        return result;
    }

    public bool IsIgnored(string fullPath, string relativePath, bool isDirectory)
        => Evaluate(relativePath, isDirectory) == IgnoreMatch.Ignore;

    /// <summary>
    /// Indica si existe alguna regla de negación (!) cuyo patrón pueda afectar al directorio
    /// indicado o a una ruta descendiente de él. Se comparan segmentos de ruta normalizados
    /// ("/" como separador, sin "/" inicial ni final), donde "**" absorbe cualquier cantidad
    /// de segmentos y "*"/"?" coinciden con un segmento cualquiera.
    /// </summary>
    public bool HasNegationUnder(string relativeDirPath, bool allowUnanchored = true)
    {
        var normalizedDir = relativeDirPath.Replace('\\', '/').Trim('/');
        if (string.IsNullOrEmpty(normalizedDir)) return false;

        var dirSegments = normalizedDir.Split('/', StringSplitOptions.RemoveEmptyEntries);

        foreach (var rule in _rules)
        {
            if (!rule.IsNegation) continue;

            var globString = rule.GlobString.Replace('\\', '/').Trim('/');

            // Cuando el directorio está excluido globalmente, las negaciones no ancladas
            // ("**/...") no deben forzar el descenso en carpetas de dependencias/compilación,
            // salvo que el primer segmento coincida literalmente con la ruta evaluada.
            if (!allowUnanchored && globString.StartsWith("**/", StringComparison.Ordinal))
            {
                var firstSegment = globString[3..]
                    .Split('/', StringSplitOptions.RemoveEmptyEntries)
                    .FirstOrDefault();
                if (string.IsNullOrEmpty(firstSegment)
                    || firstSegment.Contains('*') || firstSegment.Contains('?')
                    || !dirSegments.Any(s => s.Equals(firstSegment, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }
            }

            var globSegments = globString.Split('/', StringSplitOptions.RemoveEmptyEntries);

            if (CanMatchUnder(globSegments, dirSegments))
                return true;
        }

        return false;
    }

    private static bool CanMatchUnder(string[] globSegments, string[] dirSegments)
        => MatchFrom(globSegments, dirSegments, 0, 0, freeTail: true);

    /// <summary>
    /// Determina si los segmentos del glob pueden coincidir con dirSegments seguidos de
    /// cualquier cantidad de segmentos descendientes (freeTail = true desde dirSegments.Length).
    /// </summary>
    private static bool MatchFrom(string[] globSegments, string[] dirSegments, int gi, int di, bool freeTail)
    {
        if (gi == globSegments.Length) return true;

        var segment = globSegments[gi];
        if (segment == "**")
        {
            if (MatchFrom(globSegments, dirSegments, gi + 1, di, freeTail)) return true;
            if (di < dirSegments.Length)
                return MatchFrom(globSegments, dirSegments, gi, di + 1, freeTail);
            return false;
        }

        if (di < dirSegments.Length)
        {
            if (SegmentMatches(segment, dirSegments[di]))
                return MatchFrom(globSegments, dirSegments, gi + 1, di + 1, freeTail);
            return false;
        }

        // Más allá del directorio: los segmentos descendientes son libres,
        // por lo que cualquier segmento restante del glob puede consumirse.
        return freeTail && MatchFrom(globSegments, dirSegments, gi + 1, di, freeTail);
    }

    private static bool SegmentMatches(string pattern, string value)
    {
        if (pattern == "*" || pattern == "?") return true;
        return pattern.Equals(value, StringComparison.OrdinalIgnoreCase)
            || pattern.Contains('*') || pattern.Contains('?');
    }

    private static List<string> FindIgnoreFiles(string rootPath, string[] fileNames)
    {
        var ignoreFiles = new List<string>();
        var pending = new Stack<string>();
        pending.Push(rootPath);

        while (pending.Count > 0)
        {
            var directory = pending.Pop();

            try
            {
                foreach (var file in Directory.EnumerateFiles(directory))
                {
                    var fileName = Path.GetFileName(file);
                    if (fileNames.Any(name => fileName.Equals(name, StringComparison.OrdinalIgnoreCase)))
                    {
                        ignoreFiles.Add(file);
                    }
                }
            }
            catch (UnauthorizedAccessException) { continue; }
            catch (IOException) { continue; }

            try
            {
                foreach (var subDirectory in Directory.EnumerateDirectories(directory))
                {
                    var info = new DirectoryInfo(subDirectory);
                    if ((info.Attributes & (FileAttributes.System | FileAttributes.ReparsePoint)) != 0) continue;
                    if (SkippedDirectories.Contains(info.Name)) continue;
                    pending.Push(subDirectory);
                }
            }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
        }

        return ignoreFiles;
    }

    private static int GetDepth(string rootPath, string file)
    {
        var relativeDir = GetRelativePath(rootPath, Path.GetDirectoryName(file) ?? rootPath).Replace('\\', '/');
        return string.IsNullOrEmpty(relativeDir) ? 0 : relativeDir.Split('/', StringSplitOptions.RemoveEmptyEntries).Length;
    }

    private static string GetRelativePath(string rootPath, string fullPath)
    {
        if (!fullPath.StartsWith(rootPath, StringComparison.OrdinalIgnoreCase)) return fullPath;
        return fullPath[rootPath.Length..].TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }
}
