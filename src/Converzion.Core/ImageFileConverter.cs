using System.Diagnostics;
using ImageMagick;

namespace Converzion.Core;

/// <summary>Декодирует один WEBP/HEIC и записывает JPEG.</summary>
public static class ImageFileConverter
{
    public static ConversionOutcome ConvertOne(
        ConversionJob job,
        ConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(options);
        if (job.Skip)
        {
            throw new InvalidOperationException("Пропущенную задачу нельзя конвертировать.");
        }

        options.Validate();
        cancellationToken.ThrowIfCancellationRequested();

        var stopwatch = Stopwatch.StartNew();
        var outputPath = Path.GetFullPath(job.OutputPath);
        var outputDirectory = Path.GetDirectoryName(outputPath)
            ?? throw new IOException("Не удалось определить папку для результата.");
        Directory.CreateDirectory(outputDirectory);

        var tempPath = Path.Combine(outputDirectory, $".converzion-{Guid.NewGuid():N}.tmp");
        try
        {
            using var image = new MagickImage();
            image.Read(job.SourcePath);
            cancellationToken.ThrowIfCancellationRequested();

            image.AutoOrient();

            // JPEG не поддерживает прозрачность. Заливаем её белым, а не чёрным,
            // который ImageMagick подставляет по умолчанию.
            if (image.HasAlpha)
            {
                image.BackgroundColor = MagickColors.White;
                image.Alpha(AlphaAction.Remove);
            }

            if (!options.PreserveMetadata)
            {
                // Цветовой профиль влияет на отображение цветов, поэтому его
                // сохраняем. Остальные метаданные (включая GPS и дату съёмки)
                // по умолчанию удаляем.
                var colorProfile = image.GetColorProfile();
                image.Strip();
                if (colorProfile is not null)
                {
                    image.SetProfile(colorProfile);
                }
            }

            image.Format = MagickFormat.Jpeg;
            image.Quality = (uint)options.JpegQuality;

            var width = checked((int)image.Width);
            var height = checked((int)image.Height);

            cancellationToken.ThrowIfCancellationRequested();
            image.Write(tempPath, MagickFormat.Jpeg);
            cancellationToken.ThrowIfCancellationRequested();

            var outputBytes = new FileInfo(tempPath).Length;
            File.Move(tempPath, outputPath, overwrite: job.AllowOverwrite);
            stopwatch.Stop();

            return new ConversionOutcome(
                outputPath,
                outputBytes,
                width,
                height,
                stopwatch.Elapsed);
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch (IOException)
            {
                // Временный файл не должен маскировать исходную ошибку.
            }
            catch (UnauthorizedAccessException)
            {
                // См. выше.
            }
        }
    }
}
