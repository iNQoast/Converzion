using System.Windows;

namespace Converzion.App.Presentation;

/// <summary>Заменяет словарь цветов, не пересоздавая окно и стили.</summary>
internal static class ThemeManager
{
    public static AppTheme Current { get; private set; } = AppTheme.Light;

    public static void Apply(AppTheme theme)
    {
        var application = Application.Current;
        if (application is null)
        {
            Current = theme;
            return;
        }

        var dictionaries = application.Resources.MergedDictionaries;
        var index = -1;
        for (var i = 0; i < dictionaries.Count; i++)
        {
            var source = dictionaries[i].Source?.OriginalString ?? string.Empty;
            if (source.EndsWith("Colors.Light.xaml", StringComparison.OrdinalIgnoreCase) ||
                source.EndsWith("Colors.Dark.xaml", StringComparison.OrdinalIgnoreCase))
            {
                index = i;
                break;
            }
        }

        var assemblyName = typeof(ThemeManager).Assembly.GetName().Name ?? "Converzion";
        var fileName = theme == AppTheme.Dark ? "Colors.Dark.xaml" : "Colors.Light.xaml";
        var replacement = new ResourceDictionary
        {
            Source = new Uri(
                $"pack://application:,,,/{assemblyName};component/Themes/{fileName}",
                UriKind.Absolute)
        };

        if (index >= 0)
        {
            dictionaries[index] = replacement;
        }
        else
        {
            dictionaries.Add(replacement);
        }

        Current = theme;
    }
}
