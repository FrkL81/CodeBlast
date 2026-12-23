using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

// App C# basada en archivo (.NET 10+): dotnet run build_CodeBlast.cs
// Genera las dos variantes de Release en artifacts/release/ usando solo BCL.
const string AppProject = "CodeBlast.App/CodeBlast.App.csproj";
const string TestProject = "CodeBlast.Tests/CodeBlast.Tests.csproj";
const string ReleaseDir = "artifacts/release";

const string StandalonePublishArgs =
    "publish CodeBlast.App/CodeBlast.App.csproj -c Release -r win-x64 --self-contained true " +
    "-p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true " +
    "-p:EnableCompressionInSingleFile=true -p:PublishReadyToRun=false " +
    "-p:DebugType=none -p:DebugSymbols=false -o artifacts/release/staging-standalone";

// NOTA: EnableCompressionInSingleFile=true solo es válido con --self-contained true
// (NETSDK1176), por lo que se omite en la variante framework-dependent.
const string PortablePublishArgs =
    "publish CodeBlast.App/CodeBlast.App.csproj -c Release -r win-x64 --self-contained false " +
    "-p:PublishSingleFile=true " +
    "-p:DebugType=none -p:DebugSymbols=false -o artifacts/release/staging-portable";

var root = Directory.GetCurrentDirectory();
var exeHashes = new System.Collections.Generic.List<(string Name, string FileName, long Size, string Sha256)>();
var zipSummaries = new System.Collections.Generic.List<(string Name, string FileName, long Size, string Sha256)>();

try
{
    var version = ReadVersion(Path.Combine(root, AppProject));
    Console.WriteLine($"== CodeBlast v{version} — Preparación de Release ==");

    var releaseDir = Path.Combine(root, ReleaseDir);
    if (Directory.Exists(releaseDir))
        Directory.Delete(releaseDir, recursive: true);
    Directory.CreateDirectory(releaseDir);

    var standaloneStaging = Path.Combine(releaseDir, "staging-standalone");
    var portableStaging = Path.Combine(releaseDir, "staging-portable");

    try
    {
        Console.WriteLine();
        Console.WriteLine("[1/4] Ejecutando pruebas (Release)...");
        Run("dotnet", $"test {TestProject} -c Release", root);

        var variants = new (string Name, string Staging, string PublishArgs, string ZipFileName)[]
        {
            ("standalone", standaloneStaging, StandalonePublishArgs, $"CodeBlast-v{version}-win-x64-standalone.zip"),
            ("framework-dependent", portableStaging, PortablePublishArgs, $"CodeBlast-v{version}-win-x64-framework-dependent.zip"),
        };

        foreach (var variant in variants)
        {
            Console.WriteLine();
            Console.WriteLine($"[2/4] Publicando variante '{variant.Name}'...");
            Run("dotnet", variant.PublishArgs, root);

            var exePath = Directory.Exists(variant.Staging)
                ? Directory.EnumerateFiles(variant.Staging, "*.exe").OrderBy(p => p, StringComparer.Ordinal).FirstOrDefault()
                : null;
            if (exePath == null)
                throw new FileNotFoundException($"No se encontró ningún .exe en {variant.Staging}");
            Console.WriteLine($"      Ejecutable: {Path.GetFileName(exePath)} -> CodeBlast.exe");

            var exeHash = ComputeSha256(exePath);
            exeHashes.Add((variant.Name, "CodeBlast.exe", new FileInfo(exePath).Length, exeHash));

            Console.WriteLine($"      Empaquetando {variant.ZipFileName}...");
            var zipPath = Path.Combine(releaseDir, variant.ZipFileName);
            CreateReleaseZip(zipPath, exePath, Path.Combine(root, "LICENSE"), Path.Combine(root, "README.md"));

            var zipHash = ComputeSha256(zipPath);
            zipSummaries.Add((variant.Name, variant.ZipFileName, new FileInfo(zipPath).Length, zipHash));
        }

        Console.WriteLine();
        Console.WriteLine("[3/4] Generando SHA256SUMS.txt...");
        var sums = new StringBuilder();
        foreach (var zip in zipSummaries)
            sums.Append(zip.Sha256).Append("  ").Append(zip.FileName).Append('\n');
        File.WriteAllText(Path.Combine(releaseDir, "SHA256SUMS.txt"), sums.ToString(),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }
    finally
    {
        // [4/4] Limpiar staging-* para dejar solo los 3 archivos de Release.
        foreach (var staging in new[] { standaloneStaging, portableStaging })
            if (Directory.Exists(staging))
                Directory.Delete(staging, recursive: true);
    }

    Console.WriteLine();
    Console.WriteLine("== Resumen final ==");
    foreach (var exe in exeHashes)
        Console.WriteLine($"  [EXE] {exe.Name,-20} {exe.FileName,-16} {Mb(exe.Size),8:F2} MB  SHA256: {exe.Sha256}");
    foreach (var zip in zipSummaries)
        Console.WriteLine($"  [ZIP] {zip.Name,-20} {zip.FileName,-48} {Mb(zip.Size),8:F2} MB  SHA256: {zip.Sha256}");
    Console.WriteLine();
    Console.WriteLine("Contenido de artifacts/release/SHA256SUMS.txt:");
    Console.Write(File.ReadAllText(Path.Combine(releaseDir, "SHA256SUMS.txt"), Encoding.UTF8));
    Console.WriteLine("OK: artifacts/release/ contiene únicamente los 2 .zip y SHA256SUMS.txt");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"ERROR: {ex.Message}");
    return 1;
}

static string ReadVersion(string projectPath)
{
    if (!File.Exists(projectPath))
        throw new FileNotFoundException($"No se encontró {projectPath}");

    var doc = XDocument.Load(projectPath);
    var version = doc.Descendants("Version").FirstOrDefault()?.Value.Trim();
    if (string.IsNullOrWhiteSpace(version))
        throw new InvalidOperationException($"No se encontró <Version> en {projectPath}");
    return version;
}

static void Run(string fileName, string arguments, string workingDirectory)
{
    Console.WriteLine($"> {fileName} {arguments}");
    var psi = new ProcessStartInfo
    {
        FileName = fileName,
        Arguments = arguments,
        WorkingDirectory = workingDirectory,
        UseShellExecute = false,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        StandardOutputEncoding = Encoding.UTF8,
        StandardErrorEncoding = Encoding.UTF8
    };

    using var process = Process.Start(psi)
        ?? throw new InvalidOperationException($"No se pudo iniciar '{fileName}'.");
    var stdout = process.StandardOutput.ReadToEndAsync();
    var stderr = process.StandardError.ReadToEndAsync();
    process.WaitForExitAsync().GetAwaiter().GetResult();

    var outText = stdout.GetAwaiter().GetResult();
    var errText = stderr.GetAwaiter().GetResult();
    if (!string.IsNullOrWhiteSpace(outText)) Console.Write(outText);
    if (!string.IsNullOrWhiteSpace(errText)) Console.Error.Write(errText);

    if (process.ExitCode != 0)
        throw new InvalidOperationException($"'{fileName} {arguments}' terminó con código {process.ExitCode}.");
}

static void CreateReleaseZip(string zipPath, string exePath, string licensePath, string readmePath)
{
    if (File.Exists(zipPath)) File.Delete(zipPath);

    using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
    {
        archive.CreateEntryFromFile(exePath, "CodeBlast.exe", CompressionLevel.SmallestSize);
        archive.CreateEntryFromFile(licensePath, "LICENSE", CompressionLevel.SmallestSize);
        archive.CreateEntryFromFile(readmePath, "README.md", CompressionLevel.SmallestSize);
    }

    // Verificación: exactamente los 3 archivos esperados y cero .pdb / basura.
    using var verify = ZipFile.OpenRead(zipPath);
    var names = verify.Entries.Select(e => e.FullName).OrderBy(n => n, StringComparer.Ordinal).ToArray();
    var expected = new[] { "CodeBlast.exe", "LICENSE", "README.md" };
    if (!names.SequenceEqual(expected, StringComparer.Ordinal))
        throw new InvalidOperationException($"Entradas inesperadas en {zipPath}: {string.Join(", ", names)}");
    if (names.Any(n => n.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase)))
        throw new InvalidOperationException($"Se detectaron archivos .pdb en {zipPath}");
}

static string ComputeSha256(string path)
{
    using var stream = File.OpenRead(path);
    using var sha = SHA256.Create();
    return Convert.ToHexString(sha.ComputeHash(stream)).ToLowerInvariant();
}

static double Mb(long bytes) => bytes / (1024.0 * 1024.0);
