using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace Converzion.App.Presentation;

/// <summary>Хранит выбранную тему в %LocalAppData%\Converzion\settings.json.</summary>
internal static class ThemeSettingsStore
{
    private const string SettingsOverrideVariable = "CONVERZION_SETTINGS_PATH";

    public static AppTheme Load()
    {
        try
        {
            var settingsPath = GetSettingsPath();
            if (File.Exists(settingsPath))
            {
                var json = File.ReadAllText(settingsPath);
                using var document = JsonDocument.Parse(json);
                if (document.RootElement.ValueKind == JsonValueKind.Object &&
                    document.RootElement.TryGetProperty("theme", out var themeElement) &&
                    themeElement.ValueKind == JsonValueKind.String)
                {
                    var savedTheme = themeElement.GetString();
                    if (string.Equals(savedTheme, "dark", StringComparison.OrdinalIgnoreCase))
                    {
                        return AppTheme.Dark;
                    }

                    if (string.Equals(savedTheme, "light", StringComparison.OrdinalIgnoreCase))
                    {
                        return AppTheme.Light;
                    }
                }
            }
        }
        catch (Exception ex) when (IsRecoverable(ex))
        {
            // Повреждённый файл настроек не должен мешать запуску приложения.
        }

        return GetSystemTheme();
    }

    public static void Save(AppTheme theme)
    {
        try
        {
            var settingsPath = GetSettingsPath();
            var directory = Path.GetDirectoryName(settingsPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var themeName = theme == AppTheme.Dark ? "dark" : "light";
            var json = "{" + Environment.NewLine +
                       $"  \"theme\": \"{themeName}\"" + Environment.NewLine +
                       "}" + Environment.NewLine;
            File.WriteAllText(settingsPath, json);
        }
        catch (Exception ex) when (IsRecoverable(ex))
        {
            // Тема уже применена; невозможность сохранить выбор не должна ронять UI.
        }
    }

    private static string GetSettingsPath()
    {
        var overridden = Environment.GetEnvironmentVariable(SettingsOverrideVariable);
        if (!string.IsNullOrWhiteSpace(overridden))
        {
            return overridden;
        }

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Converzion",
            "settings.json");
    }

    private static AppTheme GetSystemTheme()
    {
        try
        {
            var value = Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme",
                1);
            if (value is int useLight && useLight == 0)
            {
                return AppTheme.Dark;
            }
        }
        catch (Exception ex) when (IsRecoverable(ex) || ex is System.Security.SecurityException)
        {
            // Если настройку Windows прочитать нельзя, используем светлую тему.
        }

        return AppTheme.Light;
    }

    private static bool IsRecoverable(Exception ex) =>
        ex is IOException
            or UnauthorizedAccessException
            or JsonException
            or NotSupportedException
            or ArgumentException;

}
