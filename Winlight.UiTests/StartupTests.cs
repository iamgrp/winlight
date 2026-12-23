using System.Windows.Automation;
using Xunit;

namespace Winlight.UiTests;

public sealed class StartupTests
{
    [Fact]
    public void FirstRun_AsksBeforeIndexingAndThenOpensTheSearchBox()
    {
        using var app = new WinlightApp(isFirstRun: true);
        var notNow = app.WaitFor(
            "the first-run question",
            () => app.Root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Not now")),
            button => button != null)!;

        ((InvokePattern)notNow.GetCurrentPattern(InvokePattern.Pattern)).Invoke();

        app.SearchFor(WinlightApp.FirstItem, WinlightApp.FirstItem);
        Assert.True(app.IsVisible);
    }

    [Fact]
    public void StartedByWindows_StaysHiddenUntilItIsOpened()
    {
        using var app = new WinlightApp(isFirstRun: false, Program.BackgroundArgument);
        app.WaitUntil("the hotkey to work", () => !WinlightApp.IsHotkeyFree());
        app.WaitUntil("Winlight to hide", () => !app.IsVisible);
        Thread.Sleep(TimeSpan.FromSeconds(1));
        Assert.False(app.IsVisible);

        app.StartAgain();
    }
}
