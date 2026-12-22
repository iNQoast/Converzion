using System.Windows.Media;

namespace Converzion.App.Presentation;

/// <summary>
/// Кисти для вычисляемых цветов строк и статусов. Объекты кистей постоянны,
/// а их Color меняется при переключении темы, поэтому привязки обновляются сами.
/// </summary>
public static class UiPalette
{
    public static readonly SolidColorBrush Ink = Make();
    public static readonly SolidColorBrush Muted = Make();
    public static readonly SolidColorBrush Subtle = Make();
    public static readonly SolidColorBrush Accent = Make();
    public static readonly SolidColorBrush AccentHover = Make();
    public static readonly SolidColorBrush AccentPressed = Make();
    public static readonly SolidColorBrush AccentSoft = Make();
    public static readonly SolidColorBrush DropBorder = Make();
    public static readonly SolidColorBrush Error = Make();
    public static readonly SolidColorBrush Success = Make();
    public static readonly SolidColorBrush Neutral = Make();
    public static readonly SolidColorBrush Warning = Make();

    public static readonly SolidColorBrush WebPBackground = Make();
    public static readonly SolidColorBrush WebPForeground = Make();
    public static readonly SolidColorBrush HeicBackground = Make();
    public static readonly SolidColorBrush HeicForeground = Make();

    public static readonly SolidColorBrush PendingBackground = Make();
    public static readonly SolidColorBrush PendingForeground = Make();
    public static readonly SolidColorBrush ProcessingBackground = Make();
    public static readonly SolidColorBrush ProcessingForeground = Make();
    public static readonly SolidColorBrush DoneBackground = Make();
    public static readonly SolidColorBrush DoneForeground = Make();
    public static readonly SolidColorBrush SkippedBackground = Make();
    public static readonly SolidColorBrush SkippedForeground = Make();
    public static readonly SolidColorBrush ErrorBackground = Make();
    public static readonly SolidColorBrush ErrorForeground = Make();

    static UiPalette()
    {
        ApplyTheme(AppTheme.Light);
    }

    public static void ApplyTheme(AppTheme theme)
    {
        var dark = theme == AppTheme.Dark;

        Set(Ink, dark ? "#EDF0F4" : "#22272D");
        Set(Muted, dark ? "#929BA7" : "#7A7F86");
        Set(Subtle, dark ? "#77818D" : "#9B978F");
        Set(Accent, dark ? "#F47750" : "#EC6540");
        Set(AccentHover, dark ? "#FF8964" : "#DB5631");
        Set(AccentPressed, dark ? "#DB643F" : "#C74A28");
        Set(AccentSoft, dark ? "#34221C" : "#FFF1E9");
        Set(DropBorder, dark ? "#3B4450" : "#D8D1C6");
        Set(Error, dark ? "#FF7F7F" : "#C14242");
        Set(Success, dark ? "#5FC899" : "#1D7F5B");
        Set(Neutral, dark ? "#65707C" : "#B8B1A6");
        Set(Warning, dark ? "#DFA047" : "#C6892F");

        Set(WebPBackground, dark ? "#173247" : "#E3F1FC");
        Set(WebPForeground, dark ? "#82C9F5" : "#246B9E");
        Set(HeicBackground, dark ? "#2C2547" : "#EDE8FB");
        Set(HeicForeground, dark ? "#C1AEFF" : "#6046B3");

        Set(PendingBackground, dark ? "#242B34" : "#F3F0EB");
        Set(PendingForeground, dark ? "#AEB7C4" : "#77736C");
        Set(ProcessingBackground, dark ? "#3B281D" : "#FFF1E8");
        Set(ProcessingForeground, dark ? "#FFAE7C" : "#C5562E");
        Set(DoneBackground, dark ? "#17392E" : "#E5F4ED");
        Set(DoneForeground, dark ? "#75D6AD" : "#1D7F5B");
        Set(SkippedBackground, dark ? "#252C35" : "#F2EFE9");
        Set(SkippedForeground, dark ? "#A9B2BF" : "#7A756D");
        Set(ErrorBackground, dark ? "#3E2225" : "#FDECEB");
        Set(ErrorForeground, dark ? "#FF9A9A" : "#C14242");
    }

    private static SolidColorBrush Make() => new(Colors.Transparent);

    private static void Set(SolidColorBrush brush, string hex) =>
        brush.Color = (Color)ColorConverter.ConvertFromString(hex);
}
