using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Converzion.App.Models;
using Converzion.App.Presentation;
using Converzion.Core;
using WpfApp = Converzion.App.App;
using WpfMainWindow = Converzion.App.MainWindow;

namespace Converzion.App.Diagnostics;

/// <summary>
/// Headless-проверка WPF-интерфейса: создаёт окно, добавляет файлы, нажимает
/// кнопки и рендерит снимки через RenderTargetBitmap (без реального рабочего стола).
/// </summary>
internal static class UiSmokeTest
{
    private const BindingFlags PrivateInstance =
        BindingFlags.Instance | BindingFlags.NonPublic;

    private static string _samplesDirectory = string.Empty;

    public static int Run(string screenshotDirectory, string? samplesDirectory = null)
    {
        screenshotDirectory = Path.GetFullPath(screenshotDirectory);
        _samplesDirectory = Path.GetFullPath(
            samplesDirectory ?? Path.Combine(AppContext.BaseDirectory, "Samples"));
        Directory.CreateDirectory(screenshotDirectory);
        var originalOutput = Console.Out;
        var originalError = Console.Error;
        using var logWriter = new StreamWriter(
            Path.Combine(screenshotDirectory, "ui-smoke-result.txt"),
            append: false,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: true))
        {
            AutoFlush = true
        };
        var tee = new TeeTextWriter(originalOutput, logWriter);
        Console.SetOut(tee);
        Console.SetError(tee);

        try
        {
            return RunCore(screenshotDirectory);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("UI-тест не пройден:");
            Console.Error.WriteLine(ex);
            return 1;
        }
        finally
        {
            Console.SetOut(originalOutput);
            Console.SetError(originalError);
        }
    }

    private static int RunCore(string screenshotDirectory)
    {

        var workspace = Path.Combine(
            Path.GetTempPath(),
            "ConverzionUiTests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workspace);

        try
        {
            var settingsPath = Path.Combine(workspace, "ui-settings.json");
            File.WriteAllText(settingsPath, "{\"theme\":\"light\"}");
            Environment.SetEnvironmentVariable("CONVERZION_SETTINGS_PATH", settingsPath);

            SynchronizationContext.SetSynchronizationContext(
                new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));

            var app = new WpfApp();
            app.InitializeComponent();
            var window = new WpfMainWindow();
            Console.WriteLine("  OK   XAML и ресурсы загружены, окно создано");

            var subtitle = Name<TextBlock>(window, "HeaderSubtitleText");
            var subtitleText = new System.Windows.Documents.TextRange(
                subtitle.ContentStart,
                subtitle.ContentEnd).Text;
            True(
                subtitleText.Contains("vibecoded by iNQoast", StringComparison.Ordinal),
                "В подзаголовке окна нет данных производителя.");
            var versionInfo = FileVersionInfo.GetVersionInfo(
                Environment.ProcessPath
                ?? throw new InvalidOperationException("Не удалось определить путь к исполняемому файлу."));
            Equal("vibecoded by iNQoast", versionInfo.CompanyName, "Компания в метаданных EXE");
            True(
                (versionInfo.FileDescription ?? string.Empty).Contains("Converzion", StringComparison.Ordinal),
                "Описание файла в метаданных EXE не заполнено.");
            True(
                (versionInfo.LegalCopyright ?? string.Empty).Contains("iNQoast", StringComparison.Ordinal),
                "Copyright в метаданных EXE не заполнен.");
            Console.WriteLine("  OK   Производитель vibecoded by iNQoast в интерфейсе и метаданных EXE");

            var root = (Grid)window.Content;
            root.SetResourceReference(Panel.BackgroundProperty, "WindowBackgroundBrush");

            var toggle = Name<ToggleButton>(window, "ThemeToggleButton");
            True(toggle.IsChecked != true, "По умолчанию в тесте должна быть светлая тема.");
            Equal(Color.FromRgb(0xF4, 0xF2, 0xED), ColorOf(window.Background), "Фон светлой темы");
            RenderSnapshot(window, 1180, 860, Path.Combine(screenshotDirectory, "01-empty.png"));

            // Переключение тем должно менять DynamicResource-кисти, цвета строк и сохраняться в настройках.
            toggle.IsChecked = true;
            True(ThemeManager.Current == AppTheme.Dark, "ThemeManager не переключился на тёмную тему.");
            Equal(Color.FromRgb(0x11, 0x14, 0x19), ColorOf(window.Background), "Фон тёмной темы");
            Equal(
                Color.FromRgb(0x1A, 0x1F, 0x26),
                ColorOf(window.FindResource("CardBrush") as Brush),
                "Цвет карточек тёмной темы");
            Equal(
                Color.FromRgb(0x1A, 0x1F, 0x26),
                ColorOf(Name<Border>(window, "DropZone").Background),
                "Фон зоны перетаскивания в тёмной теме");
            Equal("Включить светлую тему", toggle.ToolTip?.ToString(), "Подсказка переключателя в тёмной теме");
            True(
                File.ReadAllText(settingsPath).Contains("\"dark\"", StringComparison.Ordinal),
                "Выбор тёмной темы не сохранился в файл настроек.");
            True(
                ThemeSettingsStore.Load() == AppTheme.Dark,
                "Сохранённая тёмная тема не читается из файла настроек.");
            RenderSnapshot(window, 1180, 860, Path.Combine(screenshotDirectory, "01-empty-dark.png"));

            toggle.IsChecked = false;
            True(ThemeManager.Current == AppTheme.Light, "ThemeManager не вернулся к светлой теме.");
            Equal(Color.FromRgb(0xF4, 0xF2, 0xED), ColorOf(window.Background), "Фон после возврата к светлой теме");
            True(
                File.ReadAllText(settingsPath).Contains("\"light\"", StringComparison.Ordinal),
                "Выбор светлой темы не сохранился в файл настроек.");
            True(
                ThemeSettingsStore.Load() == AppTheme.Light,
                "Сохранённая светлая тема не читается из файла настроек.");
            Console.WriteLine("  OK   Светлая и тёмная темы переключаются и сохраняются");

            // Исправление ошибки «Не удалось открыть папку»: запускаем explorer.exe,
            // а не пытаемся выполнить сам каталог через ShellExecute.
            var launcherFolder = Path.Combine(workspace, "папка с пробелами", "JPEG");
            Directory.CreateDirectory(launcherFolder);
            var launcherInfo = FolderLauncher.CreateStartInfo(launcherFolder);
            True(!launcherInfo.UseShellExecute, "Папка должна открываться через явный запуск explorer.exe.");
            True(
                string.Equals(Path.GetFileName(launcherInfo.FileName), "explorer.exe", StringComparison.OrdinalIgnoreCase),
                "FolderLauncher должен запускать explorer.exe.");
            Equal(1, launcherInfo.ArgumentList.Count, "Число аргументов explorer.exe");
            Equal(launcherFolder, launcherInfo.ArgumentList[0], "Путь, передаваемый explorer.exe");
            Console.WriteLine("  OK   Открытие папки запускает explorer.exe с путём в аргументах");

            var inputRoot = Path.Combine(workspace, "input", "top");
            Directory.CreateDirectory(Path.Combine(inputRoot, "nested"));
            File.Copy(Sample("simple.webp"), Path.Combine(inputRoot, "simple.webp"));
            File.Copy(Sample("transparent.webp"), Path.Combine(inputRoot, "transparent.webp"));
            // WEBP с намеренно неверным расширением .heic: должен определиться как WEBP.
            File.Copy(Sample("simple.webp"), Path.Combine(inputRoot, "misnamed.heic"));
            File.WriteAllText(Path.Combine(inputRoot, "notes.webp"), "Это текстовый файл, а не картинка.");
            File.Copy(Sample("photo.heic"), Path.Combine(inputRoot, "nested", "photo.heic"));
            File.Copy(Sample("transparent.webp"), Path.Combine(inputRoot, "nested", "no-extension"));

            // 1. Добавление папки: рекурсия включена, формат определяется по содержимому.
            WaitTask((Task)Invoke(window, "AddPathsAsync", new object[] { new[] { inputRoot } })!);
            var items = Items(window);
            Equal(5, items.Count, "Количество найденных файлов");
            Equal(4, items.Count(item => item.Format == SourceImageFormat.WebP), "Количество WEBP");
            Equal(1, items.Count(item => item.Format == SourceImageFormat.Heic), "Количество HEIC");
            Equal("5 файлов", Name<TextBlock>(window, "QueueCountText").Text, "Счётчик очереди");
            True(
                Name<TextBlock>(window, "ScanStatusText").Text.Contains("не WEBP/HEIC: 1", StringComparison.Ordinal),
                "Сводка сканирования не содержит число неподдерживаемых файлов.");
            True(
                items.Single(item => item.FileName == "misnamed.heic").Format == SourceImageFormat.WebP,
                "Файл misnamed.heic должен иметь формат WEBP.");
            Equal(
                "nested",
                items.Single(item => item.FileName == "photo.heic").RelativeDirectory,
                "Относительная папка вложенного файла");
            Equal(
                "Конвертировать (5)",
                Name<Button>(window, "ConvertButton").Content?.ToString(),
                "Надпись основной кнопки после добавления");
            True(Name<Button>(window, "ClearButton").IsEnabled, "Кнопка «Очистить» должна быть активна.");
            RenderSnapshot(window, 1180, 860, Path.Combine(screenshotDirectory, "02-queue.png"));
            Console.WriteLine("  OK   Добавление папки, автоопределение и состояние очереди");

            // 2. Первый запуск: результат рядом с исходниками, в подпапках JPEG.
            Invoke(window, "ConvertButton_Click", Name<Button>(window, "ConvertButton"), new RoutedEventArgs(Button.ClickEvent));
            WaitUntil(
                () => !GetField<bool>(window, "_isConverting") &&
                      items.All(item => item.Status == QueueItemStatus.Done),
                120_000,
                "завершение первой конвертации");
            True(File.Exists(Path.Combine(inputRoot, "JPEG", "simple.jpeg")), "Нет JPEG для simple.webp.");
            True(File.Exists(Path.Combine(inputRoot, "JPEG", "misnamed.jpeg")), "Нет JPEG для misnamed.heic.");
            True(File.Exists(Path.Combine(inputRoot, "JPEG", "transparent.jpeg")), "Нет JPEG для transparent.webp.");
            True(File.Exists(Path.Combine(inputRoot, "nested", "JPEG", "photo.jpeg")), "Нет JPEG для photo.heic.");
            True(File.Exists(Path.Combine(inputRoot, "nested", "JPEG", "no-extension.jpeg")), "Нет JPEG для no-extension.");
            True(IsJpeg(Path.Combine(inputRoot, "JPEG", "misnamed.jpeg")), "misnamed.jpeg не является JPEG.");
            Equal("Готово: 5 из 5", Name<TextBlock>(window, "ProgressStatusText").Text, "Итог первого запуска");
            Equal("100%", Name<TextBlock>(window, "ProgressPercentText").Text, "Процент первого запуска");
            Equal(
                "Конвертировать заново",
                Name<Button>(window, "ConvertButton").Content?.ToString(),
                "Надпись основной кнопки после первого запуска");
            True(Name<Button>(window, "OpenFolderButton").IsEnabled, "Кнопка открытия папки должна быть активна.");
            RenderSnapshot(window, 1180, 860, Path.Combine(screenshotDirectory, "03-done.png"));
            Console.WriteLine("  OK   Первый запуск из интерфейса: 5 JPEG в подпапках JPEG");

            // 3. Отдельная папка: переключатель, структура папок и сброс статусов.
            Name<RadioButton>(window, "SeparateRadio").IsChecked = true;
            Equal(
                Visibility.Visible,
                Name<Grid>(window, "OutputFolderPanel").Visibility,
                "Видимость поля отдельной папки");
            True(Name<CheckBox>(window, "PreserveStructureCheckBox").IsEnabled, "Структура папок должна быть доступна.");
            True(
                Name<TextBox>(window, "OutputFolderTextBox").Text.Length > 0,
                "Путь отдельной папки не предложен автоматически.");
            True(items.All(item => item.Status == QueueItemStatus.Pending), "Смена настроек должна сбросить статусы.");

            var outputRoot = Path.Combine(workspace, "separate-output");
            Name<TextBox>(window, "OutputFolderTextBox").Text = outputRoot;
            Equal(
                "Конвертировать (5)",
                Name<Button>(window, "ConvertButton").Content?.ToString(),
                "Надпись кнопки после смены папки");
            Invoke(window, "ConvertButton_Click", Name<Button>(window, "ConvertButton"), new RoutedEventArgs(Button.ClickEvent));
            WaitUntil(
                () => !GetField<bool>(window, "_isConverting") &&
                      items.All(item => item.Status == QueueItemStatus.Done),
                120_000,
                "завершение конвертации в отдельную папку");

            foreach (var name in new[] { "misnamed.jpeg", "simple.jpeg", "transparent.jpeg" })
            {
                True(File.Exists(Path.Combine(outputRoot, name)), $"Нет {name} в отдельной папке.");
            }

            True(File.Exists(Path.Combine(outputRoot, "nested", "photo.jpeg")), "Не сохранена структура: nested/photo.jpeg.");
            True(File.Exists(Path.Combine(outputRoot, "nested", "no-extension.jpeg")), "Не сохранена структура: nested/no-extension.jpeg.");
            Equal("Готово: 5 из 5", Name<TextBlock>(window, "ProgressStatusText").Text, "Итог второго запуска");
            RenderSnapshot(window, 1180, 860, Path.Combine(screenshotDirectory, "04-separate-done.png"));
            Console.WriteLine("  OK   Второй запуск: отдельная папка и сохранённая структура");

            // Тёмная тема с заполненной очередью: проверяем цвета бейджей и статусов,
            // которые вычисляются в коде, а не задаются только ресурсами XAML.
            toggle.IsChecked = true;
            Equal(Color.FromRgb(0x11, 0x14, 0x19), ColorOf(window.Background), "Фон тёмной темы с очередью");
            Equal(
                Color.FromRgb(0x17, 0x32, 0x47),
                ColorOf(items[0].FormatBackground),
                "Фон бейджа WEBP в тёмной теме");
            Equal(
                Color.FromRgb(0x17, 0x39, 0x2E),
                ColorOf(items[0].StatusBackground),
                "Фон статуса «Готово» в тёмной теме");
            Equal(
                Color.FromRgb(0x75, 0xD6, 0xAD),
                ColorOf(items[0].StatusForeground),
                "Текст статуса «Готово» в тёмной теме");
            Equal(
                Color.FromRgb(0x1A, 0x1F, 0x26),
                ColorOf(Name<Border>(window, "DropZone").Background),
                "Фон зоны перетаскивания в тёмной теме с очередью");
            RenderSnapshot(window, 1180, 860, Path.Combine(screenshotDirectory, "06-separate-done-dark.png"));

            toggle.IsChecked = false;
            Equal(
                Color.FromRgb(0xE3, 0xF1, 0xFC),
                ColorOf(items[0].FormatBackground),
                "Фон бейджа WEBP после возврата к светлой теме");
            Equal(
                Color.FromRgb(0xE5, 0xF4, 0xED),
                ColorOf(items[0].StatusBackground),
                "Фон статуса «Готово» после возврата к светлой теме");
            Console.WriteLine("  OK   Тёмная тема: строки очереди, бейджи и статусы перекрашиваются");

            // 4. Политика «Пропустить»: при повторном запуске все готовые файлы уже есть.
            Name<RadioButton>(window, "CollisionSkipRadio").IsChecked = true;
            True(
                Name<TextBlock>(window, "CollisionHintText").Text.Contains("пропуст", StringComparison.OrdinalIgnoreCase),
                "Подсказка политики «Пропустить» не обновилась.");
            True(items.All(item => item.Status == QueueItemStatus.Pending), "Смена политики должна сбросить статусы.");
            Invoke(window, "ConvertButton_Click", Name<Button>(window, "ConvertButton"), new RoutedEventArgs(Button.ClickEvent));
            WaitUntil(
                () => !GetField<bool>(window, "_isConverting") &&
                      items.All(item => item.Status == QueueItemStatus.Skipped),
                120_000,
                "завершение запуска с пропуском");
            Equal("Готово: 0 из 5 · пропущено: 5", Name<TextBlock>(window, "ProgressStatusText").Text, "Итог запуска с пропусками");
            Equal("100%", Name<TextBlock>(window, "ProgressPercentText").Text, "Процент запуска с пропусками");
            RenderSnapshot(window, 1180, 860, Path.Combine(screenshotDirectory, "05-skipped.png"));
            Console.WriteLine("  OK   Политика «Пропустить» и финальные статусы");

            // 5. Ползунок качества сбрасывает завершённые статусы, «Очистить» очищает очередь.
            Name<Slider>(window, "QualitySlider").Value = 80;
            Equal("80", Name<TextBlock>(window, "QualityValueText").Text, "Значение качества");
            True(items.All(item => item.Status == QueueItemStatus.Pending), "Изменение качества должно сбросить статусы.");
            Equal("Ожидает запуска", Name<TextBlock>(window, "ProgressStatusText").Text, "Статус после сброса");
            Invoke(window, "ClearButton_Click", Name<Button>(window, "ClearButton"), new RoutedEventArgs(Button.ClickEvent));
            Equal(0, Items(window).Count, "Очередь после очистки");
            Equal(Visibility.Visible, Name<StackPanel>(window, "EmptyState").Visibility, "Пустое состояние после очистки");
            True(!Name<Button>(window, "ConvertButton").IsEnabled, "Кнопка конвертации должна отключиться для пустой очереди.");
            Console.WriteLine("  OK   Ползунок качества, сброс статусов и очистка очереди");

            window.Close();
            Console.WriteLine("Все UI-проверки пройдены.");
            return 0;
        }
        finally
        {
            try
            {
                if (Directory.Exists(workspace))
                {
                    Directory.Delete(workspace, recursive: true);
                }
            }
            catch (IOException)
            {
                // Временная папка не должна скрывать результат проверки.
            }
            catch (UnauthorizedAccessException)
            {
                // См. выше.
            }
        }
    }

    private sealed class TeeTextWriter(TextWriter first, TextWriter second) : TextWriter
    {
        public override Encoding Encoding => first.Encoding;

        public override void Write(char value)
        {
            first.Write(value);
            second.Write(value);
        }

        public override void Write(string? value)
        {
            first.Write(value);
            second.Write(value);
        }

        public override void WriteLine(string? value)
        {
            first.WriteLine(value);
            second.WriteLine(value);
        }

        public override void Flush()
        {
            first.Flush();
            second.Flush();
        }
    }

    private static string Sample(string name) =>
        Path.Combine(
            _samplesDirectory,
            name.EndsWith(".heic", StringComparison.OrdinalIgnoreCase) ? "heic" : "webp",
            name);

    private static T Name<T>(FrameworkElement element, string name) where T : class =>
        element.FindName(name) as T
        ?? throw new InvalidOperationException($"Не найден элемент «{name}» типа {typeof(T).Name}.");

    private static List<QueueItem> Items(WpfMainWindow window) =>
        ((IEnumerable)GetField<object>(window, "_items")).Cast<QueueItem>().ToList();

    private static T GetField<T>(WpfMainWindow window, string name) =>
        (T)(typeof(WpfMainWindow).GetField(name, PrivateInstance)?.GetValue(window)
            ?? throw new InvalidOperationException($"Не найдено поле {name}."));

    private static object? Invoke(WpfMainWindow window, string name, params object[] arguments)
    {
        var method = typeof(WpfMainWindow).GetMethod(name, PrivateInstance)
            ?? throw new InvalidOperationException($"Не найден метод {name}.");
        return method.Invoke(window, arguments);
    }

    private static void WaitTask(Task task, int timeoutMs = 60_000)
    {
        WaitUntil(() => task.IsCompleted, timeoutMs, "завершение асинхронной операции");
        task.GetAwaiter().GetResult();
    }

    private static void WaitUntil(Func<bool> condition, int timeoutMs, string what)
    {
        var stopwatch = Stopwatch.StartNew();
        while (!condition())
        {
            if (stopwatch.ElapsedMilliseconds > timeoutMs)
            {
                throw new TimeoutException($"Не дождались: {what}.");
            }

            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer(
                DispatcherPriority.Background,
                Dispatcher.CurrentDispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(15)
            };
            timer.Tick += (_, _) => frame.Continue = false;
            timer.Start();
            Dispatcher.PushFrame(frame);
            timer.Stop();
        }
    }

    private static void RenderSnapshot(WpfMainWindow window, int width, int height, string path)
    {
        var root = (FrameworkElement)window.Content;
        root.Measure(new Size(width, height));
        root.Arrange(new Rect(0, 0, width, height));
        root.UpdateLayout();

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
        if (window.FindName("SettingsScroll") is ScrollViewer scroll)
        {
            Console.WriteLine(
                $"       {Path.GetFileName(path)}: настройки — контент {scroll.ExtentHeight:0.#}, " +
                $"видимая область {scroll.ViewportHeight:0.#}, прокрутка {scroll.ScrollableHeight:0.#}");
            True(
                scroll.ScrollableHeight <= 24,
                $"Настройки переполняют окно 1180×860 больше чем на 24 px " +
                $"({scroll.ScrollableHeight:0.#} px): даже запасной шрифт не должен ломать компоновку.");
        }
    }

    private static bool IsJpeg(string path)
    {
        using var stream = File.OpenRead(path);
        Span<byte> signature = stackalloc byte[3];
        return stream.Read(signature) == 3 &&
               signature[0] == 0xFF &&
               signature[1] == 0xD8 &&
               signature[2] == 0xFF;
    }

    private static Color ColorOf(Brush? brush) =>
        (brush as SolidColorBrush)?.Color
        ?? throw new InvalidOperationException("Ожидалась SolidColorBrush, получен другой тип кисти.");

    private static void True(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException(
                $"{what}: ожидалось «{expected}», получено «{actual}».");
        }
    }
}
