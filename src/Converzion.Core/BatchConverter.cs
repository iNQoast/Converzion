using System.Diagnostics;
using System.Globalization;
using ImageMagick;

namespace Converzion.Core;

/// <summary>Параллельно конвертирует очередь и сообщает о ходе работы.</summary>
public sealed class BatchConverter
{
    public async Task<BatchSummary> ConvertAsync(
        IReadOnlyList<ConversionJob> jobs,
        ConversionOptions options,
        IProgress<BatchProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(jobs);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();

        var stopwatch = Stopwatch.StartNew();
        var total = jobs.Count;
        var done = 0;
        var converted = 0;
        var skipped = 0;
        var failed = 0;

        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = options.MaxDegreeOfParallelism,
            CancellationToken = cancellationToken
        };

        await Parallel.ForEachAsync(
            Enumerable.Range(0, total),
            parallelOptions,
            (index, token) =>
            {
                var job = jobs[index];

                if (job.Skip)
                {
                    Interlocked.Increment(ref skipped);
                    var doneCount = Interlocked.Increment(ref done);
                    progress?.Report(new BatchProgress(
                        index,
                        BatchItemState.Skipped,
                        doneCount,
                        total,
                        job.OutputPath,
                        Message: job.SkipReason));
                    return ValueTask.CompletedTask;
                }

                progress?.Report(new BatchProgress(
                    index,
                    BatchItemState.Started,
                    Volatile.Read(ref done),
                    total));

                try
                {
                    token.ThrowIfCancellationRequested();
                    var outcome = ImageFileConverter.ConvertOne(job, options, token);
                    Interlocked.Increment(ref converted);
                    var doneCount = Interlocked.Increment(ref done);
                    progress?.Report(new BatchProgress(
                        index,
                        BatchItemState.Converted,
                        doneCount,
                        total,
                        outcome.OutputPath,
                        outcome.OutputBytes,
                        outcome.Width,
                        outcome.Height,
                        outcome.Elapsed));
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    var (message, detail) = DescribeError(ex);
                    Interlocked.Increment(ref failed);
                    var doneCount = Interlocked.Increment(ref done);
                    progress?.Report(new BatchProgress(
                        index,
                        BatchItemState.Failed,
                        doneCount,
                        total,
                        job.OutputPath,
                        Message: message,
                        ErrorDetail: detail));
                }

                return ValueTask.CompletedTask;
            }).ConfigureAwait(false);

        stopwatch.Stop();
        return new BatchSummary(total, converted, skipped, failed, stopwatch.Elapsed);
    }

    private static (string Message, string Detail) DescribeError(Exception exception) =>
        exception switch
        {
            UnauthorizedAccessException => (
                "Нет доступа к файлу или папке.",
                exception.Message),
            ImageMagick.MagickException => (
                "Не удалось декодировать изображение: файл повреждён или формат не поддерживается.",
                exception.Message),
            IOException => (
                "Ошибка чтения или записи файла.",
                exception.Message),
            ArgumentException or NotSupportedException => (
                "Некорректный путь или параметры конвертации.",
                exception.Message),
            _ => (
                "Не удалось сконвертировать файл.",
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{exception.GetType().Name}: {exception.Message}"))
        };
}
