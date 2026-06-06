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
            _windowChromeService.Hide(_hwnd);
            return;
        }

        _windowChromeService.Hide(_hwnd);
    }

    private async Task ShowFirstRunDialogAsync()
    {
        var content = new StackPanel { Spacing = 12 };
        content.Children.Add(new TextBlock
        {
            Text = "Winlight keeps its search index on this PC and indexes common user folders only.",
            TextWrapping = TextWrapping.Wrap
        });
        content.Children.Add(new TextBlock
        {
            Text = "Run at startup stays off unless you enable it from the tray settings.",
            TextWrapping = TextWrapping.Wrap
        });
        content.Children.Add(new TextBlock
        {
            Text = "You can start indexing now or leave it off and enable it later.",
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

        var result = await dialog.ShowAsync();
        ViewModel.CompleteFirstRun(result == ContentDialogResult.Primary);
    }
}
