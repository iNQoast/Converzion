using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Converzion.App.Collections;
using Converzion.App.Models;
using Converzion.App.Presentation;
using Converzion.Core;
using Microsoft.Win32;

namespace Converzion.App;

public partial class MainWindow : Window
{
    private const string DefaultScanMessage =
        "Перетащите файлы или папки — конвертация начнётся по кнопке.";

    private readonly ObservableRangeCollection<QueueItem> _items = new();
    private readonly HashSet<string> _queuedPaths = new(StringComparer.OrdinalIgnoreCase);

    private bool _isConverting;
    private bool _isScanning;
    private bool _closeRequested;
    private CancellationTokenSource? _conversionCts;
    private List<QueueItem> _activeItems = new();
    private int _runDoneCount;
    private int _runTotal;
    private string? _runSuccessDirectory;
    private string? _lastOpenFolder;
    private AppTheme _theme = AppTheme.Light;
    private bool _applyingTheme;
    private bool _dropZoneHighlighted;

    public MainWindow()
    {
        InitializeComponent();
        FitToWorkArea();
        var version = typeof(MainWindow).Assembly.GetName().Version;
        if (version is not null)
        {
            LogoImage.ToolTip = $"Converzion {version.Major}.{version.Minor}.{version.Build} · vibecoded by iNQoast";
        }

        QueueList.ItemsSource = _items;
        QualityValueText.Text = RoundQuality().ToString();
        _theme = ThemeSettingsStore.Load();
        ApplyTheme(_theme, persist: false);

        UpdateOutputModeUi();
        UpdateCollisionHint();
        SetScanStatus(DefaultScanMessage, UiPalette.Neutral);
        SetRunIdleStatus();
        UpdateUiState();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ApplyWindowChromeTheme();
    }

    private void ApplyTheme(AppTheme theme, bool persist)
    {
        _theme = theme;
        _applyingTheme = true;
        try
        {
            ThemeManager.Apply(theme);
            UiPalette.ApplyTheme(theme);
            ThemeToggleButton.IsChecked = theme == AppTheme.Dark;
            ThemeToggleButton.ToolTip = theme == AppTheme.Dark
                ? "Включить светлую тему"
                : "Включить тёмную тему";
            SetDropZoneHighlight(_dropZoneHighlighted);
            ApplyWindowChromeTheme();
            if (persist)
            {
                ThemeSettingsStore.Save(theme);
            }
        }
        finally
        {
            _applyingTheme = false;
        }
    }

    private void ThemeToggleButton_Changed(object sender, RoutedEventArgs e)
    {
        if (_applyingTheme || !IsInitialized)
        {
            return;
        }

        ApplyTheme(
            ThemeToggleButton.IsChecked == true ? AppTheme.Dark : AppTheme.Light,
            persist: true);
    }

    private void ApplyWindowChromeTheme()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var useDark = _theme == AppTheme.Dark ? 1 : 0;
        try
        {
            // 20 — DWMWA_USE_IMMERSIVE_DARK_MODE в Windows 10 1903+ и Windows 11;
            // 19 — атрибут в ранних сборках Windows 10 1809.
            if (DwmSetWindowAttribute(handle, 20, ref useDark, sizeof(int)) != 0)
            {
                DwmSetWindowAttribute(handle, 19, ref useDark, sizeof(int));
            }
        }
        catch (DllNotFoundException)
        {
            // На очень старых системах тёмная тема содержимого остаётся работоспособной.
        }
        catch (EntryPointNotFoundException)
        {
            // См. выше.
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(
        IntPtr hwnd,
        int attribute,
        ref int attributeValue,
        int attributeSize);

    // ───────────────────────────── Окно и размеры ─────────────────────────────

    private void FitToWorkArea()
    {
        var area = SystemParameters.WorkArea;
        MinWidth = Math.Min(MinWidth, Math.Max(760, area.Width - 24));
        MinHeight = Math.Min(MinHeight, Math.Max(520, area.Height - 24));
        Width = Math.Min(Width, Math.Max(MinWidth, area.Width - 24));
        Height = Math.Min(Height, Math.Max(MinHeight, area.Height - 24));
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (!_isConverting)
        {
            return;
        }

        var answer = MessageBox.Show(
            this,
            "Идёт конвертация. Остановить её и закрыть окно после завершения текущих файлов?",
            "Converzion",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes)
        {
            e.Cancel = true;
            return;
        }

        e.Cancel = true;
        _closeRequested = true;
        RequestStop();
    }

    // ───────────────────────────── Добавление файлов ─────────────────────────────

    private async void AddFilesButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isConverting || _isScanning)
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = "Выберите изображения WEBP или HEIC",
            Multiselect = true,
            CheckFileExists = true,
            Filter = "Изображения WEBP и HEIC/HEIF|*.webp;*.heic;*.heif|Все файлы (*.*)|*.*",
            FilterIndex = 1
        };

        if (dialog.ShowDialog(this) == true)
        {
            await AddPathsAsync(dialog.FileNames);
        }
    }

    private async void AddFolderButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isConverting || _isScanning)
        {
            return;
        }

        var dialog = new OpenFolderDialog
        {
            Title = "Выберите папку с WEBP или HEIC",
            Multiselect = false
        };

        if (dialog.ShowDialog(this) == true)
        {
            await AddPathsAsync(new[] { dialog.FolderName });
        }
    }

    private async Task AddPathsAsync(string[] paths)
    {
        if (paths.Length == 0 || _isConverting || _isScanning)
        {
            return;
        }

        _isScanning = true;
        SetDropZoneHighlight(false);
        SetItemRemovalEnabled(false);
        SetScanStatus("Сканирую файлы и определяю формат…", UiPalette.Accent);
        UpdateUiState();

        try
        {
            var recursive = RecursiveCheckBox.IsChecked == true;
            var result = await Task.Run(() => InputDiscovery.Discover(paths, recursive));

            var newItems = new List<QueueItem>();
            var duplicates = 0;
            foreach (var file in result.Files)
            {
                if (_queuedPaths.Add(file.FullPath))
                {
                    newItems.Add(new QueueItem(file));
                }
                else
                {
                    duplicates++;
                }
            }

            if (newItems.Count > 0)
            {
                _items.AddRange(newItems);
                SetRunIdleStatus();
            }

            var parts = new List<string>();
            if (newItems.Count > 0)
            {
                parts.Add($"Добавлено: {UiText.FileCount(newItems.Count)}");
            }

            if (duplicates > 0)
            {
                parts.Add($"уже в очереди: {duplicates}");
            }

            if (result.UnsupportedFiles > 0)
            {
                parts.Add($"не WEBP/HEIC: {result.UnsupportedFiles}");
            }

            if (result.Warnings.Count > 0)
            {
                parts.Add($"предупреждений: {result.Warnings.Count}");
            }

            string summary;
            if (parts.Count == 0)
            {
                summary = "Подходящие файлы не найдены. Формат определяется по содержимому: это не WEBP и не HEIC.";
            }
            else
            {
                summary = string.Join(" · ", parts);
                if (result.Warnings.Count > 0)
                {
                    summary += ". " + result.Warnings[0];
                }
            }

            var tone = result.Warnings.Count > 0
                ? UiPalette.Warning
                : newItems.Count > 0
                    ? UiPalette.Accent
                    : UiPalette.Neutral;
            var warningTooltip = result.Warnings.Count > 0
                ? string.Join(Environment.NewLine, result.Warnings)
                : null;
            SetScanStatus(summary, tone, warningTooltip);
        }
        catch (Exception ex)
        {
            SetScanStatus("Не удалось добавить файлы: " + ex.Message, UiPalette.Error);
        }
        finally
        {
            _isScanning = false;
            SetItemRemovalEnabled(true);
            UpdateUiState();
        }
    }

    private void RemoveItemButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isConverting || _isScanning)
        {
            return;
        }

        if (sender is Button { Tag: QueueItem item })
        {
            _queuedPaths.Remove(item.FullPath);
            _items.Remove(item);
            SetRunIdleStatus();
            UpdateUiState();
        }
    }

    private void ClearButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isConverting || _isScanning)
        {
            return;
        }

        _items.Clear();
        _queuedPaths.Clear();
        _lastOpenFolder = null;
        _runSuccessDirectory = null;
        SetRunIdleStatus();
        SetScanStatus(DefaultScanMessage, UiPalette.Neutral);
        UpdateUiState();
    }

    // ───────────────────────────── Перетаскивание ─────────────────────────────

    private void Window_DragEnter(object sender, DragEventArgs e) => UpdateDragFeedback(e);

    private void Window_DragOver(object sender, DragEventArgs e) => UpdateDragFeedback(e);

    private void Window_DragLeave(object sender, DragEventArgs e)
    {
        SetDropZoneHighlight(false);
        e.Handled = true;
    }

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        SetDropZoneHighlight(false);
        e.Handled = true;

        if (_isConverting || _isScanning)
        {
            return;
        }

        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths && paths.Length > 0)
        {
            await AddPathsAsync(paths);
        }
    }

    private void UpdateDragFeedback(DragEventArgs e)
    {
        var accepts = e.Data.GetDataPresent(DataFormats.FileDrop) && !_isConverting && !_isScanning;
        e.Effects = accepts ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
        SetDropZoneHighlight(accepts);
    }

    private void SetDropZoneHighlight(bool active)
    {
        _dropZoneHighlighted = active;
        DropZone.Background = GetThemeBrush(active ? "AccentSoftBrush" : "CardBrush");
        DropZoneBorder.Stroke = GetThemeBrush(active ? "AccentBrush" : "DropZoneBorderBrush");
        DropZoneBorder.StrokeThickness = active ? 1.7 : 1.2;
    }

    private Brush GetThemeBrush(string key) =>
        TryFindResource(key) as Brush ?? Brushes.Transparent;

    // ───────────────────────────── Параметры ─────────────────────────────

    private int RoundQuality() => Math.Clamp((int)Math.Round(QualitySlider.Value), 1, 100);

    private void QualitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized)
        {
            return;
        }

        QualityValueText.Text = RoundQuality().ToString();
        if (_isConverting)
        {
            return;
        }

        if (Math.Abs(e.OldValue - e.NewValue) > 0.001)
        {
            ResetCompletedItems();
        }
    }

    private void SettingRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized)
        {
            return;
        }

        UpdateOutputModeUi();
        UpdateCollisionHint();
        ResetCompletedItems();
    }

    private void SettingCheckBox_Click(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized)
        {
            return;
        }

        ResetCompletedItems();
    }

    private void OutputFolderTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsInitialized || _isConverting)
        {
            return;
        }

        ResetCompletedItems();
    }

    private void UpdateOutputModeUi()
    {
        var separate = SeparateRadio.IsChecked == true;
        OutputFolderPanel.Visibility = separate ? Visibility.Visible : Visibility.Collapsed;
        PreserveStructureCheckBox.IsEnabled = separate;

        if (separate &&
            string.IsNullOrWhiteSpace(OutputFolderTextBox.Text) &&
            !_isConverting)
        {
            OutputFolderTextBox.Text = SuggestOutputDirectory();
        }
    }

    private void UpdateCollisionHint()
    {
        CollisionHintText.Text =
            CollisionOverwriteRadio.IsChecked == true
                ? "Заменим существующие JPEG — спросим подтверждение."
                : CollisionSkipRadio.IsChecked == true
                    ? "Готовый JPEG уже есть — файл пропустим."
                    : "Конфликт имён: добавим « (1)», « (2)»…";
    }

    private string SuggestOutputDirectory()
    {
        if (_items.Count > 0)
        {
            string? common = null;
            foreach (var item in _items)
            {
                var directory = Path.GetDirectoryName(item.FullPath);
                if (string.IsNullOrEmpty(directory))
                {
                    common = null;
                    break;
                }

                common = common is null ? directory : FindCommonDirectory(common, directory);
                if (common is null)
                {
                    break;
                }
            }

            if (!string.IsNullOrEmpty(common))
            {
                var root = Path.GetPathRoot(common);
                if (!string.Equals(
                        Path.TrimEndingDirectorySeparator(common),
                        Path.TrimEndingDirectorySeparator(root ?? string.Empty),
                        StringComparison.OrdinalIgnoreCase))
                {
                    return Path.Combine(common, "JPEG");
                }
            }
        }

        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        if (!string.IsNullOrEmpty(pictures))
        {
            return Path.Combine(pictures, "Converzion");
        }

        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return Path.Combine(
            string.IsNullOrEmpty(documents) ? Environment.CurrentDirectory : documents,
            "Converzion");
    }

    private static string? FindCommonDirectory(string first, string second)
    {
        var a = Path.GetFullPath(first);
        var b = Path.GetFullPath(second);
        while (!string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
        {
            a = Path.GetDirectoryName(a);
            b = Path.GetDirectoryName(b);
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
            {
                return null;
            }
        }

        return a;
    }

    private void BrowseOutputButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isConverting)
        {
            return;
        }

        var dialog = new OpenFolderDialog
        {
            Title = "Куда сохранять JPEG",
            Multiselect = false
        };
        var current = OutputFolderTextBox.Text.Trim();
        if (current.Length > 0 && Directory.Exists(current))
        {
            dialog.InitialDirectory = current;
        }

        if (dialog.ShowDialog(this) == true)
        {
            OutputFolderTextBox.Text = dialog.FolderName;
        }
    }

    private OutputOptions BuildOutputOptions()
    {
        var separate = SeparateRadio.IsChecked == true;
        string? outputDirectory = null;
        if (separate)
        {
            outputDirectory = OutputFolderTextBox.Text.Trim();
            if (outputDirectory.Length == 0)
            {
                throw new ArgumentException(
                    "Укажите папку для сохранения или выберите «Рядом с исходниками».");
            }
        }

        var collisionPolicy =
            CollisionOverwriteRadio.IsChecked == true
                ? CollisionPolicy.Overwrite
                : CollisionSkipRadio.IsChecked == true
                    ? CollisionPolicy.Skip
                    : CollisionPolicy.Rename;

        return new OutputOptions
        {
            Mode = separate ? OutputMode.CustomFolder : OutputMode.Alongside,
            OutputDirectory = outputDirectory,
            PreserveFolderStructure = PreserveStructureCheckBox.IsChecked == true,
            CollisionPolicy = collisionPolicy
        };
    }

    private ConversionOptions BuildConversionOptions() =>
        new()
        {
            JpegQuality = RoundQuality(),
            PreserveMetadata = PreserveMetadataCheckBox.IsChecked == true
        };

    // ───────────────────────────── Конвертация ─────────────────────────────

    private async void ConvertButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isConverting)
        {
            RequestStop();
            return;
        }

        if (_isScanning || _items.Count == 0)
        {
            return;
        }

        var pendingCount = _items.Count(item => item.Status == QueueItemStatus.Pending);
        var errorCount = _items.Count(item => item.Status == QueueItemStatus.Error);
        var toProcess = pendingCount == 0 && errorCount == 0
            ? _items.ToList()
            : _items.Where(item => item.Status is QueueItemStatus.Pending or QueueItemStatus.Error).ToList();

        OutputOptions outputOptions;
        ConversionOptions conversionOptions;
        ConversionPlan plan;
        try
        {
            outputOptions = BuildOutputOptions();
            conversionOptions = BuildConversionOptions();
            if (outputOptions.Mode == OutputMode.CustomFolder)
            {
                var fullOutputDirectory = Path.GetFullPath(outputOptions.OutputDirectory!.Trim());
                Directory.CreateDirectory(fullOutputDirectory);
                outputOptions = outputOptions with { OutputDirectory = fullOutputDirectory };
            }

            var inputs = toProcess
                .Select(item => new DiscoveredInput(
                    item.FullPath,
                    item.Format,
                    item.RelativeDirectory,
                    item.SourceBytes))
                .ToList();
            plan = ConversionPlanner.Build(inputs, outputOptions);
        }
        catch (Exception ex) when (
            ex is ArgumentException
                or IOException
                or UnauthorizedAccessException
                or NotSupportedException
                or SecurityException)
        {
            MessageBox.Show(
                this,
                "Не удалось начать конвертацию.\n\n" + ex.Message,
                "Converzion",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if (outputOptions.CollisionPolicy == CollisionPolicy.Overwrite && plan.OverwriteCount > 0)
        {
            var answer = MessageBox.Show(
                this,
                $"Будут заменены существующие файлы: {plan.OverwriteCount}.\nПродолжить?",
                "Замена файлов",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No);
            if (answer != MessageBoxResult.Yes)
            {
                return;
            }
        }

        foreach (var item in toProcess)
        {
            item.ResetForRetry();
        }

        _activeItems = toProcess;
        _conversionCts = new CancellationTokenSource();
        _isConverting = true;
        _closeRequested = false;
        _runDoneCount = 0;
        _runTotal = plan.Jobs.Count;
        _runSuccessDirectory = null;
        _lastOpenFolder = null;
        SetItemRemovalEnabled(false);
        UpdateUiState();
        SetRunProgress(0, plan.Jobs.Count, "Конвертация…");
        ProgressStatusText.Foreground = UiPalette.Ink;

        var progress = new Progress<BatchProgress>(OnBatchProgress);
        try
        {
            var summary = await new BatchConverter().ConvertAsync(
                plan.Jobs,
                conversionOptions,
                progress,
                _conversionCts.Token);

            _runDoneCount = summary.Total;
            _runTotal = summary.Total;
            _lastOpenFolder = outputOptions.Mode == OutputMode.CustomFolder
                ? outputOptions.OutputDirectory
                : _runSuccessDirectory;
            if (_lastOpenFolder is not null && !Directory.Exists(_lastOpenFolder))
            {
                _lastOpenFolder = null;
            }

            var label = $"Готово: {summary.Converted} из {summary.Total}";
            if (summary.Skipped > 0)
            {
                label += $" · пропущено: {summary.Skipped}";
            }

            if (summary.Failed > 0)
            {
                label += $" · ошибок: {summary.Failed}";
            }

            SetRunProgress(summary.Total, summary.Total, label);
            ProgressStatusText.Foreground = summary.Failed > 0
                ? UiPalette.Error
                : summary.Converted > 0
                    ? UiPalette.Success
                    : UiPalette.Muted;
        }
        catch (OperationCanceledException)
        {
            foreach (var item in _activeItems)
            {
                if (item.Status == QueueItemStatus.Processing)
                {
                    item.ResetForRetry();
                }
            }

            var total = Math.Max(1, _runTotal);
            var done = Math.Clamp(_runDoneCount, 0, total);
            SetRunProgress(done, total, $"Остановлено: обработано {done} из {total}");
            ProgressStatusText.Foreground = UiPalette.Ink;
        }
        catch (Exception ex)
        {
            foreach (var item in _activeItems)
            {
                if (item.Status == QueueItemStatus.Processing)
                {
                    item.ResetForRetry();
                }
            }

            var total = Math.Max(1, _runTotal);
            var done = Math.Clamp(_runDoneCount, 0, total);
            SetRunProgress(done, total, "Не удалось завершить запуск");
            ProgressStatusText.Foreground = UiPalette.Error;
            MessageBox.Show(
                this,
                "Не удалось завершить запуск конвертации.\n\n" + ex.Message,
                "Converzion",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            _isConverting = false;
            var cancellation = _conversionCts;
            _conversionCts = null;
            cancellation?.Dispose();
            _activeItems = new List<QueueItem>();
            SetItemRemovalEnabled(true);
            UpdateUiState();

            if (_closeRequested)
            {
                _closeRequested = false;
                Close();
            }
        }
    }

    private void RequestStop()
    {
        if (!_isConverting ||
            _conversionCts is null ||
            _conversionCts.IsCancellationRequested)
        {
            return;
        }

        _conversionCts.Cancel();
        ConvertButton.IsEnabled = false;
        ConvertButton.Content = "Останавливаем…";
        ProgressStatusText.Text = "Останавливаем после текущих файлов…";
        ProgressStatusText.ToolTip = ProgressStatusText.Text;
    }

    private void OnBatchProgress(BatchProgress progress)
    {
        if (!_isConverting || progress.Index < 0 || progress.Index >= _activeItems.Count)
        {
            return;
        }

        var item = _activeItems[progress.Index];
        switch (progress.State)
        {
            case BatchItemState.Started:
                item.SetProcessing();
                return;
            case BatchItemState.Converted:
                item.SetConverted(progress);
                _runSuccessDirectory = Path.GetDirectoryName(progress.OutputPath!);
                break;
            case BatchItemState.Skipped:
                item.SetSkipped(progress);
                break;
            case BatchItemState.Failed:
                item.SetFailed(progress);
                break;
        }

        _runDoneCount = Math.Max(_runDoneCount, progress.DoneCount);
        _runTotal = progress.TotalCount;
        var label = _conversionCts?.IsCancellationRequested == true
            ? "Останавливаем после текущих файлов…"
            : "Конвертация…";
        SetRunProgress(_runDoneCount, progress.TotalCount, label);
    }

    private void ResetCompletedItems()
    {
        if (_isConverting)
        {
            return;
        }

        var changed = false;
        foreach (var item in _items)
        {
            if (item.Status is QueueItemStatus.Done or QueueItemStatus.Skipped or QueueItemStatus.Error)
            {
                item.ResetForRetry();
                changed = true;
            }
        }

        if (changed)
        {
            SetRunIdleStatus();
        }

        UpdateUiState();
    }

    private void SetRunIdleStatus()
    {
        ProgressStatusText.Foreground = UiPalette.Ink;
        SetRunProgress(0, Math.Max(1, _items.Count), _items.Count == 0 ? "Готово к работе" : "Ожидает запуска");
    }

    private void SetRunProgress(int done, int total, string label)
    {
        var safeTotal = Math.Max(1, total);
        var safeDone = Math.Clamp(done, 0, safeTotal);
        RunProgressBar.Maximum = safeTotal;
        RunProgressBar.Value = safeDone;
        var percent = total <= 0 ? 0 : (int)Math.Round(100d * safeDone / safeTotal);
        ProgressPercentText.Text = $"{percent}%";
        ProgressStatusText.Text = label;
        ProgressStatusText.ToolTip = total > 0
            ? $"{label}{Environment.NewLine}Обработано: {safeDone} из {total}"
            : label;
    }

    private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
    {
        if (_lastOpenFolder is null || !Directory.Exists(_lastOpenFolder))
        {
            return;
        }

        try
        {
            FolderLauncher.Open(_lastOpenFolder);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                this,
                "Не удалось открыть папку.\n\n" + ex.Message,
                "Converzion",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    // ───────────────────────────── Состояние интерфейса ─────────────────────────────

    private void UpdateUiState()
    {
        if (EmptyState is null)
        {
            return;
        }

        var busy = _isConverting || _isScanning;
        EmptyState.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        QueueCountText.Text = UiText.FileCount(_items.Count);
        AddFilesButton.IsEnabled = !busy;
        AddFolderButton.IsEnabled = !busy;
        ClearButton.IsEnabled = _items.Count > 0 && !busy;
        SettingsScroll.IsEnabled = !_isConverting;
        UpdatePrimaryActionState();

        var canOpen = !_isConverting &&
                      _lastOpenFolder is not null &&
                      Directory.Exists(_lastOpenFolder);
        OpenFolderButton.IsEnabled = canOpen;
        OpenFolderButton.ToolTip = canOpen ? _lastOpenFolder : null;
    }

    private void UpdatePrimaryActionState()
    {
        if (_isConverting)
        {
            ConvertButton.Content = "Остановить";
            ConvertButton.IsEnabled = true;
            ConvertButton.ToolTip = "Остановить после завершения текущих файлов";
            return;
        }

        var pending = 0;
        var errors = 0;
        foreach (var item in _items)
        {
            if (item.Status == QueueItemStatus.Pending)
            {
                pending++;
            }
            else if (item.Status == QueueItemStatus.Error)
            {
                errors++;
            }
        }

        var eligible = pending + errors;
        if (_items.Count == 0)
        {
            ConvertButton.Content = "Конвертировать";
            ConvertButton.IsEnabled = false;
            ConvertButton.ToolTip = "Добавьте файлы WEBP или HEIC";
        }
        else if (eligible > 0)
        {
            ConvertButton.IsEnabled = !_isScanning;
            ConvertButton.Content =
                pending == 0
                    ? $"Повторить ошибки ({errors})"
                    : pending + errors == _items.Count
                        ? $"Конвертировать ({eligible})"
                        : $"Конвертировать оставшиеся ({eligible})";
            ConvertButton.ToolTip = $"Будет обработано файлов: {eligible}";
        }
        else
        {
            ConvertButton.IsEnabled = !_isScanning;
            ConvertButton.Content = "Конвертировать заново";
            ConvertButton.ToolTip = "Обработать всю очередь ещё раз с текущими параметрами";
        }
    }

    private void SetItemRemovalEnabled(bool enabled)
    {
        foreach (var item in _items)
        {
            item.CanRemove = enabled;
        }
    }

    private void SetScanStatus(string text, Brush dotBrush, string? tooltip = null)
    {
        ScanStatusDot.Fill = dotBrush;
        ScanStatusText.Text = text;
        ScanStatusText.ToolTip = tooltip;
        ScanStatusText.Foreground = ReferenceEquals(dotBrush, UiPalette.Error)
            ? UiPalette.Error
            : UiPalette.Muted;
    }
}
