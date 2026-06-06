using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;
using Winlight.Models;

namespace Winlight.Converters;

public sealed class IconConverter : IValueConverter
{
    private const string AppIcon = "\uE718";
    private const string FolderIcon = "\uE8B7";
    private const string ImageIcon = "\uEB9F";
    private const string VideoIcon = "\uE714";
    private const string AudioIcon = "\uE8D6";
    private const string DocumentIcon = "\uE8A5";
    private const string ArchiveIcon = "\uF012";
    private const string ExecutableIcon = "\uECAA";
    private const string CodeIcon = "\uE943";
    private const string FileIcon = "\uE7C3";

    public object Convert(object value, Type targetType, object parameter, string language)
    {
        var typeHint = value as string;
        return typeHint switch
        {
            TypeHints.App => AppIcon,
            TypeHints.Folder => FolderIcon,
            TypeHints.Image => ImageIcon,
            TypeHints.Video => VideoIcon,
            TypeHints.Audio => AudioIcon,
            TypeHints.Document => DocumentIcon,
            TypeHints.Archive => ArchiveIcon,
            TypeHints.Executable => ExecutableIcon,
            TypeHints.Code => CodeIcon,
            _ => FileIcon
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        return DependencyProperty.UnsetValue;
    }
}
