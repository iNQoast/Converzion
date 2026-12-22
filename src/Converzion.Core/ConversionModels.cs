namespace Converzion.Core;

public enum CollisionPolicy
{
    /// <summary>Добавить « (1)», « (2)» и т. д. к имени результата.</summary>
    Rename,

    /// <summary>Заменить существующий JPEG (внутри одного запуска имена всё равно разводятся).</summary>
    Overwrite,

    /// <summary>Не конвертировать файл, если результат уже существует.</summary>
    Skip
}

public enum OutputMode
{
    /// <summary>Подпапка JPEG рядом с каждым исходным файлом.</summary>
    Alongside,

    /// <summary>Отдельная папка, выбранная пользователем.</summary>
    CustomFolder
}

public sealed record OutputOptions
{
    public const string AlongsideFolderName = "JPEG";

    public OutputMode Mode { get; init; } = OutputMode.Alongside;

    public string? OutputDirectory { get; init; }

    public bool PreserveFolderStructure { get; init; } = true;

    public CollisionPolicy CollisionPolicy { get; init; } = CollisionPolicy.Rename;
}

public sealed record ConversionOptions
{
    public int JpegQuality { get; init; } = 92;

    /// <summary>Сохранять EXIF/XMP/IPTC. ICC-профиль сохраняется всегда.</summary>
    public bool PreserveMetadata { get; init; }

    public int MaxDegreeOfParallelism { get; init; } =
        Math.Clamp(Environment.ProcessorCount, 1, 4);

    internal void Validate()
    {
        if (JpegQuality is < 1 or > 100)
        {
            throw new ArgumentOutOfRangeException(
                nameof(JpegQuality),
                JpegQuality,
                "Качество JPEG должно быть от 1 до 100.");
        }

        if (MaxDegreeOfParallelism is < 1 or > 64)
        {
            throw new ArgumentOutOfRangeException(
                nameof(MaxDegreeOfParallelism),
                "Число параллельных задач должно быть от 1 до 64.");
        }
    }
}

public sealed record ConversionJob(
    int Index,
    string SourcePath,
    SourceImageFormat Format,
    long SourceBytes,
    string OutputPath,
    bool Skip,
    bool AllowOverwrite,
    string? SkipReason = null);

public sealed record ConversionPlan(
    IReadOnlyList<ConversionJob> Jobs,
    int SkipCount,
    int OverwriteCount);

public enum BatchItemState
{
    Started,
    Converted,
    Skipped,
    Failed
}

public sealed record BatchProgress(
    int Index,
    BatchItemState State,
    int DoneCount,
    int TotalCount,
    string? OutputPath = null,
    long OutputBytes = 0,
    int PixelWidth = 0,
    int PixelHeight = 0,
    TimeSpan Elapsed = default,
    string? Message = null,
    string? ErrorDetail = null);

public sealed record BatchSummary(
    int Total,
    int Converted,
    int Skipped,
    int Failed,
    TimeSpan Elapsed);

public sealed record ConversionOutcome(
    string OutputPath,
    long OutputBytes,
    int Width,
    int Height,
    TimeSpan Elapsed);
