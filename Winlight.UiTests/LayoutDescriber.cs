using System.Globalization;
using System.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace Winlight.UiTests;

/// <summary>
/// Writes down what is visible in the window as text, one element per line.
/// </summary>
/// <remarks>
/// Leaves out whatever differs between PCs without a change to the design: the size of text, the accent color and paths.
/// Positions and sizes are in effective pixels, so the scaling of the display does not matter.
/// </remarks>
internal static class LayoutDescriber
{
    public static string Describe(FrameworkElement root)
    {
        var text = new StringBuilder();
        Append(text, root, root, depth: 0);
        return text.ToString();
    }

    private static void Append(StringBuilder text, FrameworkElement element, FrameworkElement root, int depth)
    {
        if (element.Visibility == Visibility.Collapsed || element.GetType().Name == "TaskbarIcon")
        {
            return;
        }

        text.Append(' ', depth * 2).Append(element.GetType().Name);
        if (!string.IsNullOrEmpty(element.Name))
        {
            text.Append(' ').Append(element.Name);
        }

        if (!DependsOnTextSize(element))
        {
            var position = element.TransformToVisual(root).TransformPoint(default);
            text.Append(CultureInfo.InvariantCulture, $" at {position.X:0},{position.Y:0} size {element.ActualWidth:0}x{element.ActualHeight:0}");
        }

        AppendProperties(text, element);
        text.Append('\n');

        foreach (var child in GetChildren(element))
        {
            Append(text, child, root, depth + 1);
        }
    }

    private static bool DependsOnTextSize(FrameworkElement element)
        => element is TextBlock or IconElement or TextBox
            || VisualTreeHelper.GetParent(element) is ListViewItemPresenter
            || (element is Border or StackPanel && GetChildren(element).Any(DependsOnTextSize));

    private static IEnumerable<FrameworkElement> GetChildren(FrameworkElement element) => element switch
    {
        Panel panel => panel.Children.OfType<FrameworkElement>(),
        Border { Child: FrameworkElement child } => [child],

        // The first row is the selected one. The others all look like the second.
        ListView list => Enumerable.Range(0, 2).Select(list.ContainerFromIndex).OfType<FrameworkElement>(),
        ListViewItem { ContentTemplateRoot: FrameworkElement row } => [row],
        ContentControl { Content: FrameworkElement content } => [content],
        _ => []
    };

    private static void AppendProperties(StringBuilder text, FrameworkElement element)
    {
        // The suggestion follows the typed text, so its margin is the width of that text.
        Add("margin", element.Name == "Suggestion" ? null : element.Margin, default(Thickness));
        Add("opacity", Math.Round(element.Opacity, 2), 1d);
        switch (element)
        {
            case Grid grid:
                AddBrush("background", grid.Background);
                Add("padding", grid.Padding, default(Thickness));
                Add("spacing", grid.ColumnSpacing, 0d);
                break;
            case StackPanel stack:
                Add("spacing", stack.Spacing, 0d);
                break;
            case Border border:
                AddBrush("background", border.Background);
                AddBrush("border", border.BorderThickness == default ? null : border.BorderBrush);
                Add("border-width", border.BorderThickness, default(Thickness));
                Add("corners", border.CornerRadius, default(CornerRadius));
                Add("padding", border.Padding, default(Thickness));
                break;
            case SystemBackdropElement blur:
                Add("backdrop", blur.SystemBackdrop?.GetType().Name, null);
                Add("corners", blur.CornerRadius, default(CornerRadius));
                break;
            case TextBlock block:
                Add("font-size", block.FontSize, null);
                AddBrush("color", block.Foreground);
                break;
            case FontIcon icon:
                Add("glyph", string.Join(' ', icon.Glyph.Select(character => $"U+{(int)character:X4}")), null);
                Add("font-size", icon.FontSize, null);
                AddBrush("color", icon.Foreground);
                break;
            case TextBox box:
                Add("placeholder", $"\"{box.PlaceholderText}\"", null);
                Add("font-size", box.FontSize, null);
                AddBrush("background", box.Background);
                AddBrush("color", box.Foreground);
                break;
            case ToggleButton button:
                Add("glyph", string.Join(' ', (button.Content as string ?? string.Empty).Select(character => $"U+{(int)character:X4}")), null);
                Add("font-size", button.FontSize, null);
                Add("corners", button.CornerRadius, default(CornerRadius));
                Add("checked", button.IsChecked, false);
                AddBrush("background", button.IsChecked == true ? null : button.Background);
                break;
            case ListViewItem item when VisualTreeHelper.GetChild(item, 0) is ListViewItemPresenter presenter:
                Add("selected", item.IsSelected, false);
                Add("corners", presenter.CornerRadius, default(CornerRadius));
                AddBrush("selected-background", presenter.SelectedBackground);
                AddBrush("selected-hover-background", presenter.SelectedPointerOverBackground);
                AddBrush("hover-background", presenter.PointerOverBackground);
                Add("padding", item.Padding, default(Thickness));
                break;
        }

        void Add(string name, object? value, object? usual)
        {
            if (value != null && !value.Equals(usual))
            {
                text.Append(CultureInfo.InvariantCulture, $" {name} {value}");
            }
        }

        void AddBrush(string name, Brush? brush)
        {
            if (brush is SolidColorBrush { Color.A: > 0 } solid)
            {
                Add(name, solid.Color, null);
            }
            else if (brush is not (null or SolidColorBrush))
            {
                Add(name, brush.GetType().Name, null);
            }
        }
    }
}
