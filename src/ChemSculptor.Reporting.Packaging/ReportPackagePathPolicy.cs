using System.Security.Cryptography;
using System.Text;

namespace ChemSculptor.Reporting.Packaging;

internal static class ReportPackagePathPolicy
{
    private static readonly HashSet<string> ReservedNames =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CON", "PRN", "AUX", "NUL",
            "COM1", "COM2", "COM3", "COM4", "COM5",
            "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5",
            "LPT6", "LPT7", "LPT8", "LPT9"
        };

    public static bool TryValidateRelativePath(
        string? path,
        out string normalized,
        out string error)
    {
        normalized = string.Empty;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(path))
        {
            error = "包内路径不能为空。";
            return false;
        }

        string value = path.Trim();

        if (value.Contains('\\', StringComparison.Ordinal))
        {
            error = "包内路径必须使用正斜杠。";
            return false;
        }

        if (Path.IsPathRooted(value)
            || value.StartsWith("/", StringComparison.Ordinal)
            || value.Contains(':', StringComparison.Ordinal)
            || value.Contains("//", StringComparison.Ordinal))
        {
            error = "包内路径不能是绝对路径或包含空段。";
            return false;
        }

        string[] segments = value.Split('/');

        for (int index = 0; index < segments.Length; index++)
        {
            string segment = segments[index];

            if (segment.Length == 0
                || segment == "."
                || segment == ".."
                || segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || segment.EndsWith(".", StringComparison.Ordinal)
                || segment.EndsWith(" ", StringComparison.Ordinal)
                || ReservedNames.Contains(
                    Path.GetFileNameWithoutExtension(segment)))
            {
                error = "包内路径包含非法、越界或保留路径段。";
                return false;
            }
        }

        normalized = string.Join("/", segments);
        return true;
    }

    public static bool TryResolveWithinRoot(
        string rootDirectory,
        string candidatePath,
        out string fullPath,
        out string error)
    {
        fullPath = string.Empty;
        error = string.Empty;

        try
        {
            string root = Path.GetFullPath(rootDirectory)
                .TrimEnd(
                    Path.DirectorySeparatorChar,
                    Path.AltDirectorySeparatorChar);
            string candidate = Path.GetFullPath(candidatePath);

            if (!string.Equals(root, candidate, PathComparison())
                && !candidate.StartsWith(
                    root + Path.DirectorySeparatorChar,
                    PathComparison())
                && !candidate.StartsWith(
                    root + Path.AltDirectorySeparatorChar,
                    PathComparison()))
            {
                error = "源文件路径位于允许根目录之外。";
                return false;
            }

            fullPath = candidate;
            return true;
        }
        catch (Exception exception)
            when (exception is ArgumentException
                or NotSupportedException
                or PathTooLongException)
        {
            error = exception.Message;
            return false;
        }
    }

    public static bool HasReparsePoint(
        string rootDirectory,
        string fullPath,
        out string error)
    {
        error = string.Empty;

        try
        {
            string root = Path.GetFullPath(rootDirectory)
                .TrimEnd(
                    Path.DirectorySeparatorChar,
                    Path.AltDirectorySeparatorChar);
            if (!Directory.Exists(root))
            {
                error = "根目录不存在。";
                return true;
            }

            if ((File.GetAttributes(root)
                & FileAttributes.ReparsePoint) != 0)
            {
                error = "根目录本身是重解析点。";
                return true;
            }

            string relative = Path.GetRelativePath(root, fullPath);
            string[] segments = relative.Split(
                new[]
                {
                    Path.DirectorySeparatorChar,
                    Path.AltDirectorySeparatorChar
                },
                StringSplitOptions.RemoveEmptyEntries);
            string current = root;

            foreach (string segment in segments)
            {
                current = Path.Combine(current, segment);
                if (!File.Exists(current) && !Directory.Exists(current))
                {
                    break;
                }

                if ((File.GetAttributes(current)
                    & FileAttributes.ReparsePoint) != 0)
                {
                    error = "路径包含重解析点或符号链接。";
                    return true;
                }
            }

            return false;
        }
        catch (Exception exception)
            when (exception is IOException
                or UnauthorizedAccessException
                or ArgumentException
                or NotSupportedException)
        {
            error = exception.Message;
            return true;
        }
    }

    public static bool TryGetFileLength(
        string path,
        out long length,
        out string error)
    {
        length = 0;
        error = string.Empty;

        try
        {
            FileInfo info = new FileInfo(path);
            if (!info.Exists)
            {
                error = "文件不存在。";
                return false;
            }

            length = info.Length;
            return true;
        }
        catch (Exception exception)
            when (exception is IOException
                or UnauthorizedAccessException
                or ArgumentException)
        {
            error = exception.Message;
            return false;
        }
    }

    public static async Task<string> ComputeSha256Async(
        string path,
        CancellationToken cancellationToken)
    {
        await using FileStream stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            useAsync: true);
        byte[] hash = await SHA256.HashDataAsync(
            stream,
            cancellationToken);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static string ComputeSha256(byte[] content)
    {
        return Convert.ToHexString(SHA256.HashData(content))
            .ToLowerInvariant();
    }

    public static string ComputeSha256(string text)
    {
        return ComputeSha256(Encoding.UTF8.GetBytes(text));
    }

    public static bool TryNormalizePackageName(
        string? value,
        out string normalized,
        out string error)
    {
        normalized = string.Empty;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(value))
        {
            error = "成果包名称不能为空。";
            return false;
        }

        string candidate = value.Trim();
        if (candidate.Length > 120
            || candidate == "."
            || candidate == ".."
            || candidate.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || candidate.EndsWith(".", StringComparison.Ordinal)
            || candidate.EndsWith(" ", StringComparison.Ordinal))
        {
            error = "成果包名称不是安全的目录名称。";
            return false;
        }

        normalized = candidate;
        return true;
    }

    private static StringComparison PathComparison()
    {
        return OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
    }
}