using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DotNet.Globbing;

namespace CodeBlast.Core.Services;

public class CustomRulesService
{
    private readonly List<string> _rawRules = new();
    private readonly List<Glob> _parsedRules = new();

    public IReadOnlyList<string> Rules => _rawRules.AsReadOnly();

    public void AddRule(string pattern)
    {
        if (!_rawRules.Contains(pattern))
        {
            var rules = _rawRules.ToList();
            rules.Add(pattern);
            SetRules(rules);
        }
    }

    public void RemoveRule(string pattern)
    {
        if (_rawRules.Contains(pattern))
        {
            var rules = _rawRules.ToList();
            rules.Remove(pattern);
            SetRules(rules);
        }
    }

    public void SetRules(IEnumerable<string> newRules)
    {
        _rawRules.Clear();
        _parsedRules.Clear();

        foreach (var rule in newRules)
        {
            if (string.IsNullOrWhiteSpace(rule)) continue;

            _rawRules.Add(rule);

            // Normalizar para DotNet.Glob
            var pattern = rule.Trim().Replace('\\', '/');
            if (string.IsNullOrEmpty(pattern)) continue;

            var anchored = pattern.StartsWith('/');
            if (anchored) pattern = pattern[1..];

            var isDirectory = pattern.EndsWith('/');
            var trimmed = isDirectory ? pattern.TrimEnd('/') : pattern;
            if (string.IsNullOrEmpty(trimmed)) continue;

            if (anchored)
            {
                // Anclada a la raíz: directorio => {dir} y {dir}/**
                AddGlob(trimmed);
                if (isDirectory) AddGlob(trimmed + "/**");
            }
            else if (isDirectory && !trimmed.Contains('/'))
            {
                // Directorio sin ruta (ej. "bin/"): aplicar en raíz y en cualquier subproyecto
                AddGlob("**/" + trimmed);
                AddGlob("**/" + trimmed + "/**");
            }
            else if (!trimmed.Contains('/'))
            {
                // Patrón simple sin slashes (ej. "*.min.js"): aplicar recursivamente
                AddGlob("**/" + trimmed);
            }
            else
            {
                // Ruta con '/' interno (ej. "docs/temp/")
                AddGlob(trimmed);
                if (isDirectory) AddGlob(trimmed + "/**");
            }
        }
    }

    private void AddGlob(string pattern)
    {
        try
        {
            _parsedRules.Add(Glob.Parse(pattern));
        }
        catch { /* Ignorar reglas malformadas */ }
    }

    public bool IsExcluded(string relativePath, bool isDirectory)
    {
        var normalizedPath = relativePath.Replace('\\', '/');
        
        foreach (var glob in _parsedRules)
        {
            if (glob.IsMatch(normalizedPath))
            {
                return true;
            }
        }
        return false;
    }

    public void SaveToFile(string path)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
        {
            Directory.CreateDirectory(directory);
        }
        File.WriteAllLines(path, _rawRules);
    }

    public void LoadFromFile(string path)
    {
        if (!File.Exists(path)) return;
        var rules = File.ReadAllLines(path);
        SetRules(rules);
    }
}
