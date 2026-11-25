namespace ChemSculptor.Compute;

/// <summary>
/// 服务端已验证文件清单的稳定策略。
/// 负责状态映射、安全逻辑路径和包内路径生成，不读取文件内容。
/// </summary>
internal static class CalculationWorkflowArtifactManifestPolicy
{
    /// <summary>当前清单策略版本。</summary>
    public const string Version = "1.0";

    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

    private static readonly char[] InvalidPathCharacters =
    {
        '<', '>', ':', '"', '|', '?', '*'
    };

    private static readonly string[] ReservedWindowsNames =
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6",
        "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6",
        "LPT7", "LPT8", "LPT9"
    };

    /// <summary>把发现状态映射为清单状态。</summary>
    public static CalculationWorkflowArtifactManifestStatus MapStatus(
        CalculationWorkflowArtifactDiscoveryStatus status)
    {
        switch (status)
        {
            case CalculationWorkflowArtifactDiscoveryStatus.Present:
                return CalculationWorkflowArtifactManifestStatus
                    .VerifiedForAssembly;
            case CalculationWorkflowArtifactDiscoveryStatus
                .ExcludedByPolicy:
                return CalculationWorkflowArtifactManifestStatus
                    .ExcludedByPolicy;
            case CalculationWorkflowArtifactDiscoveryStatus.Missing:
                return CalculationWorkflowArtifactManifestStatus.Missing;
            case CalculationWorkflowArtifactDiscoveryStatus.Unreadable:
                return CalculationWorkflowArtifactManifestStatus.Unreadable;
            case CalculationWorkflowArtifactDiscoveryStatus.SecurityRejected:
                return CalculationWorkflowArtifactManifestStatus
                    .SecurityRejected;
            default:
                return CalculationWorkflowArtifactManifestStatus.NotExpected;
        }
    }

    /// <summary>只有通过验证的文件才允许后续下载。</summary>
    public static bool IsDownloadAllowed(
        CalculationWorkflowArtifactManifestStatus status)
    {
        return status == CalculationWorkflowArtifactManifestStatus
            .VerifiedForAssembly;
    }

    /// <summary>检查摘要是否为完整的 64 位十六进制 SHA-256。</summary>
    public static bool IsValidSha256(string? value)
    {
        if (value == null || value.Length != 64)
        {
            return false;
        }

        for (int index = 0; index < value.Length; index++)
        {
            char character = value[index];

            if (!((character >= '0' && character <= '9')
                || (character >= 'a' && character <= 'f')
                || (character >= 'A' && character <= 'F')))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>必要文件未通过验证时，清单不能视为完整。</summary>
    public static bool IsRequiredFailure(
        CalculationWorkflowArtifactManifestStatus status)
    {
        return status != CalculationWorkflowArtifactManifestStatus
                .VerifiedForAssembly
            && status != CalculationWorkflowArtifactManifestStatus
                .NotExpected;
    }

    /// <summary>保守地只把发现阶段明确标记为可重新生成的文件视为可复现。</summary>
    public static bool IsReproducible(
        CalculationWorkflowArtifactDiscoveryEntry entry)
    {
        return entry.CanRegenerate;
    }

    /// <summary>
    /// 把逻辑路径规范化为使用正斜杠的安全相对路径。
    /// 拒绝绝对路径、空段、点段、跨平台非法字符和目录穿越。
    /// </summary>
    public static bool TryNormalizeLogicalPath(
        string logicalPath,
        out string normalizedPath,
        out string error)
    {
        normalizedPath = string.Empty;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(logicalPath))
        {
            error = "逻辑路径不能为空。";
            return false;
        }

        for (int index = 0; index < logicalPath.Length; index++)
        {
            if (IsControlCharacter(logicalPath[index]))
            {
                error = "逻辑路径包含控制字符。";
                return false;
            }
        }

        string candidate = logicalPath.Replace('\\', '/');

        if (candidate.StartsWith("/", StringComparison.Ordinal)
            || candidate.Contains(':'))
        {
            error = "逻辑路径不能是绝对路径或包含卷标识。";
            return false;
        }

        string[] segments = candidate.Split(
            new[] { '/' },
            StringSplitOptions.None);

        if (segments.Length == 0)
        {
            error = "逻辑路径不能为空。";
            return false;
        }

        for (int index = 0; index < segments.Length; index++)
        {
            string segment = segments[index];

            if (string.IsNullOrEmpty(segment))
            {
                error = "逻辑路径不能包含空路径段。";
                return false;
            }

            if (!IsSafePathSegment(segment, out error))
            {
                return false;
            }
        }

        normalizedPath = string.Join("/", segments);
        return true;
    }

    /// <summary>检查单个路径段是否可安全用于跨平台文件路径。</summary>
    public static bool IsSafePathSegment(
        string segment,
        out string error)
    {
        error = string.Empty;

        if (string.IsNullOrEmpty(segment))
        {
            error = "路径段不能为空。";
            return false;
        }

        if (string.Equals(segment, ".", StringComparison.Ordinal)
            || string.Equals(segment, "..", StringComparison.Ordinal))
        {
            error = "路径段不能是当前目录或上级目录。";
            return false;
        }

        if (segment.EndsWith(".", StringComparison.Ordinal)
            || segment.EndsWith(" ", StringComparison.Ordinal))
        {
            error = "路径段不能以点或空格结尾。";
            return false;
        }

        for (int index = 0; index < segment.Length; index++)
        {
            char character = segment[index];

            if (IsControlCharacter(character)
                || Array.IndexOf(InvalidPathCharacters, character) >= 0)
            {
                error = "路径段包含跨平台非法字符。";
                return false;
            }
        }

        string stem = segment;
        int dotIndex = stem.IndexOf('.');
        if (dotIndex >= 0)
        {
            stem = stem.Substring(0, dotIndex);
        }

        for (int index = 0; index < ReservedWindowsNames.Length; index++)
        {
            if (string.Equals(
                    stem,
                    ReservedWindowsNames[index],
                    StringComparison.OrdinalIgnoreCase))
            {
                error = "路径段使用了 Windows 保留设备名。";
                return false;
            }
        }

        return true;
    }

    /// <summary>生成成果包内的规范相对路径。</summary>
    public static bool TryBuildPackagePath(
        int stageOrder,
        string stageId,
        int attemptNumber,
        string jobId,
        string logicalPath,
        out string packagePath,
        out string error)
    {
        packagePath = string.Empty;
        error = string.Empty;

        if (stageOrder < 0)
        {
            error = "阶段顺序不能为负数。";
            return false;
        }

        if (attemptNumber < 0)
        {
            error = "尝试序号不能为负数。";
            return false;
        }

        if (!IsSafePathSegment(stageId, out error))
        {
            error = "阶段标识不安全：" + error;
            return false;
        }

        if (!IsSafePathSegment(jobId, out error))
        {
            error = "作业标识不安全：" + error;
            return false;
        }

        if (!TryNormalizeLogicalPath(
                logicalPath,
                out string normalizedLogicalPath,
                out error))
        {
            return false;
        }

        string candidate = "process/stages/"
            + stageOrder.ToString("00", System.Globalization.CultureInfo.InvariantCulture)
            + "-"
            + stageId
            + "/jobs/attempt-"
            + attemptNumber.ToString("00", System.Globalization.CultureInfo.InvariantCulture)
            + "_"
            + jobId
            + "/"
            + normalizedLogicalPath;

        if (!TryNormalizeLogicalPath(candidate, out packagePath, out error))
        {
            return false;
        }

        return true;
    }

    /// <summary>把安全相对路径解析到指定根目录，并确认结果仍在根目录内。</summary>
    public static bool TryResolveUnderRoot(
        string rootDirectory,
        string relativePath,
        out string fullPath,
        out string error)
    {
        fullPath = string.Empty;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(rootDirectory))
        {
            error = "根目录不能为空。";
            return false;
        }

        if (!TryNormalizeLogicalPath(
                relativePath,
                out string normalizedPath,
                out error))
        {
            return false;
        }

        try
        {
            string rootFullPath = Path.GetFullPath(rootDirectory)
                .TrimEnd(
                    Path.DirectorySeparatorChar,
                    Path.AltDirectorySeparatorChar);
            string candidate = Path.GetFullPath(
                Path.Combine(
                    rootFullPath,
                    normalizedPath.Replace(
                        '/',
                        Path.DirectorySeparatorChar)));

            if (!IsWithin(rootFullPath, candidate))
            {
                error = "路径位于指定根目录之外。";
                return false;
            }

            fullPath = candidate;
            return true;
        }
        catch (ArgumentException exception)
        {
            error = exception.Message;
            return false;
        }
        catch (NotSupportedException exception)
        {
            error = exception.Message;
            return false;
        }
        catch (PathTooLongException exception)
        {
            error = exception.Message;
            return false;
        }
    }

    /// <summary>判断候选完整路径是否位于根目录内。</summary>
    public static bool IsWithin(
        string rootFullPath,
        string candidateFullPath)
    {
        string root = Path.GetFullPath(rootFullPath).TrimEnd(
            Path.DirectorySeparatorChar,
            Path.AltDirectorySeparatorChar);
        string candidate = Path.GetFullPath(candidateFullPath);

        if (string.Equals(root, candidate, PathComparison))
        {
            return true;
        }

        return candidate.StartsWith(
                root + Path.DirectorySeparatorChar,
                PathComparison)
            || candidate.StartsWith(
                root + Path.AltDirectorySeparatorChar,
                PathComparison);
    }

    private static bool IsControlCharacter(char character)
    {
        return char.IsControl(character);
    }
}
