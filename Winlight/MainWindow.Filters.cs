using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;

namespace Winlight;

public sealed partial class MainWindow
{
    private ToggleButton[] FilterButtons => [FilterApps, FilterFilesAndFolders, FilterImages, FilterVideos];

    private string GetActiveFilter()
    {
        foreach (var button in FilterButtons)
        {
            if (button.IsChecked == true)
            {
                return button.Tag?.ToString() ?? SearchFilters.All;
            }
        }

        return SearchFilters.All;
    }

    private void FilterButton_Click(object sender, RoutedEventArgs e)
    {
        var clicked = sender as ToggleButton;
        foreach (var button in FilterButtons)
        {
            if (button != clicked)
            {
                button.IsChecked = false;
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
        foreach (var button in FilterButtons)
        {
            button.IsChecked = filter != SearchFilters.All
                && string.Equals(button.Tag?.ToString(), filter, StringComparison.Ordinal);
        }
    }
}
