using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;

namespace Winlight;

public sealed partial class MainWindow
{
    private string GetActiveFilter()
    {
        foreach (var child in FilterPanel.Children)
        {
            if (child is ToggleButton { IsChecked: true } toggleButton)
            {
                return toggleButton.Tag?.ToString() ?? SearchFilters.All;
            }
        }

        return SearchFilters.All;
    }

    private void FilterButton_Click(object sender, RoutedEventArgs e)
    {
        var clicked = sender as ToggleButton;
        foreach (var child in FilterPanel.Children)
        {
            if (child is ToggleButton toggleButton && toggleButton != clicked)
            {
                toggleButton.IsChecked = false;
            }
        }

        SearchInput.Focus(FocusState.Programmatic);
        ScheduleSearch(runImmediately: true);
    }

    private void CycleFilter(bool backwards)
    {
        var current = GetActiveFilter();
        var next = backwards ? SearchFilters.PreviousBefore(current) : SearchFilters.NextAfter(current);
        SetActiveFilter(next);
        Announce(SearchFilters.GetDisplayName(next));
        ScheduleSearch(runImmediately: true);
    }

    private void SetActiveFilter(string filter)
    {
        foreach (var child in FilterPanel.Children)
        {
            if (child is ToggleButton toggleButton)
            {
                toggleButton.IsChecked = filter != SearchFilters.All
                    && string.Equals(toggleButton.Tag?.ToString(), filter, StringComparison.Ordinal);
            }
        }
    }
}
