using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;

namespace Forma.App.Converters;

/// <summary>Mengonversi path file penuh menjadi nama file singkat untuk tampilan UI.</summary>
public sealed class PathToFileNameConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string path && !string.IsNullOrWhiteSpace(path)
            ? Path.GetFileName(path)
            : string.Empty;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>Membalik nilai boolean menjadi Visibility (true = Collapsed, false = Visible).</summary>
public sealed class InverseBooleanToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
