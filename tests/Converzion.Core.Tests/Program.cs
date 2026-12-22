using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;
using Converzion.Core;
using ImageMagick;

namespace Converzion.Core.Tests;

internal static class Program
{
    private static readonly List<(string Name, Func<Task> Run)> Tests = new()
    {
        ("Детектор: WEBP и HEIC по содержимому", DetectWebPAndHeicByContent),
        ("Детектор: расширение файла не учитывается", DetectIgnoresExtension),
        ("Детектор: варианты ISO BMFF brands", DetectHeicBrandVariants),
        ("Обнаружение: рекурсия, подмена расширения, дубликаты", DiscoveryRecursesAndDeduplicates),
        ("Планировщик: рядом с исходниками и структура папок", PlannerModesAndStructure),
        ("Планировщик: переименование, замена, пропуск", PlannerCollisionPolicies),
        ("Конвертация: WEBP → JPEG", ConvertWebP),
        ("Конвертация: прозрачность заливается белым", ConvertTransparencyToWhite),
        ("Конвертация: HEIC → JPEG", ConvertHeic),
        ("Конвертация: EXIF-ориентация и удаление метаданных", ConvertOrientationAndMetadata),
        ("Конвертация: цветовой ICC-профиль сохраняется", ConvertKeepsIccProfile),
        ("Конвертация: кириллица и пробелы в пути", ConvertCyrillicPath),
        ("Конвертация: качество влияет на размер файла", QualityAffectsSize),
        ("Пакет: успех, ошибка и пропуск в одном запуске", BatchMixedResults),
        ("Пакет: замена существующего результата", BatchOverwrite),
        ("Пакет: отмена до запуска", BatchCancellation)
    };

    public static async Task<int> Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.WriteLine("Converzion.Core — тесты");
        Console.WriteLine(new string('─', 64));

        var failed = 0;
        foreach (var (name, run) in Tests)
        {
            var stopwatch = Stopwatch.StartNew();
            try
            {
                await run();
                stopwatch.Stop();
                Console.WriteLine($"  OK   {name} ({stopwatch.ElapsedMilliseconds} мс)");
            }
            catch (Exception ex)
            {
                failed++;
                stopwatch.Stop();
                Console.WriteLine($"  FAIL {name} ({stopwatch.ElapsedMilliseconds} мс)");
                Console.WriteLine(Indent(ex.ToString()));
            }
        }

        Console.WriteLine(new string('─', 64));
        Console.WriteLine(
            failed == 0
                ? $"Все тесты пройдены: {Tests.Count}."
                : $"Провалено тестов: {failed} из {Tests.Count}.");
        return failed == 0 ? 0 : 1;
    }

    private static string Fixture(string name) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    private static async Task DetectWebPAndHeicByContent()
    {
        var webp = await File.ReadAllBytesAsync(Fixture("simple.webp"));
        var heic = await File.ReadAllBytesAsync(Fixture("photo.heic"));
        var text = await File.ReadAllBytesAsync(Fixture("not-image.webp"));

        Equal(SourceImageFormat.WebP, ImageFormatDetector.Detect(webp));
        Equal(SourceImageFormat.Heic, ImageFormatDetector.Detect(heic));
        Equal(SourceImageFormat.WebP, ImageFormatDetector.DetectFile(Fixture("simple.webp")));
        Equal(SourceImageFormat.Heic, ImageFormatDetector.DetectFile(Fixture("photo.heic")));
        Equal(null, ImageFormatDetector.Detect(text));
        Equal(null, ImageFormatDetector.Detect(ReadOnlySpan<byte>.Empty));
        Equal(null, ImageFormatDetector.Detect("RIFF....WAVEfmt "u8));
        Equal(null, ImageFormatDetector.DetectFile(Fixture("not-image.webp")));
    }

    private static Task DetectIgnoresExtension()
    {
        using var temp = new TempWorkspace();
        var webpAsHeic = Path.Combine(temp.Root, "на-самом-деле-webp.heic");
        var heicAsWebp = Path.Combine(temp.Root, "на-самом-деле-heic.webp");
        File.Copy(Fixture("simple.webp"), webpAsHeic);
        File.Copy(Fixture("photo.heic"), heicAsWebp);

        Equal(SourceImageFormat.WebP, ImageFormatDetector.DetectFile(webpAsHeic));
        Equal(SourceImageFormat.Heic, ImageFormatDetector.DetectFile(heicAsWebp));
        return Task.CompletedTask;
    }

    private static Task DetectHeicBrandVariants()
    {
        Equal(SourceImageFormat.Heic, ImageFormatDetector.Detect(Ftyp("heic")));
        Equal(SourceImageFormat.Heic, ImageFormatDetector.Detect(Ftyp("mif1", "mif1", "heic", "hevc")));
        Equal(SourceImageFormat.Heic, ImageFormatDetector.Detect(Ftyp("mif1", "heix")));
        Equal(null, ImageFormatDetector.Detect(Ftyp("avif", "avif", "mif1", "miaf")));
        Equal(null, ImageFormatDetector.Detect(Ftyp("mif1", "avif", "miaf")));
        Equal(null, ImageFormatDetector.Detect(Ftyp("mif1")));

        // Перед ftyp может идти другой box верхнего уровня (например, free).
        var freeBox = new byte[] { 0, 0, 0, 8, (byte)'f', (byte)'r', (byte)'e', (byte)'e' };
        var withFree = freeBox.Concat(Ftyp("heic")).ToArray();
        Equal(SourceImageFormat.Heic, ImageFormatDetector.Detect(withFree));
        return Task.CompletedTask;
    }

    private static Task DiscoveryRecursesAndDeduplicates()
    {
        using var temp = new TempWorkspace();
        var input = Path.Combine(temp.Root, "in");
        Directory.CreateDirectory(Path.Combine(input, "sub", "deep"));

        File.Copy(Fixture("simple.webp"), Path.Combine(input, "top.webp"));
        File.Copy(Fixture("simple.webp"), Path.Combine(input, "misnamed.heic"));
        File.Copy(Fixture("not-image.webp"), Path.Combine(input, "fake.webp"));
        File.WriteAllText(Path.Combine(input, "readme.txt"), "обычный текст");
        File.Copy(Fixture("photo.heic"), Path.Combine(input, "sub", "photo.heic"));
        File.Copy(Fixture("simple.webp"), Path.Combine(input, "sub", "deep", "no-extension"));

        var flat = InputDiscovery.Discover(new[] { input }, recursive: false);
        Equal(2, flat.Files.Count);
        Equal(2, flat.UnsupportedFiles);
        True(flat.Files.All(file => file.RelativeDirectory.Length == 0));
        Equal(
            SourceImageFormat.WebP,
            flat.Files.Single(file => Path.GetFileName(file.FullPath) == "misnamed.heic").Format);

        var all = InputDiscovery.Discover(new[] { input, input }, recursive: true);
        Equal(4, all.Files.Count);
        Equal(2, all.UnsupportedFiles);
        var byName = all.Files.ToDictionary(file => Path.GetFileName(file.FullPath));
        Equal("sub", byName["photo.heic"].RelativeDirectory);
        Equal(Path.Combine("sub", "deep"), byName["no-extension"].RelativeDirectory);
        Equal(SourceImageFormat.WebP, byName["no-extension"].Format);
        Equal(SourceImageFormat.Heic, byName["photo.heic"].Format);

        var missing = InputDiscovery.Discover(
            new[] { Path.Combine(temp.Root, "нет-такой-папки") },
            recursive: true);
        Equal(0, missing.Files.Count);
        Equal(1, missing.Warnings.Count);
        return Task.CompletedTask;
    }

    private static Task PlannerModesAndStructure()
    {
        using var temp = new TempWorkspace();
        var sourceRoot = Path.Combine(temp.Root, "src");
        var first = Path.Combine(sourceRoot, "album", "a.webp");
        var second = Path.Combine(sourceRoot, "album", "nested", "b.heic");
        var inputs = new[]
        {
            new DiscoveredInput(first, SourceImageFormat.WebP, "album", 10),
            new DiscoveredInput(second, SourceImageFormat.Heic, Path.Combine("album", "nested"), 20)
        };

        var alongside = ConversionPlanner.Build(inputs, new OutputOptions
        {
            Mode = OutputMode.Alongside
        });
        Equal(Path.Combine(sourceRoot, "album", "JPEG", "a.jpeg"), alongside.Jobs[0].OutputPath);
        Equal(Path.Combine(sourceRoot, "album", "nested", "JPEG", "b.jpeg"), alongside.Jobs[1].OutputPath);
        Equal(0, alongside.SkipCount);

        var outputRoot = Path.Combine(temp.Root, "out");
        var structured = ConversionPlanner.Build(inputs, new OutputOptions
        {
            Mode = OutputMode.CustomFolder,
            OutputDirectory = outputRoot,
            PreserveFolderStructure = true
        });
        Equal(Path.Combine(outputRoot, "album", "a.jpeg"), structured.Jobs[0].OutputPath);
        Equal(Path.Combine(outputRoot, "album", "nested", "b.jpeg"), structured.Jobs[1].OutputPath);

        var flat = ConversionPlanner.Build(inputs, new OutputOptions
        {
            Mode = OutputMode.CustomFolder,
            OutputDirectory = outputRoot,
            PreserveFolderStructure = false
        });
        Equal(Path.Combine(outputRoot, "a.jpeg"), flat.Jobs[0].OutputPath);
        Equal(Path.Combine(outputRoot, "b.jpeg"), flat.Jobs[1].OutputPath);

        Throws<ArgumentException>(() => ConversionPlanner.Build(inputs, new OutputOptions
        {
            Mode = OutputMode.CustomFolder,
            OutputDirectory = "  "
        }));
        return Task.CompletedTask;
    }

    private static Task PlannerCollisionPolicies()
    {
        using var temp = new TempWorkspace();
        var sourceRoot = Path.Combine(temp.Root, "src");
        var outputRoot = Path.Combine(temp.Root, "out");
        Directory.CreateDirectory(outputRoot);
        var inputs = new[]
        {
            new DiscoveredInput(Path.Combine(sourceRoot, "one", "photo.webp"), SourceImageFormat.WebP, "", 1),
            new DiscoveredInput(Path.Combine(sourceRoot, "two", "photo.heic"), SourceImageFormat.Heic, "", 1)
        };

        OutputOptions Options(CollisionPolicy policy) => new()
        {
            Mode = OutputMode.CustomFolder,
            OutputDirectory = outputRoot,
            PreserveFolderStructure = false,
            CollisionPolicy = policy
        };

        var rename = ConversionPlanner.Build(inputs, Options(CollisionPolicy.Rename));
        Equal(Path.Combine(outputRoot, "photo.jpeg"), rename.Jobs[0].OutputPath);
        Equal(Path.Combine(outputRoot, "photo (1).jpeg"), rename.Jobs[1].OutputPath);
        True(!rename.Jobs[0].AllowOverwrite && !rename.Jobs[1].AllowOverwrite);

        File.WriteAllText(Path.Combine(outputRoot, "photo.jpeg"), "старый файл");

        var skip = ConversionPlanner.Build(inputs, Options(CollisionPolicy.Skip));
        True(skip.Jobs[0].Skip && skip.Jobs[1].Skip);
        Equal(2, skip.SkipCount);
        True(skip.Jobs.All(job => !string.IsNullOrWhiteSpace(job.SkipReason)));

        var overwrite = ConversionPlanner.Build(inputs, Options(CollisionPolicy.Overwrite));
        Equal(Path.Combine(outputRoot, "photo.jpeg"), overwrite.Jobs[0].OutputPath);
        Equal(Path.Combine(outputRoot, "photo (1).jpeg"), overwrite.Jobs[1].OutputPath);
        True(overwrite.Jobs.All(job => job.AllowOverwrite && !job.Skip));
        Equal(1, overwrite.OverwriteCount);

        File.WriteAllText(Path.Combine(outputRoot, "photo (1).jpeg"), "ещё один старый файл");
        var overwrite2 = ConversionPlanner.Build(inputs, Options(CollisionPolicy.Overwrite));
        Equal(2, overwrite2.OverwriteCount);
        Equal(Path.Combine(outputRoot, "photo (1).jpeg"), overwrite2.Jobs[1].OutputPath);

        var renameWithExisting = ConversionPlanner.Build(inputs, Options(CollisionPolicy.Rename));
        Equal(Path.Combine(outputRoot, "photo (2).jpeg"), renameWithExisting.Jobs[0].OutputPath);
        Equal(Path.Combine(outputRoot, "photo (3).jpeg"), renameWithExisting.Jobs[1].OutputPath);
        return Task.CompletedTask;
    }

    private static Task ConvertWebP()
    {
        using var temp = new TempWorkspace();
        var input = Path.Combine(temp.Root, "simple.webp");
        var outputDirectory = Path.Combine(temp.Root, "out");
        var output = Path.Combine(outputDirectory, "simple.jpeg");
        File.Copy(Fixture("simple.webp"), input);

        var outcome = ImageFileConverter.ConvertOne(
            Job(0, input, SourceImageFormat.WebP, output),
            new ConversionOptions { JpegQuality = 88 });

        True(File.Exists(output));
        Equal(output, outcome.OutputPath);
        Equal(640, outcome.Width);
        Equal(480, outcome.Height);
        True(outcome.OutputBytes > 1000);
        Equal(outcome.OutputBytes, new FileInfo(output).Length);
        var signature = File.ReadAllBytes(output).Take(3).ToArray();
        True(signature.SequenceEqual(new byte[] { 0xFF, 0xD8, 0xFF }));

        using var result = new MagickImage(output);
        Equal(MagickFormat.Jpeg, result.Format);
        Equal(640, checked((int)result.Width));
        Equal(480, checked((int)result.Height));
        Equal(1, Directory.GetFiles(outputDirectory).Length);
        return Task.CompletedTask;
    }

    private static Task ConvertTransparencyToWhite()
    {
        using var temp = new TempWorkspace();
        var input = Path.Combine(temp.Root, "transparent.webp");
        var output = Path.Combine(temp.Root, "transparent.jpeg");
        File.Copy(Fixture("transparent.webp"), input);

        ImageFileConverter.ConvertOne(
            Job(0, input, SourceImageFormat.WebP, output),
            new ConversionOptions { JpegQuality = 95 });

        using var result = new MagickImage(output);
        var corner = Pixel(result, 3, 3);
        True(corner is { R: > 242, G: > 242, B: > 242 }, $"Прозрачный фон не белый: {corner}");
        var center = Pixel(result, 160, 120);
        True(
            center is { R: > 40 and < 160, G: > 100 and < 220, B: > 180 },
            $"Центр полупрозрачной фигуры выглядит неверно: {center}");
        return Task.CompletedTask;
    }

    private static Task ConvertHeic()
    {
        using var temp = new TempWorkspace();
        var input = Path.Combine(temp.Root, "photo.heic");
        var output = Path.Combine(temp.Root, "photo.jpeg");
        File.Copy(Fixture("photo.heic"), input);

        var outcome = ImageFileConverter.ConvertOne(
            Job(0, input, SourceImageFormat.Heic, output),
            new ConversionOptions { JpegQuality = 90 });

        True(File.Exists(output));
        Equal(960, outcome.Width);
        Equal(640, outcome.Height);
        using var result = new MagickImage(output);
        Equal(MagickFormat.Jpeg, result.Format);
        Equal(960, checked((int)result.Width));
        Equal(640, checked((int)result.Height));
        // В центре исходной иллюстрации — светлая снежная вершина, а не чёрный кадр.
        var center = Pixel(result, 480, 320);
        True(center.R + center.G + center.B > 400, $"Подозрительно тёмный результат: {center}");
        return Task.CompletedTask;
    }

    private static Task ConvertOrientationAndMetadata()
    {
        using var temp = new TempWorkspace();
        var input = Path.Combine(temp.Root, "oriented.webp");
        File.Copy(Fixture("oriented.webp"), input);

        var strippedPath = Path.Combine(temp.Root, "stripped.jpeg");
        var strippedOutcome = ImageFileConverter.ConvertOne(
            Job(0, input, SourceImageFormat.WebP, strippedPath),
            new ConversionOptions { JpegQuality = 95, PreserveMetadata = false });
        Equal(80, strippedOutcome.Width);
        Equal(120, strippedOutcome.Height);
        using (var stripped = new MagickImage(strippedPath))
        {
            var topLeft = Pixel(stripped, 10, 10);
            var topRight = Pixel(stripped, 70, 10);
            var bottomRight = Pixel(stripped, 70, 110);
            True(topLeft is { R: > 160, G: < 120, B: < 120 }, $"Верх-лево должно быть красным: {topLeft}");
            True(topRight is { G: > 130, R: < 120, B: < 140 }, $"Маркер ориентации не переехал: {topRight}");
            True(bottomRight is { B: > 150, R: < 120 }, $"Низ-право должно быть синим: {bottomRight}");
        }

        var strippedBytes = File.ReadAllBytes(strippedPath);
        True(!ContainsAscii(strippedBytes, "Test Author"), "EXIF-автор остался в файле без метаданных.");
        True(!ContainsAscii(strippedBytes, "Converzion Test Camera"), "EXIF-камера осталась в файле без метаданных.");

        var keptPath = Path.Combine(temp.Root, "kept.jpeg");
        var keptOutcome = ImageFileConverter.ConvertOne(
            Job(0, input, SourceImageFormat.WebP, keptPath),
            new ConversionOptions { JpegQuality = 95, PreserveMetadata = true });
        Equal(80, keptOutcome.Width);
        Equal(120, keptOutcome.Height);
        var keptBytes = File.ReadAllBytes(keptPath);
        True(ContainsAscii(keptBytes, "Test Author"), "EXIF-автор не сохранился.");
        True(ContainsAscii(keptBytes, "Converzion Test Camera"), "EXIF-камера не сохранилась.");
        return Task.CompletedTask;
    }

    private static Task ConvertKeepsIccProfile()
    {
        using var temp = new TempWorkspace();
        var input = Path.Combine(temp.Root, "with-icc.webp");
        var output = Path.Combine(temp.Root, "with-icc.jpeg");
        File.Copy(Fixture("with-icc.webp"), input);

        ImageFileConverter.ConvertOne(
            Job(0, input, SourceImageFormat.WebP, output),
            new ConversionOptions { JpegQuality = 93, PreserveMetadata = false });

        using var result = new MagickImage(output);
        var profile = result.GetColorProfile();
        True(profile is not null, "ICC-профиль был удалён вместе с остальными метаданными.");
        return Task.CompletedTask;
    }

    private static Task ConvertCyrillicPath()
    {
        using var temp = new TempWorkspace();
        var input = Path.Combine(temp.Root, "Фото — отпуск (1).webp");
        var output = Path.Combine(temp.Root, "Готовые фото", "Фото — отпуск (1).jpeg");
        File.Copy(Fixture("simple.webp"), input);

        var outcome = ImageFileConverter.ConvertOne(
            Job(0, input, SourceImageFormat.WebP, output),
            new ConversionOptions { JpegQuality = 90 });

        True(File.Exists(output), "Результат с кириллическим именем не создан.");
        Equal(640, outcome.Width);
        return Task.CompletedTask;
    }

    private static Task QualityAffectsSize()
    {
        using var temp = new TempWorkspace();
        var input = Path.Combine(temp.Root, "simple.webp");
        File.Copy(Fixture("simple.webp"), input);

        var low = ImageFileConverter.ConvertOne(
            Job(0, input, SourceImageFormat.WebP, Path.Combine(temp.Root, "low.jpeg")),
            new ConversionOptions { JpegQuality = 20 });
        var high = ImageFileConverter.ConvertOne(
            Job(0, input, SourceImageFormat.WebP, Path.Combine(temp.Root, "high.jpeg")),
            new ConversionOptions { JpegQuality = 96 });

        True(high.OutputBytes > low.OutputBytes, "JPEG высокого качества оказался не больше низкокачественного.");
        return Task.CompletedTask;
    }

    private static async Task BatchMixedResults()
    {
        using var temp = new TempWorkspace();
        var outputDirectory = Path.Combine(temp.Root, "out");
        Directory.CreateDirectory(outputDirectory);
        var simple = Path.Combine(temp.Root, "simple.webp");
        var transparent = Path.Combine(temp.Root, "transparent.webp");
        var corrupt = Path.Combine(temp.Root, "corrupt.webp");
        File.Copy(Fixture("simple.webp"), simple);
        File.Copy(Fixture("transparent.webp"), transparent);
        File.Copy(Fixture("not-image.webp"), corrupt);

        var jobs = new[]
        {
            Job(0, simple, SourceImageFormat.WebP, Path.Combine(outputDirectory, "good-1.jpeg")),
            Job(1, corrupt, SourceImageFormat.WebP, Path.Combine(outputDirectory, "bad.jpeg")),
            Job(2, transparent, SourceImageFormat.WebP, Path.Combine(outputDirectory, "good-2.jpeg")),
            new ConversionJob(
                3,
                Path.Combine(temp.Root, "missing.webp"),
                SourceImageFormat.WebP,
                0,
                Path.Combine(outputDirectory, "skipped.jpeg"),
                Skip: true,
                AllowOverwrite: false,
                SkipReason: "Файл уже существует.")
        };

        var events = new List<BatchProgress>();
        var gate = new object();
        var progress = new CallbackProgress<BatchProgress>(item =>
        {
            lock (gate)
            {
                events.Add(item);
            }
        });

        var summary = await new BatchConverter().ConvertAsync(
            jobs,
            new ConversionOptions { MaxDegreeOfParallelism = 2 },
            progress);

        Equal(4, summary.Total);
        Equal(2, summary.Converted);
        Equal(1, summary.Skipped);
        Equal(1, summary.Failed);
        True(File.Exists(jobs[0].OutputPath));
        True(File.Exists(jobs[2].OutputPath));
        True(!File.Exists(jobs[1].OutputPath));
        True(!File.Exists(jobs[3].OutputPath));
        Equal(0, Directory.GetFiles(outputDirectory, ".converzion-*").Length);

        Equal(4, events.Count(item => item.State is BatchItemState.Converted or BatchItemState.Skipped or BatchItemState.Failed));
        Equal(4, events.Max(item => item.DoneCount));
        var failed = events.Single(item => item.State == BatchItemState.Failed);
        Equal(1, failed.Index);
        True(failed.Message?.Contains("декодировать", StringComparison.OrdinalIgnoreCase) == true);
        True(!string.IsNullOrWhiteSpace(failed.ErrorDetail));
        var skipped = events.Single(item => item.State == BatchItemState.Skipped);
        Equal("Файл уже существует.", skipped.Message);
        True(events.Any(item => item.Index == 0 && item.State == BatchItemState.Started));
        True(events.Any(item => item.Index == 0 && item.OutputBytes > 0 && item.PixelWidth == 640));
    }

    private static async Task BatchOverwrite()
    {
        using var temp = new TempWorkspace();
        var input = Path.Combine(temp.Root, "simple.webp");
        var output = Path.Combine(temp.Root, "simple.jpeg");
        File.Copy(Fixture("simple.webp"), input);
        File.WriteAllText(output, "старое содержимое");

        var job = new ConversionJob(
            0,
            input,
            SourceImageFormat.WebP,
            new FileInfo(input).Length,
            output,
            Skip: false,
            AllowOverwrite: true);
        var summary = await new BatchConverter().ConvertAsync(
            new[] { job },
            new ConversionOptions());

        Equal(1, summary.Converted);
        Equal(0, summary.Failed);
        var bytes = File.ReadAllBytes(output);
        True(bytes.Length > 100 && bytes[0] == 0xFF && bytes[1] == 0xD8);
    }

    private static async Task BatchCancellation()
    {
        using var temp = new TempWorkspace();
        var input = Path.Combine(temp.Root, "simple.webp");
        var output = Path.Combine(temp.Root, "simple.jpeg");
        File.Copy(Fixture("simple.webp"), input);
        var job = Job(0, input, SourceImageFormat.WebP, output);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var cancelled = false;
        try
        {
            await new BatchConverter().ConvertAsync(
                new[] { job },
                new ConversionOptions(),
                cancellationToken: cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }

        True(cancelled, "Отменённый запуск не выбросил OperationCanceledException.");
        True(!File.Exists(output), "При отменённом запуске всё же был создан файл.");
    }

    private static ConversionJob Job(
        int index,
        string input,
        SourceImageFormat format,
        string output) =>
        new(
            index,
            input,
            format,
            new FileInfo(input).Length,
            output,
            Skip: false,
            AllowOverwrite: false);

    private static (int R, int G, int B) Pixel(MagickImage image, int x, int y)
    {
        using var pixels = image.GetPixels();
        var color = pixels.GetPixel(x, y).ToColor()
            ?? throw new InvalidOperationException("Не удалось прочитать цвет пикселя.");
        return (color.R, color.G, color.B);
    }

    private static byte[] Ftyp(string major, params string[] compatibleBrands)
    {
        var size = 16 + compatibleBrands.Length * 4;
        var bytes = new byte[size];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, (uint)size);
        Encoding.ASCII.GetBytes("ftyp", bytes.AsSpan(4, 4));
        Encoding.ASCII.GetBytes(major, bytes.AsSpan(8, 4));
        for (var index = 0; index < compatibleBrands.Length; index++)
        {
            Encoding.ASCII.GetBytes(
                compatibleBrands[index],
                bytes.AsSpan(16 + index * 4, 4));
        }

        return bytes;
    }

    private static bool ContainsAscii(byte[] haystack, string value) =>
        haystack.AsSpan().IndexOf(Encoding.ASCII.GetBytes(value)) >= 0;

    private static string Indent(string text) =>
        string.Join(Environment.NewLine, text.Split(Environment.NewLine).Select(line => "       " + line));

    private static void True(bool condition, string? message = null)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message ?? "Ожидалось истинное условие.");
        }
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException(
                $"Ожидалось: {Format(expected)}; получено: {Format(actual)}.");
        }
    }

    private static string Format<T>(T value) => value is null ? "null" : value.ToString() ?? "";

    private static void Throws<TException>(Action action) where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException($"Ожидалось исключение {typeof(TException).Name}.");
    }

    private sealed class CallbackProgress<T>(Action<T> callback) : IProgress<T>
    {
        public void Report(T value) => callback(value);
    }

    private sealed class TempWorkspace : IDisposable
    {
        public TempWorkspace()
        {
            Root = Path.Combine(
                Path.GetTempPath(),
                "ConverzionTests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
        }

        public string Root { get; }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(Root))
                {
                    Directory.Delete(Root, recursive: true);
                }
            }
            catch (IOException)
            {
                // Остатки во временной папке не должны скрывать результат теста.
            }
            catch (UnauthorizedAccessException)
            {
                // См. выше.
            }
        }
    }
}
