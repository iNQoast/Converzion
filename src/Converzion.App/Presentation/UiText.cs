using System.Globalization;

namespace Converzion.App.Presentation;

public static class UiText
{
    private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

    public static string FileCount(int count) =>
        $"{count} {Plural(count, "файл", "файла", "файлов")}";

    public static string Plural(int count, string one, string few, string many)
    {
        var mod100 = Math.Abs(count) % 100;
        var mod10 = mod100 % 10;
        if (mod100 is >= 11 and <= 14)
        {
            return many;
        }

        return mod10 switch
        {
            1 => one,
            >= 2 and <= 4 => few,
            _ => many
        };
    }

    public static string ByteSize(long bytes)
    {
        if (bytes < 1024)
        {
            return $"{bytes} Б";
        }

        double value;
        string unit;
        if (bytes < 1024L * 1024)
        {
            value = bytes / 1024d;
            unit = "КБ";
        }
        else if (bytes < 1024L * 1024 * 1024)
        {
            value = bytes / (1024d * 1024);
            unit = "МБ";
        }
        else
        {
            value = bytes / (1024d * 1024 * 1024);
            unit = "ГБ";
        }

        return $"{value.ToString("0.#", Russian)} {unit}";
    }
}
