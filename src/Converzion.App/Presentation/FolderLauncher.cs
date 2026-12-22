using System.Diagnostics;
using System.IO;

namespace Converzion.App.Presentation;

/// <summary>
/// Открывает папку через explorer.exe. Запуск каталога напрямую через
/// ShellExecute в некоторых конфигурациях Windows возвращает «Отказано в доступе».
/// </summary>
internal static class FolderLauncher
{
    internal static ProcessStartInfo CreateStartInfo(string folder)
    {
        var explorer = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            "explorer.exe");
        if (!File.Exists(explorer))
        {
            explorer = "explorer.exe";
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = explorer,
            UseShellExecute = false
        };
        startInfo.ArgumentList.Add(folder);
        return startInfo;
    }

    public static void Open(string folder) => Process.Start(CreateStartInfo(folder));
}
