using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CodeBlast.Core.Services;

namespace CodeBlast.Tests;

public class TokenCacheTests : IDisposable
{
    private readonly TempFolder _folder = new();

    [Fact]
    public void TryGet_ReturnsNullBeforeSet_AndExactValueAfterSet()
    {
        var file = _folder.CreateFile("sample.cs", "public class Sample {}");
        var cache = new TokenCache();
        cache.Initialize(_folder.Path);

        Assert.Null(cache.TryGet(file));

        cache.Set(file, 42);
        Assert.Equal(42, cache.TryGet(file));
    }

    [Fact]
    public void TryGet_InvalidatesWhenFileSizeChanges()
    {
        var file = _folder.CreateFile("sample.cs", "abc");
        var cache = new TokenCache();
        cache.Initialize(_folder.Path);
        cache.Set(file, 3);
        Assert.Equal(3, cache.TryGet(file));

        File.WriteAllText(file, "abcdefghij");
        Assert.Null(cache.TryGet(file));
    }

    [Fact]
    public void Initialize_ClearsEntriesFromAnotherProject()
    {
        using var otherProject = new TempFolder();
        var file = otherProject.CreateFile("sample.cs", "content");

        var cache = new TokenCache();
        cache.Initialize(otherProject.Path);
        cache.Set(file, 7);
        Assert.Equal(7, cache.TryGet(file));

        cache.Initialize(_folder.Path);
        Assert.Null(cache.TryGet(file));
    }

    [Fact]
    public async Task SaveAsync_LoadAsync_PersistsAndRecoversEntries()
    {
        var file = _folder.CreateFile("sample.cs", "content to count");
        var cache = new TokenCache();
        cache.Initialize(_folder.Path);
        cache.Set(file, 123);
        await cache.SaveAsync();

        Assert.True(File.Exists(Path.Combine(_folder.Path, ".codeblast-cache.json")));

        var reloaded = new TokenCache();
        reloaded.Initialize(_folder.Path);
        Assert.Null(reloaded.TryGet(file));

        await reloaded.LoadAsync();
        Assert.Equal(123, reloaded.TryGet(file));
    }

    [Fact]
    public void Concurrent_Set_TryGet_And_SaveAsync_DoesNotThrow()
    {
        var files = Enumerable.Range(0, 16)
            .Select(i => _folder.CreateFile($"file{i}.cs", $"content {i}"))
            .ToArray();

        var cache = new TokenCache();
        cache.Initialize(_folder.Path);
        var exceptions = new ConcurrentBag<Exception>();

        Parallel.For(0, 200, i =>
        {
            try
            {
                var file = files[i % files.Length];
                cache.Set(file, i);
                cache.TryGet(file);
                if (i % 10 == 0)
                    cache.SaveAsync().GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                exceptions.Add(ex);
            }
        });

        Assert.Empty(exceptions);
    }

    public void Dispose() => _folder.Dispose();
}
