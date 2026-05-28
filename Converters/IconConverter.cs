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
            _ => "\uE7C3" // Default file
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        throw new NotImplementedException();
    }
}
