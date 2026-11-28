using System.Text;

namespace ChemSculptor.Reporting.Packaging;

/// <summary>从已组装包根目录安全读取清单、单文件和 ZIP。</summary>
public sealed class ReportPackageAccessor
{
    /// <summary>读取包清单。</summary>
    public async Task<ReportPackageManifest?> ReadManifestAsync(
        string packageDirectory,
        CancellationToken cancellationToken = default)
    {
        string path = Path.Combine(packageDirectory, "manifest.json");
        if (!File.Exists(path))
        {
            return null;
        }

        string json = await File.ReadAllTextAsync(
            path,
            cancellationToken);
        return ReportContractSerializer.Deserialize<ReportPackageManifest>(
            json);
    }

    /// <summary>打开包内一个普通文件。</summary>
    public async Task<ReportPackageFileContent?> OpenFileAsync(
        string packageDirectory,
        string relativePath,
        CancellationToken cancellationToken = default)
    {
        if (!ReportPackagePathPolicy.TryValidateRelativePath(
                relativePath,
                out string normalized,
                out _))
        {
            return null;
        }

        ReportPackageManifest? manifest =
            await ReadManifestAsync(packageDirectory, cancellationToken);
        if (manifest == null)
        {
            return null;
        }

        ReportPackageFile? manifestFile = manifest.Files
            .FirstOrDefault(file => string.Equals(
                file.Path,
                normalized,
                StringComparison.OrdinalIgnoreCase));
        bool isGeneratedFile = string.Equals(
                normalized,
                "manifest.json",
                StringComparison.OrdinalIgnoreCase)
            || string.Equals(
                normalized,
                ReportPackageChecksumFile.FileName,
                StringComparison.OrdinalIgnoreCase);

        if (manifestFile == null && !isGeneratedFile)
        {
            return null;
        }

        if (!ReportPackagePathPolicy.TryResolveWithinRoot(
                packageDirectory,
                Path.Combine(
                    packageDirectory,
                    normalized.Replace('/', Path.DirectorySeparatorChar)),
                out string fullPath,
                out _))
        {
            return null;
        }

        if (!File.Exists(fullPath))
        {
            return null;
        }

        FileStream stream = new FileStream(
            fullPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            useAsync: true);
        return new ReportPackageFileContent
        {
            Content = stream,
            Length = stream.Length,
            MediaType = manifestFile?.MediaType
                ?? (normalized.EndsWith(
                        ".json",
                        StringComparison.OrdinalIgnoreCase)
                    ? "application/json"
                    : "text/plain; charset=utf-8"),
            DownloadFileName = Path.GetFileName(normalized)
        };
    }

    /// <summary>打开正式 ZIP。</summary>
    public ReportPackageFileContent? OpenZip(string zipPath)
    {
        if (string.IsNullOrWhiteSpace(zipPath)
            || !File.Exists(zipPath))
        {
            return null;
        }

        FileStream stream = new FileStream(
            zipPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            useAsync: true);
        return new ReportPackageFileContent
        {
            Content = stream,
            Length = stream.Length,
            MediaType = "application/zip",
            DownloadFileName = Path.GetFileName(zipPath)
        };
    }

    /// <summary>读取清单 JSON 文本。</summary>
    public async Task<string?> ReadManifestTextAsync(
        string packageDirectory,
        CancellationToken cancellationToken = default)
    {
        string path = Path.Combine(packageDirectory, "manifest.json");
        if (!File.Exists(path))
        {
            return null;
        }

        return await File.ReadAllTextAsync(path, cancellationToken);
    }
}

/// <summary>包内文件下载内容。</summary>
public sealed class ReportPackageFileContent
{
    public Stream Content { get; set; } = Stream.Null;

    public long Length { get; set; }

    public string MediaType { get; set; } = "application/octet-stream";

    public string DownloadFileName { get; set; } = string.Empty;
}