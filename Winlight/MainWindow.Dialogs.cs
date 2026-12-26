using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Winlight;

public sealed partial class MainWindow
{
    private async void RootGrid_Loaded(object sender, RoutedEventArgs e)
    {
        RootGrid.Loaded -= RootGrid_Loaded;

        if (ViewModel.ShouldShowFirstRun)
        {
            await ShowFirstRunDialogAsync();
        }

        if (_startHidden)
        {
            HideLauncher();
        }
        else
        {
            ShowLauncher();
        }
    }

    private async Task ShowFirstRunDialogAsync()
    {
        var content = new StackPanel { Spacing = 12 };
        content.Children.Add(new TextBlock
        {
            Text = "Winlight indexes the names of your apps and of the files in your Desktop, Documents, Downloads, Pictures, Videos, Music and OneDrive folders. The index stays on this PC.",
            TextWrapping = TextWrapping.Wrap
        });
        content.Children.Add(new TextBlock
        {
            Text = "Winlight does not index other folders or run at startup unless you turn that on in the tray settings.",
            TextWrapping = TextWrapping.Wrap
        });
        content.Children.Add(new TextBlock
        {
            Text = "You can start indexing now or leave it off and enable it later. " + (ViewModel.ActiveHotkey is { } hotkey
                ? $"After this, press {DisplayName(hotkey)} to open Winlight."
                : "After this, click the Winlight icon in the taskbar corner to open it."),
            TextWrapping = TextWrapping.Wrap
        });

        var dialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = "Local indexing",
            Content = content,
            PrimaryButtonText = "Start indexing",
            SecondaryButtonText = "Not now",
            DefaultButton = ContentDialogButton.Primary
        };

        // The collapsed launcher is shorter than the dialog, so make room for it.
        _isFirstRunDialogOpen = true;
        ResizeWindow();
        ContentDialogResult result;
        try
        {
            result = await dialog.ShowAsync();
        }
        finally
        {
            _isFirstRunDialogOpen = false;
            ResizeWindow();
        }

        ViewModel.CompleteFirstRun(result == ContentDialogResult.Primary);
    }
}
