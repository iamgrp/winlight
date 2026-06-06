using System.Collections.ObjectModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using Winlight.Services;
using Winlight.ViewModels;
using WinRT.Interop;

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

    private async void IndexedFolders_Click(object sender, RoutedEventArgs e)
        => await ShowIndexedFoldersDialogAsync();

    private async void LauncherHotkey_Click(object sender, RoutedEventArgs e)
        => await ShowLauncherHotkeyDialogAsync();

    private async Task ShowLauncherHotkeyDialogAsync()
    {
        var currentHotkey = ViewModel.LauncherHotkey;
        var options = MainViewModel.SupportedHotkeys;
        var comboBox = new ComboBox
        {
            ItemsSource = options,
            DisplayMemberPath = nameof(HotkeyOption.DisplayName),
            SelectedItem = options.FirstOrDefault(option => string.Equals(option.Gesture, currentHotkey, StringComparison.Ordinal)),
            MinWidth = 260
        };

        var dialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = "Launcher hotkey",
            Content = comboBox,
            PrimaryButtonText = "Save",
            SecondaryButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary
        };

        var result = await dialog.ShowAsync();
        if (result != ContentDialogResult.Primary || comboBox.SelectedItem is not HotkeyOption selectedHotkey)
        {
            return;
        }

        if (string.Equals(selectedHotkey.Gesture, currentHotkey, StringComparison.Ordinal))
        {
            return;
        }

        if (RegisterLauncherHotkey(selectedHotkey.Gesture))
        {
            ViewModel.SaveLauncherHotkey(selectedHotkey.Gesture);
            return;
        }

        if (!RegisterLauncherHotkey(currentHotkey))
        {
            RegisterLauncherHotkey(HotkeyGesture.DefaultGesture);
        }

        await ShowHotkeyRegistrationFailedDialogAsync(selectedHotkey.DisplayName);
    }

    private async Task ShowHotkeyRegistrationFailedDialogAsync(string displayName)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = "Hotkey unavailable",
            Content = $"{displayName} is already in use by Windows or another app.",
            CloseButtonText = "OK"
        };

        await dialog.ShowAsync();
    }

    private async Task ShowIndexedFoldersDialogAsync()
    {
        var locations = new ObservableCollection<string>(ViewModel.GetIndexedLocations());
        var useDefaults = !ViewModel.UsesCustomIndexedLocations;
        var listView = new ListView
        {
            ItemsSource = locations,
            SelectionMode = ListViewSelectionMode.Single,
            MaxHeight = 260
        };

        var addButton = new Button { Content = "Add" };
        addButton.Click += async (_, _) =>
        {
            var selectedPath = await PickIndexedFolderPathAsync();
            if (!string.IsNullOrWhiteSpace(selectedPath))
            {
                useDefaults = false;
                ReplaceLocations(locations, locations.Append(selectedPath));
            }
        };

        var removeButton = new Button { Content = "Remove" };
        removeButton.Click += (_, _) =>
        {
            if (listView.SelectedItem is string selected)
            {
                useDefaults = false;
                locations.Remove(selected);
            }
        };

        var defaultsButton = new Button { Content = "Defaults" };
        defaultsButton.Click += (_, _) =>
        {
            useDefaults = true;
            ReplaceLocations(locations, DiscoveryRoots.GetDefaultRoots());
        };

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8
        };
        actions.Children.Add(addButton);
        actions.Children.Add(removeButton);
        actions.Children.Add(defaultsButton);

        var content = new StackPanel { Spacing = 12 };
        content.Children.Add(listView);
        content.Children.Add(actions);

        var dialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = "Indexed folders",
            Content = content,
            PrimaryButtonText = "Save",
            SecondaryButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary
        };

        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Primary)
        {
            if (useDefaults)
            {
                await ViewModel.ResetIndexedLocationsAsync();
            }
            else
            {
                await ViewModel.SaveIndexedLocationsAsync(locations);
            }
        }
    }

    private async Task<string?> PickIndexedFolderPathAsync()
    {
        var picker = new FolderPicker
        {
            SuggestedStartLocation = PickerLocationId.Desktop
        };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, _hwnd);

        var folder = await picker.PickSingleFolderAsync();
        return folder?.Path;
    }

    private static void ReplaceLocations(ObservableCollection<string> locations, IEnumerable<string> newLocations)
    {
        locations.Clear();
        foreach (var location in DiscoveryRoots.NormalizeAndDeduplicate(newLocations))
        {
            locations.Add(location);
        }
    }
}
