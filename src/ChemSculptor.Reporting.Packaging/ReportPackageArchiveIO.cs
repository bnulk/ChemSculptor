using System.IO.Compression;
using System.Text;

namespace ChemSculptor.Reporting.Packaging;

internal static class ReportPackageChecksumFile
{
    public const string FileName = "checksums.sha256";

    public static async Task WriteAsync(
        string path,
        IEnumerable<ReportPackageFile> files,
        CancellationToken cancellationToken)
    {
        List<string> lines = files
            .Where(file => !string.Equals(
                file.Path,
                FileName,
                StringComparison.OrdinalIgnoreCase))
            .OrderBy(file => file.Path, StringComparer.Ordinal)
            .Select(file => file.Sha256 + "  " + file.Path)
            .ToList();

        StringBuilder builder = new StringBuilder();
        foreach (string line in lines)
        {
            builder.Append(line);
            builder.Append('\n');
        }

        await File.WriteAllTextAsync(
            path,
            builder.ToString(),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            cancellationToken);
    }
}

internal static class ReportPackageZipBuilder
{
    public static async Task<int> CreateAsync(
        string packageDirectory,
        string zipPath,
        DateTimeOffset timestamp,
        CancellationToken cancellationToken)
    {
        List<string> files = Directory
            .EnumerateFiles(
                packageDirectory,
                "*",
                SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(packageDirectory, path)
                .Replace(
                    Path.DirectorySeparatorChar,
                    '/'))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToList();

        await using FileStream stream = new FileStream(
            zipPath,
            FileMode.CreateNew,
            FileAccess.ReadWrite,
            FileShare.None,
            bufferSize: 81920,
            useAsync: true);
        using ZipArchive archive = new ZipArchive(
            stream,
            ZipArchiveMode.Create,
            leaveOpen: true,
            entryNameEncoding: Encoding.UTF8);

        foreach (string relativePath in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string fullPath = Path.Combine(
                packageDirectory,
                relativePath.Replace('/', Path.DirectorySeparatorChar));
            ZipArchiveEntry entry = archive.CreateEntry(
                relativePath,
                CompressionLevel.Optimal);
            entry.LastWriteTime = timestamp;

            await using FileStream input = new FileStream(
                fullPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 81920,
                useAsync: true);
            await using Stream output = entry.Open();
            await input.CopyToAsync(output, cancellationToken);
        }

        return files.Count;
    }
}