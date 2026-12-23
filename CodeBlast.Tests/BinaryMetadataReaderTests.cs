using System.Globalization;
using System.Text;
using CodeBlast.Core.Services;

namespace CodeBlast.Tests;

public class BinaryMetadataReaderTests : IDisposable
{
    private readonly TempFolder _folder = new();

    private string Write(string name, byte[] bytes)
    {
        var path = Path.Combine(_folder.Path, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static byte[] Riff(string chunk, int payloadSize)
    {
        var bytes = new byte[12 + 8 + payloadSize];
        Encoding.ASCII.GetBytes("RIFF").CopyTo(bytes, 0);
        Encoding.ASCII.GetBytes("WEBP").CopyTo(bytes, 8);
        Encoding.ASCII.GetBytes(chunk).CopyTo(bytes, 12);
        return bytes;
    }

    [Fact]
    public void ReadPng_ReturnsExactDimensions()
    {
        var b = new byte[32];
        byte[] sig = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        sig.CopyTo(b, 0);
        Encoding.ASCII.GetBytes("IHDR").CopyTo(b, 12);
        WriteUInt32BE(b, 16, 320);
        WriteUInt32BE(b, 20, 200);

        var meta = BinaryMetadataReader.Read(Write("sample.png", b));
        Assert.Equal("image", meta.Category);
        Assert.Equal(320, meta.Width);
        Assert.Equal(200, meta.Height);
        Assert.Equal("320x200", meta.FormatDimensions());
    }

    [Fact]
    public void ReadGif_ReturnsExactDimensions()
    {
        var b = new byte[16];
        Encoding.ASCII.GetBytes("GIF89a").CopyTo(b, 0);
        b[6] = 120; b[7] = 0;
        b[8] = 80; b[9] = 0;

        var meta = BinaryMetadataReader.Read(Write("sample.gif", b));
        Assert.Equal("image", meta.Category);
        Assert.Equal(120, meta.Width);
        Assert.Equal(80, meta.Height);
    }

    [Fact]
    public void ReadBmp_ReturnsExactDimensions()
    {
        var b = new byte[30];
        b[0] = (byte)'B'; b[1] = (byte)'M';
        WriteInt32LE(b, 18, 64);
        WriteInt32LE(b, 22, 48);

        var meta = BinaryMetadataReader.Read(Write("sample.bmp", b));
        Assert.Equal("image", meta.Category);
        Assert.Equal(64, meta.Width);
        Assert.Equal(48, meta.Height);
    }

    [Fact]
    public void ReadJpeg_Sof0_ReturnsExactDimensions()
    {
        var b = new byte[24];
        b[0] = 0xFF; b[1] = 0xD8;
        b[2] = 0xFF; b[3] = 0xC0;
        WriteUInt16BE(b, 4, 17);
        b[6] = 8; // precision
        WriteUInt16BE(b, 7, 360); // height
        WriteUInt16BE(b, 9, 640); // width

        var meta = BinaryMetadataReader.Read(Write("sample.jpg", b));
        Assert.Equal("image", meta.Category);
        Assert.Equal(640, meta.Width);
        Assert.Equal(360, meta.Height);
    }

    [Fact]
    public void ReadIco_ZeroDimensionMeans256()
    {
        var b = new byte[22];
        b[2] = 0x01; // type = icon
        b[4] = 0x01; // 1 entry
        // bytes[6] = 0 (width), bytes[7] = 0 (height) => 256x256

        var meta = BinaryMetadataReader.Read(Write("sample.ico", b));
        Assert.Equal("image", meta.Category);
        Assert.Equal(256, meta.Width);
        Assert.Equal(256, meta.Height);
    }

    [Fact]
    public void ReadWebP_VP8X_ReturnsExactDimensions()
    {
        var b = Riff("VP8X", 10);
        b[24] = 0xFF; b[25] = 0x04; b[26] = 0x00; // 1279 + 1 = 1280
        b[27] = 0xCF; b[28] = 0x02; b[29] = 0x00; // 719 + 1 = 720

        var meta = BinaryMetadataReader.Read(Write("vp8x.webp", b));
        Assert.Equal("image", meta.Category);
        Assert.Equal(1280, meta.Width);
        Assert.Equal(720, meta.Height);
    }

    [Fact]
    public void ReadWebP_VP8L_ReturnsExactDimensions()
    {
        var b = Riff("VP8L", 10);
        b[20] = 0x2F;
        uint bits = (uint)(799 | (599 << 14));
        WriteUInt32LE(b, 21, bits);

        var meta = BinaryMetadataReader.Read(Write("vp8l.webp", b));
        Assert.Equal("image", meta.Category);
        Assert.Equal(800, meta.Width);
        Assert.Equal(600, meta.Height);
    }

    [Fact]
    public void ReadWebP_VP8Lossy_ReturnsExactDimensions()
    {
        var b = Riff("VP8 ", 10);
        b[23] = 0x9D; b[24] = 0x01; b[25] = 0x2A;
        WriteUInt16LE(b, 26, 400);
        WriteUInt16LE(b, 28, 300);

        var meta = BinaryMetadataReader.Read(Write("vp8.webp", b));
        Assert.Equal("image", meta.Category);
        Assert.Equal(400, meta.Width);
        Assert.Equal(300, meta.Height);
    }

    [Fact]
    public void ReadSvg_WithWidthHeight_AndWithViewBoxOnly()
    {
        var explicitSvg = _folder.CreateFile("explicit.svg",
            "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"100px\" height=\"60.4\"></svg>");
        var meta1 = BinaryMetadataReader.Read(explicitSvg);
        Assert.Equal("image", meta1.Category);
        Assert.Equal(100, meta1.Width);
        Assert.Equal(60, meta1.Height);

        var viewBoxSvg = _folder.CreateFile("viewbox.svg",
            "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"10 20 300 150\"></svg>");
        var meta2 = BinaryMetadataReader.Read(viewBoxSvg);
        Assert.Equal(300, meta2.Width);
        Assert.Equal(150, meta2.Height);
    }

    [Fact]
    public void ReadAudio_HasCategoryAndSize_NoDimensions()
    {
        var meta = BinaryMetadataReader.Read(Write("track.mp3", new byte[2048]));
        Assert.Equal("audio", meta.Category);
        Assert.Equal(2048, meta.SizeBytes);
        Assert.Equal("2.0 KB", meta.FormatSize());
        Assert.Null(meta.Width);
        Assert.Null(meta.Height);
    }

    [Fact]
    public void ReadTruncatedPng_DoesNotThrow_AndReturnsCategoryAndSize()
    {
        var meta = BinaryMetadataReader.Read(Write("broken.png", new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D }));
        Assert.Equal("image", meta.Category);
        Assert.Equal(12, meta.SizeBytes);
        Assert.Null(meta.Width);
        Assert.Null(meta.Height);
    }

    [Fact]
    public void FormatSize_And_ToSummaryText_UseInvariantCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("es-ES");
            var meta = new BinaryMetadata(18842, "image", 1280, 720);
            Assert.Equal("18.4 KB", meta.FormatSize());
            Assert.Equal("1280x720", meta.FormatDimensions());
            Assert.Equal("Binary (image) · 18.4 KB · 1280x720", meta.ToSummaryText());
            Assert.Equal("512 B", new BinaryMetadata(512, "binary").FormatSize());
            Assert.Equal("2.1 MB", new BinaryMetadata(2_200_000, "video").FormatSize());
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static void WriteUInt16BE(byte[] b, int o, int v)
    {
        b[o] = (byte)(v >> 8); b[o + 1] = (byte)v;
    }

    private static void WriteUInt16LE(byte[] b, int o, int v)
    {
        b[o] = (byte)v; b[o + 1] = (byte)(v >> 8);
    }

    private static void WriteUInt32BE(byte[] b, int o, uint v)
    {
        b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16);
        b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v;
    }

    private static void WriteUInt32LE(byte[] b, int o, uint v)
    {
        b[o] = (byte)v; b[o + 1] = (byte)(v >> 8);
        b[o + 2] = (byte)(v >> 16); b[o + 3] = (byte)(v >> 24);
    }

    private static void WriteInt32LE(byte[] b, int o, int v)
        => WriteUInt32LE(b, o, unchecked((uint)v));

    public void Dispose() => _folder.Dispose();
}
