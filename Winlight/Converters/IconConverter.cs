using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;
using System;

namespace Winlight.Converters;

public class IconConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        var typeHint = value as string;
        return typeHint switch
        {
            "App" => "\uE718",
            "Folder" => "\uE8B7",
            "Image" => "\uEB9F",
            "Video" => "\uE714",
            "Audio" => "\uE8D6",
            "Document" => "\uE8A5",
            "Archive" => "\uF012",
            "Executable" => "\uECAA",
            "Code" => "\uE943",
            _ => "\uE7C3" // Default file
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        return DependencyProperty.UnsetValue;
    }
}
