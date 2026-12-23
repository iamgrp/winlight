using Xunit;

namespace Winlight.UiTests;

public sealed class BehaviorTests : IClassFixture<WinlightApp>
{
    private static readonly string[] Filters = ["FilterApps", "FilterFilesAndFolders", "FilterImages", "FilterVideos"];

    private readonly WinlightApp _app;

    public BehaviorTests(WinlightApp app)
    {
        _app = app;
        app.Reopen();
    }

    [Fact]
    public void Open_ShowsOnlyTheSearchBoxAndRoundButtonsBesideIt()
    {
        var window = _app.Root.Current.BoundingRectangle;
        var previousRight = _app.Element("SearchInput").Current.BoundingRectangle.Right;
        foreach (var filter in Filters)
        {
            var button = _app.Element(filter).Current.BoundingRectangle;
            Assert.Equal(button.Width, button.Height, tolerance: 1);
            Assert.Equal(window.Height, button.Height, tolerance: 1);
            Assert.True(button.Left - previousRight >= 9 * _app.DpiScale, $"{filter} touches what is left of it.");
            previousRight = button.Right;
        }
    }

    [Fact]
    public void Typing_ShowsResultsUntilTheTextIsDeleted()
    {
        var emptyHeight = _app.Root.Current.BoundingRectangle.Height;

        _app.SearchFor("zqitem", WinlightApp.FirstItem);
        Assert.Equal(2, _app.Results.Length);
        Assert.True(_app.Root.Current.BoundingRectangle.Height > emptyHeight);

        _app.SearchText = string.Empty;
        _app.WaitUntil("the results to disappear", () => _app.TryElement("ResultsList") == null);
        _app.WaitUntil("the window to shrink", () => _app.Root.Current.BoundingRectangle.Height == emptyHeight);
    }

    [Fact]
    public void Typing_WhatDoesNotExist_SaysSo()
    {
        _app.SearchText = "zqnothing";

        _app.WaitFor("the message", () => _app.Message, message => message.StartsWith("No results for “zqnothing”", StringComparison.Ordinal));
        Assert.Empty(_app.Results);
    }

    [Fact]
    public void Enter_RightAfterTypingSomethingElse_OpensTheNewResult()
    {
        var openedBefore = _app.OpenedItems.Length;
        _app.SearchFor(WinlightApp.OtherItem, WinlightApp.OtherItem);

        // The list still shows the previous result for a moment here.
        _app.SearchText = WinlightApp.FirstItem;
        _app.Press(VirtualKey.Enter);

        _app.WaitUntil("the result to be opened", () => _app.OpenedItems.Length > openedBefore);
        Assert.Equal([WinlightApp.FirstItem], _app.OpenedItems[openedBefore..]);
        _app.WaitUntil("Winlight to close", () => !_app.IsVisible);
    }

    [Fact]
    public void ArrowKeys_ChooseWhatEnterOpens()
    {
        var openedBefore = _app.OpenedItems.Length;
        _app.SearchFor("zqitem", WinlightApp.FirstItem);

        _app.Press(VirtualKey.Down);
        _app.WaitUntil("the second result to be selected", () => _app.SelectedResult!.StartsWith(WinlightApp.SecondItem, StringComparison.Ordinal));
        _app.Press(VirtualKey.Up);
        _app.WaitUntil("the first result to be selected", () => _app.SelectedResult!.StartsWith(WinlightApp.FirstItem, StringComparison.Ordinal));
        _app.Press(VirtualKey.Down);
        _app.Press(VirtualKey.Enter);

        _app.WaitUntil("the result to be opened", () => _app.OpenedItems.Length > openedBefore);
        Assert.Equal([WinlightApp.SecondItem], _app.OpenedItems[openedBefore..]);
    }

    [Fact]
    public void Tab_GoesThroughTheFiltersAndAppliesThem()
    {
        _app.SearchFor("zqitem", WinlightApp.FirstItem);

        foreach (var filter in Filters)
        {
            _app.Press(VirtualKey.Tab);
            _app.WaitUntil($"only {filter} to be on", () => Filters.All(other => _app.IsFilterOn(other) == (other == filter)));
            var expectedResults = filter == "FilterFilesAndFolders" ? 2 : 0;
            _app.WaitFor($"{expectedResults} results with {filter}", () => _app.Results.Length, count => count == expectedResults);
        }

        _app.Press(VirtualKey.Tab);
        _app.WaitUntil("every filter to be off", () => !Filters.Any(_app.IsFilterOn));
    }

    [Fact]
    public void ShowInFolderHint_IsShownForFilesButNotForFolders()
    {
        _app.SearchFor(WinlightApp.FirstItem, WinlightApp.FirstItem);
        _app.WaitUntil("the hint", () => _app.ShowsText("Show in folder"));

        _app.SearchFor(WinlightApp.FolderItem, WinlightApp.FolderItem);
        _app.WaitUntil("the hint to disappear", () => !_app.ShowsText("Show in folder"));
    }

    [Fact]
    public void Escape_ClosesAndTheNextOpeningIsEmpty()
    {
        _app.SearchFor("zqitem", WinlightApp.FirstItem);
        _app.Press(VirtualKey.Tab);
        _app.WaitUntil("the filter to be on", () => _app.IsFilterOn(Filters[0]));

        _app.Press(VirtualKey.Escape);
        _app.WaitUntil("Winlight to close", () => !_app.IsVisible);
        _app.StartAgain();

        Assert.Empty(_app.SearchText);
        Assert.Null(_app.TryElement("ResultsList"));
        Assert.DoesNotContain(Filters, _app.IsFilterOn);
    }

    [Fact]
    public void Hotkey_ClosesAndOpensWinlight()
    {
        Assert.False(WinlightApp.IsHotkeyFree(), "Winlight did not claim its hotkey.");

        _app.PressHotkey();
        _app.WaitUntil("Winlight to close", () => !_app.IsVisible);
        _app.PressHotkey();
        _app.WaitUntil("Winlight to open", () => _app.IsVisible);
    }
}
