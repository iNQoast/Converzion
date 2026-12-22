namespace Converzion.Core;

/// <summary>
/// Рассчитывает имена результатов до начала конвертации. Резервирование имён
/// заранее исключает гонки и потерю файлов при параллельной записи.
/// </summary>
public static class ConversionPlanner
{
    public static ConversionPlan Build(
        IReadOnlyList<DiscoveredInput> inputs,
        OutputOptions options)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(options);

        string? customRoot = null;
        if (options.Mode == OutputMode.CustomFolder)
        {
            if (string.IsNullOrWhiteSpace(options.OutputDirectory))
            {
                throw new ArgumentException("Не выбрана папка для сохранения.", nameof(options));
            }

            try
            {
                customRoot = Path.GetFullPath(options.OutputDirectory);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                throw new ArgumentException("Некорректный путь папки для сохранения.", nameof(options), ex);
            }

            if (File.Exists(customRoot))
            {
                throw new ArgumentException("Путь сохранения указывает на файл, а не на папку.", nameof(options));
            }
        }

        var reservedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var jobs = new List<ConversionJob>(inputs.Count);
        var skipCount = 0;
        var overwriteCount = 0;

        for (var index = 0; index < inputs.Count; index++)
        {
            var input = inputs[index];
            var targetDirectory = ResolveTargetDirectory(input, options, customRoot);
            var baseName = Path.GetFileNameWithoutExtension(input.FullPath);
            if (string.IsNullOrWhiteSpace(baseName))
            {
                baseName = "image";
            }

            var targetPath = Path.Combine(targetDirectory, baseName + ".jpeg");
            var occupied = reservedPaths.Contains(targetPath) || File.Exists(targetPath);

            if (!occupied)
            {
                reservedPaths.Add(targetPath);
                var allowOverwrite = options.CollisionPolicy == CollisionPolicy.Overwrite;
                if (allowOverwrite && File.Exists(targetPath))
                {
                    overwriteCount++;
                }

                jobs.Add(CreateJob(index, input, targetPath, false, allowOverwrite));
                continue;
            }

            switch (options.CollisionPolicy)
            {
                case CollisionPolicy.Rename:
                {
                    targetPath = FindAvailablePath(targetDirectory, baseName, reservedPaths);
                    reservedPaths.Add(targetPath);
                    jobs.Add(CreateJob(index, input, targetPath, false, false));
                    break;
                }

                case CollisionPolicy.Overwrite:
                {
                    if (!reservedPaths.Contains(targetPath))
                    {
                        reservedPaths.Add(targetPath);
                        if (File.Exists(targetPath))
                        {
                            overwriteCount++;
                        }

                        jobs.Add(CreateJob(index, input, targetPath, false, true));
                        break;
                    }

                    // Внутри одного запуска два разных исходника не должны
                    // затирать результаты друг друга, даже если выбран режим замены.
                    targetPath = FindReservedPath(targetDirectory, baseName, reservedPaths);
                    reservedPaths.Add(targetPath);
                    if (File.Exists(targetPath))
                    {
                        overwriteCount++;
                    }

                    jobs.Add(CreateJob(index, input, targetPath, false, true));
                    break;
                }

                case CollisionPolicy.Skip:
                {
                    var exists = File.Exists(targetPath);
                    var reason = exists
                        ? "Файл уже существует."
                        : "Имя уже занято другим файлом из очереди.";
                    skipCount++;
                    jobs.Add(CreateJob(index, input, targetPath, true, false, reason));
                    break;
                }

                default:
                    throw new ArgumentOutOfRangeException(nameof(options));
            }
        }

        return new ConversionPlan(jobs, skipCount, overwriteCount);
    }

    private static string ResolveTargetDirectory(
        DiscoveredInput input,
        OutputOptions options,
        string? customRoot)
    {
        if (options.Mode == OutputMode.Alongside)
        {
            var sourceDirectory = Path.GetDirectoryName(input.FullPath);
            if (string.IsNullOrEmpty(sourceDirectory))
            {
                throw new ArgumentException("Не удалось определить папку исходного файла.");
            }

            return Path.Combine(sourceDirectory, OutputOptions.AlongsideFolderName);
        }

        if (!options.PreserveFolderStructure || string.IsNullOrEmpty(input.RelativeDirectory))
        {
            return customRoot!;
        }

        var candidate = Path.GetFullPath(Path.Combine(customRoot!, input.RelativeDirectory));
        var rootWithSeparator = Path.EndsInDirectorySeparator(customRoot!)
            ? customRoot!
            : customRoot + Path.DirectorySeparatorChar;
        if (!candidate.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Относительный путь выходит за пределы папки сохранения.");
        }

        return candidate;
    }

    private static ConversionJob CreateJob(
        int index,
        DiscoveredInput input,
        string targetPath,
        bool skip,
        bool allowOverwrite,
        string? skipReason = null) =>
        new(
            index,
            input.FullPath,
            input.Format,
            input.Length,
            targetPath,
            skip,
            allowOverwrite,
            skipReason);

    private static string FindAvailablePath(
        string directory,
        string baseName,
        HashSet<string> reservedPaths)
    {
        for (var number = 1; number < 100_000; number++)
        {
            var candidate = Path.Combine(directory, $"{baseName} ({number}).jpeg");
            if (!reservedPaths.Contains(candidate) && !File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new IOException($"Не удалось подобрать свободное имя для «{baseName}».");
    }

    private static string FindReservedPath(
        string directory,
        string baseName,
        HashSet<string> reservedPaths)
    {
        for (var number = 1; number < 100_000; number++)
        {
            var candidate = Path.Combine(directory, $"{baseName} ({number}).jpeg");
            if (!reservedPaths.Contains(candidate))
            {
                return candidate;
            }
        }

        throw new IOException($"Не удалось подобрать свободное имя для «{baseName}».");
    }
}
