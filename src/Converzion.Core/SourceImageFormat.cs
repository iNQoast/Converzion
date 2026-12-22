namespace Converzion.Core;

/// <summary>
/// Формат входного изображения, определённый по содержимому файла.
/// </summary>
public enum SourceImageFormat
{
    WebP,
    Heic
}

public static class SourceImageFormatExtensions
{
    public static string ToDisplayName(this SourceImageFormat format) =>
        format switch
        {
            SourceImageFormat.WebP => "WEBP",
            SourceImageFormat.Heic => "HEIC",
            _ => format.ToString().ToUpperInvariant()
        };
}
