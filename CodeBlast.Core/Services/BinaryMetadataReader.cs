using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;

namespace CodeBlast.Core.Services;

/// <summary>Metadatos ligeros de un archivo binario, leídos sin dependencias externas.</summary>
public sealed record BinaryMetadata(
    long SizeBytes,
    string Category,
    int? Width = null,
    int? Height = null,
    string? FileVersion = null)
{
    public string FormatSize()
    {
        if (SizeBytes < 1024)
            return $"{SizeBytes.ToString(CultureInfo.InvariantCulture)} B";
        if (SizeBytes < 1024L * 1024)
            return $"{(SizeBytes / 1024.0).ToString("0.0", CultureInfo.InvariantCulture)} KB";
        if (SizeBytes < 1024L * 1024 * 1024)
            return $"{(SizeBytes / (1024.0 * 1024)).ToString("0.0", CultureInfo.InvariantCulture)} MB";
        return $"{(SizeBytes / (1024.0 * 1024 * 1024)).ToString("0.0", CultureInfo.InvariantCulture)} GB";
    }

    public string? FormatDimensions()
        => Width.HasValue && Height.HasValue
            ? $"{Width.Value.ToString(CultureInfo.InvariantCulture)}x{Height.Value.ToString(CultureInfo.InvariantCulture)}"
            : null;

    public string ToSummaryText()
    {
        var parts = new List<string> { $"Binary ({Category})", FormatSize() };
        var dimensions = FormatDimensions();
        if (!string.IsNullOrEmpty(dimensions)) parts.Add(dimensions);
        if (!string.IsNullOrWhiteSpace(FileVersion)) parts.Add(FileVersion!);
        return string.Join(" · ", parts);
    }
}

public static class BinaryMetadataReader
{
    private const int MaxHeaderBytes = 65536;

    private static readonly Dictionary<string, string> Categories = new(StringComparer.OrdinalIgnoreCase)
    {
        // image
        [".png"] = "image", [".jpg"] = "image", [".jpeg"] = "image", [".gif"] = "image",
        [".bmp"] = "image", [".ico"] = "image", [".webp"] = "image", [".svg"] = "image",
        // audio
        [".mp3"] = "audio", [".wav"] = "audio", [".flac"] = "audio", [".ogg"] = "audio",
        [".aac"] = "audio", [".m4a"] = "audio",
        // video
        [".mp4"] = "video", [".avi"] = "video", [".mov"] = "video", [".wmv"] = "video",
        [".flv"] = "video", [".mkv"] = "video", [".webm"] = "video",
        // executable
        [".exe"] = "executable", [".dll"] = "executable", [".sys"] = "executable",
        [".drv"] = "executable", [".so"] = "executable", [".lib"] = "executable", [".a"] = "executable",
        // archive
        [".zip"] = "archive", [".rar"] = "archive", [".7z"] = "archive", [".tar"] = "archive",
        [".gz"] = "archive", [".bz2"] = "archive", [".xz"] = "archive",
        // document
        [".pdf"] = "document", [".doc"] = "document", [".xls"] = "document",
        [".xlsx"] = "document", [".ppt"] = "document", [".pptx"] = "document",
        // font
        [".woff"] = "font", [".woff2"] = "font", [".ttf"] = "font", [".eot"] = "font", [".otf"] = "font",
        // database
        [".db"] = "database", [".sqlite"] = "database", [".sqlite3"] = "database",
        [".mdb"] = "database", [".accdb"] = "database"
    };

    public static string GetCategory(string path)
    {
        var extension = Path.GetExtension(path);
        return extension != null && Categories.TryGetValue(extension, out var category)
            ? category
            : "binary";
    }

    public static BinaryMetadata Read(string fullPath)
    {
        var category = GetCategory(fullPath);
        long size;
        try
        {
            var info = new FileInfo(fullPath);
            if (!info.Exists) return new BinaryMetadata(0, category);
            size = info.Length;
        }
        catch { return new BinaryMetadata(0, category); }

        int? width = null;
        int? height = null;
        try
        {
            var bytes = ReadHeader(fullPath);
            var ext = Path.GetExtension(fullPath).ToLowerInvariant();
            switch (ext)
            {
                case ".png": (width, height) = ReadPng(bytes); break;
                case ".gif": (width, height) = ReadGif(bytes); break;
                case ".bmp": (width, height) = ReadBmp(bytes); break;
                case ".jpg":
                case ".jpeg": (width, height) = ReadJpeg(bytes); break;
                case ".ico": (width, height) = ReadIco(bytes); break;
                case ".webp": (width, height) = ReadWebP(bytes); break;
                case ".svg": (width, height) = ReadSvg(fullPath); break;
            }
        }
        catch { /* Lectura tolerante: nunca lanzar excepciones */ }

        string? version = null;
        if (category == "executable")
        {
            try
            {
                var info = FileVersionInfo.GetVersionInfo(fullPath);
                version = !string.IsNullOrWhiteSpace(info.ProductVersion)
                    ? info.ProductVersion
                    : info.FileVersion;
                if (string.IsNullOrWhiteSpace(version)) version = null;
            }
            catch { }
        }

        return new BinaryMetadata(size, category, width, height, version);
    }

    private static byte[] ReadHeader(string fullPath)
    {
        using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var length = (int)Math.Min(MaxHeaderBytes, stream.Length);
        var buffer = new byte[length];
        int read = 0;
        while (read < length)
        {
            int n = stream.Read(buffer, read, length - read);
            if (n <= 0) break;
            read += n;
        }
        return buffer;
    }

    private static (int?, int?) ReadPng(byte[] b)
    {
        if (b.Length < 24) return (null, null);
        if (b[0] != 0x89 || b[1] != 0x50 || b[2] != 0x4E || b[3] != 0x47 ||
            b[4] != 0x0D || b[5] != 0x0A || b[6] != 0x1A || b[7] != 0x0A) return (null, null);
        if (b[12] != 'I' || b[13] != 'H' || b[14] != 'D' || b[15] != 'R') return (null, null);

        return (ToPositiveInt(ReadUInt32BE(b, 16)), ToPositiveInt(ReadUInt32BE(b, 20)));
    }

    private static (int?, int?) ReadGif(byte[] b)
    {
        if (b.Length < 10) return (null, null);
        var sig = System.Text.Encoding.ASCII.GetString(b, 0, 6);
        if (sig != "GIF87a" && sig != "GIF89a") return (null, null);
        int w = ReadUInt16LE(b, 6);
        int h = ReadUInt16LE(b, 8);
        return (w > 0 ? w : null, h > 0 ? h : null);
    }

    private static (int?, int?) ReadBmp(byte[] b)
    {
        if (b.Length < 26 || b[0] != 'B' || b[1] != 'M') return (null, null);
        int width = ReadInt32LE(b, 18);
        int height = Math.Abs(ReadInt32LE(b, 22));
        return (width > 0 ? width : null, height > 0 ? height : null);
    }

    private static (int?, int?) ReadJpeg(byte[] b)
    {
        if (b.Length < 4 || b[0] != 0xFF || b[1] != 0xD8) return (null, null);

        int i = 2;
        while (i + 1 < b.Length)
        {
            if (b[i] != 0xFF) { i++; continue; }
            while (i < b.Length && b[i] == 0xFF) i++;
            if (i >= b.Length) break;

            byte marker = b[i++];
            if (marker == 0xD9 || marker == 0xDA) break; // EOI / SOS
            if (marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7)) continue; // Standalone

            if (i + 1 >= b.Length) break;
            int segmentLength = ReadUInt16BE(b, i);
            if (segmentLength < 2 || i + segmentLength > b.Length) break;

            bool isSof = marker is 0xC0 or 0xC1 or 0xC2 or 0xC3 or 0xC5 or 0xC6 or 0xC7
                or 0xC9 or 0xCA or 0xCB or 0xCD or 0xCE or 0xCF;
            if (isSof && i + 7 <= b.Length)
            {
                int height = ReadUInt16BE(b, i + 3);
                int width = ReadUInt16BE(b, i + 5);
                return (width > 0 ? width : null, height > 0 ? height : null);
            }

            i += segmentLength;
        }
        return (null, null);
    }

    private static (int?, int?) ReadIco(byte[] b)
    {
        if (b.Length < 22 || b[0] != 0x00 || b[1] != 0x00 || b[2] != 0x01 || b[3] != 0x00) return (null, null);
        int count = ReadUInt16LE(b, 4);
        if (count < 1) return (null, null);

        int maxWidth = 0;
        int maxHeight = 0;
        for (int i = 0; i < count; i++)
        {
            int offset = 6 + i * 16;
            if (offset + 2 > b.Length) break;
            int w = b[offset] == 0 ? 256 : b[offset];
            int h = b[offset + 1] == 0 ? 256 : b[offset + 1];
            if (w > maxWidth) maxWidth = w;
            if (h > maxHeight) maxHeight = h;
        }
        return (maxWidth > 0 ? maxWidth : null, maxHeight > 0 ? maxHeight : null);
    }

    private static (int?, int?) ReadWebP(byte[] b)
    {
        if (b.Length < 30) return (null, null);
        if (b[0] != 'R' || b[1] != 'I' || b[2] != 'F' || b[3] != 'F' ||
            b[8] != 'W' || b[9] != 'E' || b[10] != 'B' || b[11] != 'P') return (null, null);

        var chunk = System.Text.Encoding.ASCII.GetString(b, 12, 4);
        switch (chunk)
        {
            case "VP8X":
            {
                int w = b[24] | (b[25] << 8) | (b[26] << 16);
                int h = b[27] | (b[28] << 8) | (b[29] << 16);
                return (w + 1, h + 1);
            }
            case "VP8L":
            {
                if (b[20] != 0x2F) return (null, null);
                uint bits = ReadUInt32LE(b, 21);
                return ((int)(bits & 0x3FFF) + 1, (int)((bits >> 14) & 0x3FFF) + 1);
            }
            case "VP8 ":
            {
                if (b[23] != 0x9D || b[24] != 0x01 || b[25] != 0x2A) return (null, null);
                int w = ReadUInt16LE(b, 26) & 0x3FFF;
                int h = ReadUInt16LE(b, 28) & 0x3FFF;
                return (w > 0 ? w : null, h > 0 ? h : null);
            }
            default:
                return (null, null);
        }
    }

    private static (int?, int?) ReadSvg(string fullPath)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true
        };
        using var reader = XmlReader.Create(fullPath, settings);
        var rootType = reader.MoveToContent();
        if (rootType != XmlNodeType.Element ||
            !reader.LocalName.Equals("svg", StringComparison.OrdinalIgnoreCase))
        {
            return (null, null);
        }

        var widthAttr = reader.GetAttribute("width");
        var heightAttr = reader.GetAttribute("height");
        int? width = ParseSvgLength(widthAttr);
        int? height = ParseSvgLength(heightAttr);

        if (width.HasValue && height.HasValue) return (width, height);

        var viewBox = reader.GetAttribute("viewBox");
        if (!string.IsNullOrWhiteSpace(viewBox))
        {
            var parts = viewBox.Split(new[] { ' ', ',', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 4)
            {
                if (double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var vbw) && vbw > 0)
                    width ??= (int)Math.Round(vbw);
                if (double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var vbh) && vbh > 0)
                    height ??= (int)Math.Round(vbh);
            }
        }
        return (width, height);
    }

    private static int? ParseSvgLength(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = value.Trim();
        if (text.EndsWith("px", StringComparison.OrdinalIgnoreCase))
            text = text[..^2].Trim();
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && number > 0)
            return (int)Math.Round(number);
        return null;
    }

    private static int? ToPositiveInt(uint value)
        => value > 0 && value <= int.MaxValue ? (int)value : null;

    private static uint ReadUInt32BE(byte[] b, int o)
        => ((uint)b[o] << 24) | ((uint)b[o + 1] << 16) | ((uint)b[o + 2] << 8) | b[o + 3];

    private static int ReadUInt16BE(byte[] b, int o)
        => (b[o] << 8) | b[o + 1];

    private static int ReadUInt16LE(byte[] b, int o)
        => b[o] | (b[o + 1] << 8);

    private static uint ReadUInt32LE(byte[] b, int o)
        => (uint)b[o] | ((uint)b[o + 1] << 8) | ((uint)b[o + 2] << 16) | ((uint)b[o + 3] << 24);

    private static int ReadInt32LE(byte[] b, int o)
        => unchecked((int)ReadUInt32LE(b, o));
}
