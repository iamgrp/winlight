using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Winlight.Models;
using Winlight.Services;

namespace Winlight;

public sealed partial class MainWindow
{
    private const int IconSize = 32;
    private const double SuggestionGap = 8;
    private const double ClearButtonWidth = 40;
    private const double NarrowestSuggestion = 60;

    private readonly ResultIconCache _icons = new();
    private readonly HashSet<SelectorItem> _preparedContainers = [];
    private bool _isRunningAsAdmin;

    internal static Visibility VisibleIfNotEmpty(string text)
        => string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;

    private int IconPixelSize => (int)Math.Ceiling(IconSize * _layout.DpiScale);

    private void ShowResults()
    {
        var status = ViewModel.GetStatus(SearchInput.Text);
        StatusText.Text = status ?? string.Empty;
        StatusText.Visibility = VisibleIfNotEmpty(StatusText.Text);

        // The message takes the place of one result.
        _visibleRows = status != null ? 1 : ViewModel.Results.Count;
        ResultsContainer.Visibility = _visibleRows > 0 ? Visibility.Visible : Visibility.Collapsed;
        ResizeWindow();

        ResultsList.SelectedIndex = ViewModel.Results.Count > 0 ? 0 : -1;
        if (ViewModel.Results.Count > 0)
        {
            ResultsList.ScrollIntoView(ViewModel.Results[0]);
        }

        // Selecting nothing twice raises no event, so refresh here as well.
        UpdateSuggestion();
    }

    private void OnIndexingStateChanged()
        => DispatcherQueue.TryEnqueue(() =>
        {
            // Only a visible message can be out of date. Leave a list someone may be choosing from alone.
            if (_windowChromeService.IsVisible(_hwnd) && ViewModel.Results.Count == 0 && !ViewModel.ShouldShowFirstRun)
            {
                ScheduleSearch(runImmediately: true);
            }
        });

    private void MoveSelection(int change)
    {
        if (ViewModel.Results.Count == 0)
        {
            return;
        }

        ResultsList.SelectedIndex = Math.Clamp(ResultsList.SelectedIndex + change, 0, ViewModel.Results.Count - 1);
        ResultsList.ScrollIntoView(ResultsList.SelectedItem);
        if (ResultsList.SelectedItem is SearchResult result)
        {
            Announce(string.IsNullOrEmpty(result.Subtitle) ? result.Title : $"{result.Title}, {result.Subtitle}");
        }
    }

    /// <summary>
    /// Has a screen reader say what changed, because keyboard focus never leaves the search box.
    /// </summary>
    private void Announce(string text)
        => FrameworkElementAutomationPeer.CreatePeerForElement(SearchInput)?.RaiseNotificationEvent(
            AutomationNotificationKind.ActionCompleted,
            AutomationNotificationProcessing.MostRecent,
            text,
            "WinlightSelection");

    private void ResultsList_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateSuggestion();

    private void SearchArea_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateSuggestion();

    private async void UpdateSuggestion()
    {
        var result = ResultsList.SelectedItem as SearchResult;
        PlaceSuggestion(result);

        SelectedIcon.Visibility = Visibility.Collapsed;
        if (result == null)
        {
            return;
        }

        var icon = await _icons.GetAsync(result, IconPixelSize);
        if (ReferenceEquals(ResultsList.SelectedItem, result) && icon != null)
        {
            SelectedIcon.Source = icon;
            SelectedIcon.Visibility = Visibility.Visible;
        }
    }

    private void PlaceSuggestion(SearchResult? result)
    {
        TypedTextMeasure.Text = SearchInput.Text;
        TypedTextMeasure.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        var start = TypedTextMeasure.DesiredSize.Width + SuggestionGap;
        var room = SearchArea.ActualWidth - start - ClearButtonWidth;
        if (result == null || room < NarrowestSuggestion)
        {
            Suggestion.Visibility = Visibility.Collapsed;
            return;
        }

        SuggestionText.Text = "—  " + result.Title;
        Suggestion.MaxWidth = room;
        Suggestion.Margin = new Thickness(start, 0, 0, 0);
        Suggestion.Visibility = Visibility.Visible;
    }

    private void ResultsList_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        var container = args.ItemContainer;
        if (args.InRecycleQueue || args.Item is not SearchResult result)
        {
            return;
        }

        container.Height = _layout.RowHeight;
        AutomationProperties.SetName(container, string.IsNullOrEmpty(result.Subtitle) ? result.Title : $"{result.Title}, {result.Subtitle}");
        if (_preparedContainers.Add(container))
        {
            container.RegisterPropertyChangedCallback(SelectorItem.IsSelectedProperty, (item, _) => UpdateHint((SelectorItem)item));
        }

        // Rows are reused, and Content can still be the previous result here.
        container.Tag = result;
        UpdateHint(container);
        ShowIconAsync(container, result);
    }

    private static void UpdateHint(SelectorItem container)
    {
        if (container.ContentTemplateRoot is FrameworkElement row && row.FindName("Hint") is UIElement hint)
        {
            // Opening a folder already shows it in Explorer, so the hint would only confuse there.
            var isFolder = container.Tag is SearchResult { TypeHint: TypeHints.Folder };
            hint.Visibility = container.IsSelected && !isFolder ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private async void ShowIconAsync(SelectorItem container, SearchResult result)
    {
        if (container.ContentTemplateRoot is not FrameworkElement row
            || row.FindName("Icon") is not Image image
            || row.FindName("FallbackIcon") is not UIElement fallback)
        {
            return;
        }

        // Rows are reused, so remember which result this one is waiting for.
        image.Tag = result;
        var loading = _icons.GetAsync(result, IconPixelSize);
        if (!loading.IsCompleted)
        {
            SetIcon(null);
        }

        var icon = await loading;
        if (ReferenceEquals(image.Tag, result))
        {
            SetIcon(icon);
        }

        void SetIcon(ImageSource? source)
        {
            image.Source = source;
            fallback.Visibility = source == null ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void ResultsList_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        // The menu opens once it is known what belongs in it. There is nothing to act on between or below the rows.
        args.Handled = true;
        for (var element = args.OriginalSource as DependencyObject; element != null; element = VisualTreeHelper.GetParent(element))
        {
            if (element is ListViewItem { Content: SearchResult result } row)
            {
                ResultsList.SelectedItem = result;
                _ = ShowMenuAsync(row, result, args.TryGetPosition(row, out var position) ? position : null);
                return;
            }
        }
    }

    private async Task ShowMenuAsync(ListViewItem row, SearchResult result, Windows.Foundation.Point? position)
    {
        var canRunAsAdmin = await ViewModel.CanRunAsAdminAsync(result);
        if (_windowChromeService.IsVisible(_hwnd) && ReferenceEquals(ResultsList.SelectedItem, result))
        {
            RunAsAdminMenuItem.Visibility = canRunAsAdmin ? Visibility.Visible : Visibility.Collapsed;
            ResultMenu.ShowAt(row, new FlyoutShowOptions { Position = position });
        }
    }

    private void OpenMenuItem_Click(object sender, RoutedEventArgs e) => _ = OpenSelectedAsync(revealInExplorer: false);

    private void RunAsAdminMenuItem_Click(object sender, RoutedEventArgs e) => _ = RunSelectedAsAdminAsync();

    private void ShowInFolderMenuItem_Click(object sender, RoutedEventArgs e) => _ = OpenSelectedAsync(revealInExplorer: true);

    private void CopyPathMenuItem_Click(object sender, RoutedEventArgs e) => CopySelectedPath();

    private void CopySelectedPath()
    {
        if (ResultsList.SelectedItem is SearchResult result)
        {
            ViewModel.CopyPath(result);
            Announce("Path copied");
        }
    }

    private async void ResultsList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is SearchResult result)
        {
            await ExecuteAndHideAsync(result, revealInExplorer: false);
        }
    }

    private async Task OpenSelectedAsync(bool revealInExplorer)
    {
        if (await GetResultToOpenAsync() is { } result)
        {
            await ExecuteAndHideAsync(result, revealInExplorer);
        }
    }

    private async Task RunSelectedAsAdminAsync()
    {
        if (_isRunningAsAdmin)
        {
            return;
        }

        _isRunningAsAdmin = true;
        try
        {
            if (await GetResultToOpenAsync() is not { } result)
            {
                return;
            }

            // Windows shows its question in front only while Winlight is, so stay open until it is answered.
            var search = _latestSearch;
            var launch = await ViewModel.RunAsAdminAsync(result);
            if (launch == AdminLaunch.NotSupported)
            {
                NotifyFromTray("Not opened", $"Windows can't run {result.Title} as administrator.");
                return;
            }

            // By now Winlight may have been closed and opened again for something else.
            if (ReferenceEquals(search, _latestSearch) && _windowChromeService.IsVisible(_hwnd))
            {
                HideLauncher();
            }

            if (launch == AdminLaunch.Failed)
            {
                NotifyFromTray("Not opened", $"{result.Title} couldn't be opened as administrator.");
            }
        }
        finally
        {
            _isRunningAsAdmin = false;
        }
    }

    /// <summary>
    /// Returns the selected result of the search for the text that is in the box now. The list still shows the previous
    /// results for a moment after typing, so a quick Enter has to wait for the new ones.
    /// </summary>
    private async Task<SearchResult?> GetResultToOpenAsync()
    {
        if (SearchInput.Text != _latestSearchText)
        {
            // The text box reports changes with a delay, which a quick Enter can beat.
            ScheduleSearch(runImmediately: true);
        }

        var search = _latestSearch;
        await search;
        return ReferenceEquals(search, _latestSearch) && _windowChromeService.IsVisible(_hwnd)
            ? ResultsList.SelectedItem as SearchResult
            : null;
    }

    private async Task ExecuteAndHideAsync(SearchResult result, bool revealInExplorer)
    {
        var execution = ViewModel.ExecuteAsync(result, revealInExplorer);
        HideLauncher();
        await execution;
    }
}
