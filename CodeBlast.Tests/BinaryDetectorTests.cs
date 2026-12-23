using System.IO;
using CodeBlast.Core.Services;

namespace CodeBlast.Tests;

public class BinaryDetectorTests : IDisposable
{
    private readonly TempFolder _folder = new();

    [Theory]
    [InlineData(".webp")]
    [InlineData(".exe")]
    [InlineData(".dll")]
    [InlineData(".png")]
    public void IsBinaryByExtension_TrueForBinaryFiles(string extension)
    {
        Assert.True(BinaryDetector.IsBinaryByExtension("assets/image" + extension));
    }

    [Theory]
    [InlineData(".svg")]
    [InlineData(".cs")]
    [InlineData(".md")]
    [InlineData(".json")]
    public void IsBinaryByExtension_FalseForTextFiles(string extension)
    {
        Assert.False(BinaryDetector.IsBinaryByExtension("assets/document" + extension));
    }

    [Fact]
    public void IsBinary_ExtensionlessWithNullBytes_ReturnsTrue()
    {
        var file = Path.Combine(_folder.Path, "blob");
        File.WriteAllBytes(file, new byte[] { 0x48, 0x65, 0x00, 0x6C, 0x6C, 0x6F });

        Assert.True(BinaryDetector.IsBinary(file));
    }

    [Fact]
    public void IsBinary_ExtensionlessText_ReturnsFalse()
    {
        var file = _folder.CreateFile("README", "Plain text without extension");

        Assert.False(BinaryDetector.IsBinary(file));
    }

    public void Dispose() => _folder.Dispose();
}
