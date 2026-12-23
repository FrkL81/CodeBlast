using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CodeBlast.Core.Services;

public class TokenCache
{
    private string _cachePath = string.Empty;
    private readonly ConcurrentDictionary<string, CacheEntry> _entries = new();
    private readonly SemaphoreSlim _diskLock = new(1, 1);

    public record CacheEntry(long SizeBytes, DateTime LastWrite, int TokenCount);

    public void Initialize(string projectPath)
    {
        _diskLock.Wait();
        try
        {
            _cachePath = Path.Combine(projectPath, ".codeblast-cache.json");
            _entries.Clear(); // Limpiar memoria residual de proyectos anteriores
        }
        finally
        {
            _diskLock.Release();
        }
    }

    public int? TryGet(string fullPath)
    {
        if (string.IsNullOrEmpty(_cachePath)) return null;

        var info = new FileInfo(fullPath);
        if (!info.Exists) return null;

        if (_entries.TryGetValue(fullPath, out var entry)
            && entry.SizeBytes == info.Length
            && Math.Abs((entry.LastWrite - info.LastWriteTimeUtc).TotalSeconds) < 1)
        {
            return entry.TokenCount;
        }
        return null;
    }

    public void Set(string fullPath, int tokenCount)
    {
        if (string.IsNullOrEmpty(_cachePath)) return;

        var info = new FileInfo(fullPath);
        if (!info.Exists) return;

        _entries[fullPath] = new CacheEntry(info.Length, info.LastWriteTimeUtc, tokenCount);
    }

    public async Task SaveAsync()
    {
        if (string.IsNullOrEmpty(_cachePath)) return;

        await _diskLock.WaitAsync();
        try
        {
            var options = new JsonSerializerOptions { WriteIndented = true };
            var snapshot = new Dictionary<string, CacheEntry>(_entries);
            var json = JsonSerializer.Serialize(snapshot, options);
            await File.WriteAllTextAsync(_cachePath, json);
        }
        catch { /* Ignorar errores de guardado */ }
        finally
        {
            _diskLock.Release();
        }
    }

    public async Task LoadAsync()
    {
        if (string.IsNullOrEmpty(_cachePath)) return;

        await _diskLock.WaitAsync();
        try
        {
            if (!File.Exists(_cachePath))
            {
                _entries.Clear(); // Si no hay caché previo, asegurar inicio limpio
                return;
            }

            var json = await File.ReadAllTextAsync(_cachePath);
            var loaded = JsonSerializer.Deserialize<Dictionary<string, CacheEntry>>(json);
            _entries.Clear();
            if (loaded != null)
            {
                foreach (var pair in loaded)
                {
                    _entries[pair.Key] = pair.Value;
                }
            }
        }
        catch
        {
            _entries.Clear();
        }
        finally
        {
            _diskLock.Release();
        }
    }
}
