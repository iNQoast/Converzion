using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using Converzion.App.Presentation;
using Converzion.Core;

namespace Converzion.App.Models;

public enum QueueItemStatus
{
    Pending,
    Processing,
    Done,
    Skipped,
    Error
}

/// <summary>Строка очереди: исходный файл, его состояние и результат.</summary>
public sealed class QueueItem : INotifyPropertyChanged
{
    private QueueItemStatus _status = QueueItemStatus.Pending;
    private bool _canRemove = true;
    private string? _outputPath;
    private string? _resultText;
    private string? _statusDetail;
    private string? _errorDetail;

    public QueueItem(DiscoveredInput input)
    {
        FullPath = input.FullPath;
        RelativeDirectory = input.RelativeDirectory;
        Format = input.Format;
        SourceBytes = input.Length;
        FileName = Path.GetFileName(input.FullPath);
        Folder = CompactFolder(Path.GetDirectoryName(input.FullPath) ?? string.Empty);
        FormatLabel = input.Format.ToDisplayName();
        FormatGlyph = input.Format == SourceImageFormat.WebP ? "W" : "H";
        FormatBackground = input.Format == SourceImageFormat.WebP
            ? UiPalette.WebPBackground
            : UiPalette.HeicBackground;
        FormatForeground = input.Format == SourceImageFormat.WebP
            ? UiPalette.WebPForeground
            : UiPalette.HeicForeground;
        SizeText = UiText.ByteSize(input.Length);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string FullPath { get; }

    public string RelativeDirectory { get; }

    public SourceImageFormat Format { get; }

    public long SourceBytes { get; }

    public string FileName { get; }

    public string Folder { get; }

    public string FormatLabel { get; }

    public string FormatGlyph { get; }

    public Brush FormatBackground { get; }

    public Brush FormatForeground { get; }

    public string SizeText { get; }

    public QueueItemStatus Status => _status;

    public bool CanRemove
    {
        get => _canRemove;
        set
        {
            if (_canRemove == value)
            {
                return;
            }

            _canRemove = value;
            OnPropertyChanged();
        }
    }

    public string? OutputPath => _outputPath;

    public string? ResultText => _resultText;

    public string StatusText =>
        _status switch
        {
            QueueItemStatus.Pending => "Ожидает",
            QueueItemStatus.Processing => "Обработка…",
            QueueItemStatus.Done => "Готово",
            QueueItemStatus.Skipped => "Пропущено",
            QueueItemStatus.Error => "Ошибка",
            _ => string.Empty
        };

    public Brush StatusBackground =>
        _status switch
        {
            QueueItemStatus.Pending => UiPalette.PendingBackground,
            QueueItemStatus.Processing => UiPalette.ProcessingBackground,
            QueueItemStatus.Done => UiPalette.DoneBackground,
            QueueItemStatus.Skipped => UiPalette.SkippedBackground,
            QueueItemStatus.Error => UiPalette.ErrorBackground,
            _ => UiPalette.PendingBackground
        };

    public Brush StatusForeground =>
        _status switch
        {
            QueueItemStatus.Pending => UiPalette.PendingForeground,
            QueueItemStatus.Processing => UiPalette.ProcessingForeground,
            QueueItemStatus.Done => UiPalette.DoneForeground,
            QueueItemStatus.Skipped => UiPalette.SkippedForeground,
            QueueItemStatus.Error => UiPalette.ErrorForeground,
            _ => UiPalette.PendingForeground
        };

    public string RowToolTip
    {
        get
        {
            var lines = new List<string> { FullPath };
            switch (_status)
            {
                case QueueItemStatus.Pending:
                    lines.Add("Ожидает конвертации.");
                    break;
                case QueueItemStatus.Processing:
                    lines.Add("Идёт конвертация…");
                    break;
                case QueueItemStatus.Done:
                    lines.Add($"Готово: {_resultText}.");
                    if (!string.IsNullOrWhiteSpace(_outputPath))
                    {
                        lines.Add("Результат: " + _outputPath);
                    }

                    break;
                case QueueItemStatus.Skipped:
                    lines.Add("Пропущено: " + (_statusDetail ?? "файл уже существует."));
                    if (!string.IsNullOrWhiteSpace(_outputPath))
                    {
                        lines.Add("Файл: " + _outputPath);
                    }

                    break;
                case QueueItemStatus.Error:
                    lines.Add("Ошибка: " + (_statusDetail ?? "не удалось сконвертировать файл."));
                    if (!string.IsNullOrWhiteSpace(_errorDetail))
                    {
                        lines.Add("Подробности: " + _errorDetail);
                    }

                    break;
            }

            return string.Join(Environment.NewLine, lines);
        }
    }

    public void SetProcessing()
    {
        _status = QueueItemStatus.Processing;
        _outputPath = null;
        _resultText = null;
        _statusDetail = null;
        _errorDetail = null;
        NotifyStatusChanged();
    }

    public void SetConverted(BatchProgress progress)
    {
        _status = QueueItemStatus.Done;
        _outputPath = progress.OutputPath;
        _resultText = $"{progress.PixelWidth}×{progress.PixelHeight}, {UiText.ByteSize(progress.OutputBytes)}";
        _statusDetail = null;
        _errorDetail = null;
        NotifyStatusChanged();
    }

    public void SetSkipped(BatchProgress progress)
    {
        _status = QueueItemStatus.Skipped;
        _outputPath = progress.OutputPath;
        _resultText = null;
        _statusDetail = progress.Message ?? "Файл уже существует.";
        _errorDetail = null;
        NotifyStatusChanged();
    }

    public void SetFailed(BatchProgress progress)
    {
        _status = QueueItemStatus.Error;
        _outputPath = null;
        _resultText = null;
        _statusDetail = progress.Message ?? "Не удалось сконвертировать файл.";
        _errorDetail = progress.ErrorDetail;
        NotifyStatusChanged();
    }

    public void ResetForRetry()
    {
        _status = QueueItemStatus.Pending;
        _outputPath = null;
        _resultText = null;
        _statusDetail = null;
        _errorDetail = null;
        NotifyStatusChanged();
    }

    private void NotifyStatusChanged()
    {
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(StatusBackground));
        OnPropertyChanged(nameof(StatusForeground));
        OnPropertyChanged(nameof(OutputPath));
        OnPropertyChanged(nameof(ResultText));
        OnPropertyChanged(nameof(RowToolTip));
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private static string CompactFolder(string folder)
    {
        if (string.IsNullOrEmpty(folder))
        {
            return string.Empty;
        }

        var root = Path.GetPathRoot(folder) ?? string.Empty;
        var trimmed = Path.TrimEndingDirectorySeparator(folder);
        if (string.Equals(
                trimmed,
                Path.TrimEndingDirectorySeparator(root),
                StringComparison.OrdinalIgnoreCase))
        {
            return folder;
        }

        var relative = trimmed.StartsWith(root, StringComparison.OrdinalIgnoreCase)
            ? trimmed[root.Length..]
            : trimmed;
        var parts = relative.Split(
            new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
            StringSplitOptions.RemoveEmptyEntries);
        return parts.Length <= 2
            ? folder
            : "…" + Path.DirectorySeparatorChar + string.Join(Path.DirectorySeparatorChar, parts[^2..]);
    }
}
