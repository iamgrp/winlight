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
    public void Enter_HeldDown_OpensOnlyOnce()
    {
        var openedBefore = _app.OpenedItems.Length;
        _app.SearchFor(WinlightApp.FirstItem, WinlightApp.FirstItem);

        _app.KeepHolding(VirtualKey.Enter);

        Thread.Sleep(500);
        Assert.True(_app.IsVisible);
        Assert.Equal(openedBefore, _app.OpenedItems.Length);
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

    [GitHubFact]
    public void RightClick_OpensTheMenuOfTheClickedResult()
    {
        _app.SearchFor("zqitem", WinlightApp.FirstItem);
        _app.RightClick(WinlightApp.SecondItem);
        _app.WaitForMenu("Open", "Run as administrator", "Show in folder", "Copy path");
        Assert.StartsWith(WinlightApp.SecondItem, _app.SelectedResult, StringComparison.Ordinal);

        _app.Press(VirtualKey.Escape);
        _app.WaitForMenu();
        _app.SearchFor(WinlightApp.FolderItem, WinlightApp.FolderItem);
        _app.RightClick(WinlightApp.FolderItem);
        _app.WaitForMenu("Open", "Show in folder", "Copy path");

        // Winlight closes on Escape only while no menu is open, which the next test relies on.
        _app.Press(VirtualKey.Escape);
        _app.WaitForMenu();
    }

    [Fact]
    public void CtrlShiftEnter_WhatCannotRunAsAdministrator_StaysOpen()
    {
        _app.SearchFor(WinlightApp.FolderItem, WinlightApp.FolderItem);

        _app.Press(VirtualKey.Enter, VirtualKey.Control, VirtualKey.Shift);

        Thread.Sleep(500);
        Assert.True(_app.IsVisible);
        Assert.StartsWith(WinlightApp.FolderItem, _app.SelectedResult, StringComparison.Ordinal);
    }

    [GitHubFact]
    public void CtrlShiftEnter_Program_OpensItAndCloses()
    {
        var openedBefore = _app.OpenedItems.Length;
        _app.SearchFor(WinlightApp.FirstItem, WinlightApp.FirstItem);

        _app.Press(VirtualKey.Enter, VirtualKey.Control, VirtualKey.Shift);

        _app.WaitUntil("the result to be opened", () => _app.OpenedItems.Length > openedBefore);
        Assert.Equal([WinlightApp.FirstItem], _app.OpenedItems[openedBefore..]);
        _app.WaitUntil("Winlight to close", () => !_app.IsVisible);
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

/// <summary>For tests that use the real mouse, or that Windows would ask to allow on a PC where someone is working.</summary>
public sealed class GitHubFactAttribute : FactAttribute
{
    public GitHubFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
        {
            Skip = "Runs on GitHub only. Set GITHUB_ACTIONS=true to run it here.";
        }
    }
}
