using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using Forma.Core.Models;

namespace Forma.App.Converters;

public sealed class PathToFileNameConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string path && !string.IsNullOrWhiteSpace(path)
            ? Path.GetFileName(path)
            : string.Empty;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class InverseBooleanToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class PresetCategoryCodeConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is ConversionPreset preset)
        {
            return ResolveCode(preset.SubMenu, preset.Engine);
        }

        if (value is string subMenu)
        {
            return ResolveCode(subMenu, null);
        }

        return "FILE";
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;

    internal static string ResolveCode(string? subMenu, EngineType? engine)
    {
        if (!string.IsNullOrWhiteSpace(subMenu))
        {
            var trimmed = subMenu.Trim();
            if (trimmed.Equals("Image", StringComparison.OrdinalIgnoreCase)) return "IMG";
            if (trimmed.Equals("Audio", StringComparison.OrdinalIgnoreCase)) return "AUD";
            if (trimmed.Equals("Video", StringComparison.OrdinalIgnoreCase)) return "VID";
            if (trimmed.Equals("PDF", StringComparison.OrdinalIgnoreCase)) return "PDF";
            return trimmed.Length <= 3 ? trimmed.ToUpperInvariant() : trimmed[..3].ToUpperInvariant();
        }

        return engine switch
        {
            EngineType.ImageMagick => "IMG",
            EngineType.WindowsPdf => "PDF",
            _ => "MED"
        };
    }
}

public sealed class PresetCategoryBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush ImgFg = Freeze(Color.FromRgb(0x0E, 0xA5, 0xE9));
    private static readonly SolidColorBrush AudFg = Freeze(Color.FromRgb(0xA8, 0x55, 0xF7));
    private static readonly SolidColorBrush VidFg = Freeze(Color.FromRgb(0xF5, 0x9E, 0x0B));
    private static readonly SolidColorBrush PdfFg = Freeze(Color.FromRgb(0xEF, 0x44, 0x44));
    private static readonly SolidColorBrush DefaultFg = Freeze(Color.FromRgb(0x94, 0xA3, 0xB8));

    private static readonly SolidColorBrush ImgBg = Freeze(Color.FromArgb(0x26, 0x0E, 0xA5, 0xE9));
    private static readonly SolidColorBrush AudBg = Freeze(Color.FromArgb(0x26, 0xA8, 0x55, 0xF7));
    private static readonly SolidColorBrush VidBg = Freeze(Color.FromArgb(0x26, 0xF5, 0x9E, 0x0B));
    private static readonly SolidColorBrush PdfBg = Freeze(Color.FromArgb(0x26, 0xEF, 0x44, 0x44));
    private static readonly SolidColorBrush DefaultBg = Freeze(Color.FromArgb(0x26, 0x94, 0xA3, 0xB8));

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var code = value switch
        {
            ConversionPreset preset => PresetCategoryCodeConverter.ResolveCode(preset.SubMenu, preset.Engine),
            string subMenu => PresetCategoryCodeConverter.ResolveCode(subMenu, null),
            _ => "FILE"
        };

        var isBackground = string.Equals(parameter as string, "Background", StringComparison.OrdinalIgnoreCase);

        return (code, isBackground) switch
        {
            ("IMG", true) => ImgBg,
            ("IMG", false) => ImgFg,
            ("AUD", true) => AudBg,
            ("AUD", false) => AudFg,
            ("VID", true) => VidBg,
            ("VID", false) => VidFg,
            ("PDF", true) => PdfBg,
            ("PDF", false) => PdfFg,
            (_, true) => DefaultBg,
            _ => DefaultFg
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;

    private static SolidColorBrush Freeze(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
