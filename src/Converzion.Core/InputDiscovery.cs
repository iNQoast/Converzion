using System.Security;

namespace Converzion.Core;

/// <summary>Найденный входной файл и его положение относительно выбранной папки.</summary>
public sealed record DiscoveredInput(
    string FullPath,
    SourceImageFormat Format,
    string RelativeDirectory,
    long Length);

public sealed record DiscoveryResult(
    IReadOnlyList<DiscoveredInput> Files,
    int UnsupportedFiles,
    IReadOnlyList<string> Warnings);

/// <summary>Ищет WEBP/HEIC в файлах и папках, не доверяя расширениям.</summary>
public static class InputDiscovery
{
    public static DiscoveryResult Discover(
        IEnumerable<string> paths,
        bool recursive,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var files = new List<DiscoveredInput>();
        var warnings = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var unsupported = 0;

        foreach (var rawPath in paths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(rawPath))
            {
                continue;
            }

            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(rawPath);
            }
            catch (Exception ex) when (IsRecoverable(ex))
            {
                warnings.Add($"Некорректный путь «{rawPath}»: {ex.Message}");
                continue;
            }

            if (Directory.Exists(fullPath))
            {
                WalkDirectory(Path.TrimEndingDirectorySeparator(fullPath), string.Empty);
            }
            else if (File.Exists(fullPath))
            {
                TryAddFile(fullPath, string.Empty);
            }
            else
            {
                warnings.Add($"Путь не найден: {fullPath}");
            }
        }

        return new DiscoveryResult(files, unsupported, warnings);

        void WalkDirectory(string directory, string relativeDirectory)
        {
            cancellationToken.ThrowIfCancellationRequested();

            string[] entries;
            try
            {
                entries = Directory.GetFiles(directory);
            }
            catch (Exception ex) when (IsRecoverable(ex))
            {
                warnings.Add($"Нет доступа к папке «{directory}»: {ex.Message}");
                return;
            }

            Array.Sort(entries, StringComparer.OrdinalIgnoreCase);
            foreach (var file in entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                TryAddFile(file, relativeDirectory);
            }

            if (!recursive)
            {
                return;
            }

            string[] subdirectories;
            try
            {
                subdirectories = Directory.GetDirectories(directory);
            }
            catch (Exception ex) when (IsRecoverable(ex))
            {
                warnings.Add($"Нет доступа к списку подпапок «{directory}»: {ex.Message}");
                return;
            }

            Array.Sort(subdirectories, StringComparer.OrdinalIgnoreCase);
            foreach (var subdirectory in subdirectories)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    // Не заходим в символические ссылки и точки монтирования: это
                    // защищает от циклов и повторного обхода тех же файлов.
                    if ((File.GetAttributes(subdirectory) & FileAttributes.ReparsePoint) != 0)
                    {
                        continue;
                    }
                }
                catch (Exception ex) when (IsRecoverable(ex))
                {
                    warnings.Add($"Не удалось открыть папку «{subdirectory}»: {ex.Message}");
                    continue;
                }

                WalkDirectory(
                    subdirectory,
                    Path.Combine(relativeDirectory, Path.GetFileName(subdirectory)));
            }
        }

        void TryAddFile(string filePath, string relativeDirectory)
        {
            if (!seen.Add(filePath))
            {
                return;
            }

            try
            {
                var format = ImageFormatDetector.DetectFile(filePath);
                if (format is null)
                {
                    unsupported++;
                    return;
                }

                files.Add(new DiscoveredInput(
                    filePath,
                    format.Value,
                    relativeDirectory,
                    new FileInfo(filePath).Length));
            }
            catch (Exception ex) when (IsRecoverable(ex))
            {
                warnings.Add($"Не удалось прочитать «{filePath}»: {ex.Message}");
            }
        }
    }

    private static bool IsRecoverable(Exception ex) =>
        ex is UnauthorizedAccessException
            or IOException
            or SecurityException
            or NotSupportedException
            or ArgumentException;
}
