using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Winlight.Models;
using Winlight.Services;
using Winlight.ViewModels;
using Windows.Graphics;
using Windows.Storage.Pickers;
using WinRT.Interop;
using WinUIEx;

namespace Winlight;

public sealed partial class MainWindow : WindowEx
{
    private readonly IHotkeyService _hotkeyService;
    private readonly IWindowChromeService _windowChromeService;
    private readonly IntPtr _hwnd;

    public MainWindow(MainViewModel viewModel, IHotkeyService hotkeyService, IWindowChromeService windowChromeService)
    {
        ViewModel = viewModel;
        _hotkeyService = hotkeyService;
        _windowChromeService = windowChromeService;

        _hwnd = WindowNative.GetWindowHandle(this);
        var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(_hwnd);
        var appWindow = AppWindow.GetFromWindowId(windowId);

        var displayArea = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Primary);
        if (displayArea != null)
        {
            BaseScale = Math.Clamp((displayArea.WorkArea.Width / 1920.0) * 0.75, 0.4, 2.0);
        }

        InitializeComponent();
        RootGrid.Loaded += RootGrid_Loaded;
        Activated += MainWindow_Activated;

        ConfigurePresenter(appWindow);
        _windowChromeService.ApplyBorderlessChrome(_hwnd);
        AppWindow.IsShownInSwitchers = false;

        var scale = _windowChromeService.GetDpiScale(_hwnd);
        var initialWidth = (int)Math.Round(1024 * BaseScale * scale);
        var initialHeight = (int)Math.Round((TopBarHeight + (48 * BaseScale)) * scale);
        appWindow.ResizeClient(new SizeInt32(initialWidth, initialHeight));
        CenterWindow(appWindow);

        RegisterInitialLauncherHotkey();
        ResultsList.ItemsSource = ViewModel.Results;
        ViewModel.Initialize();
    }

    public MainViewModel ViewModel { get; }

    public double BaseScale { get; private set; } = 1.0;

    public double TopBarHeight => 64 * BaseScale;

    public double SearchTextSize => 24 * BaseScale;

    public double SearchIconSize => 24 * BaseScale;

    public double FilterSize => 64 * BaseScale;

    public double FilterIconSize => 18 * BaseScale;

    public CornerRadius FilterCornerRadius => new(32 * BaseScale);

    public CornerRadius SearchPillCornerRadius => new(32 * BaseScale);

    private static void ConfigurePresenter(AppWindow appWindow)
    {
        if (appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsResizable = false;
            presenter.SetBorderAndTitleBar(false, false);
        }
    }

    private void CenterWindow(AppWindow appWindow)
    {
        var displayArea = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Primary);
        if (displayArea != null)
        {
            var center = new PointInt32(
                displayArea.WorkArea.X + (displayArea.WorkArea.Width - appWindow.Size.Width) / 2,
                displayArea.WorkArea.Y + (displayArea.WorkArea.Height - appWindow.Size.Height) / 3);
            appWindow.Move(center);
        }
    }

    private void ToggleVisibility()
    {
        if (AppWindow.IsVisible)
        {
            _windowChromeService.Hide(_hwnd);
            return;
        }

        _windowChromeService.Show(_hwnd);
        _windowChromeService.BringToForeground(_hwnd);
        Activate();
        SearchInput.Focus(FocusState.Programmatic);
        SearchInput.SelectAll();
    }

    private void RegisterInitialLauncherHotkey()
    {
        if (RegisterLauncherHotkey(ViewModel.LauncherHotkey))
        {
            return;
        }

        if (!string.Equals(ViewModel.LauncherHotkey, HotkeyGesture.DefaultGesture, StringComparison.Ordinal)
            && RegisterLauncherHotkey(HotkeyGesture.DefaultGesture))
        {
            ViewModel.SaveLauncherHotkey(HotkeyGesture.DefaultGesture);
        }
    }

    private bool RegisterLauncherHotkey(string gesture)
    {
        return _hotkeyService.RegisterHotkey(_hwnd, gesture, () => DispatcherQueue.TryEnqueue(ToggleVisibility));
    }

    private void Window_Closed(object sender, WindowEventArgs args)
    {
        _hotkeyService.Dispose();
        TrayIcon?.Dispose();
        ViewModel.Dispose();
    }

    private async void RootGrid_Loaded(object sender, RoutedEventArgs e)
    {
        RootGrid.Loaded -= RootGrid_Loaded;

        if (ViewModel.ShouldShowFirstRun)
        {
            await ShowFirstRunDialogAsync();
        }
    }

    private async System.Threading.Tasks.Task ShowFirstRunDialogAsync()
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
    {
        await ShowIndexedFoldersDialogAsync();
    }

    private async void LauncherHotkey_Click(object sender, RoutedEventArgs e)
    {
        await ShowLauncherHotkeyDialogAsync();
    }

    private async System.Threading.Tasks.Task ShowLauncherHotkeyDialogAsync()
    {
        var currentHotkey = ViewModel.LauncherHotkey;
        var options = ViewModel.SupportedHotkeys;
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

    private async System.Threading.Tasks.Task ShowHotkeyRegistrationFailedDialogAsync(string displayName)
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

    private async System.Threading.Tasks.Task ShowIndexedFoldersDialogAsync()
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

    private async System.Threading.Tasks.Task<string?> PickIndexedFolderPathAsync()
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

    private string GetActiveFilter()
    {
        foreach (var child in FilterPanel.Children)
        {
            if (child is Microsoft.UI.Xaml.Controls.Primitives.ToggleButton toggleButton && toggleButton.IsChecked == true)
            {
                return toggleButton.Tag?.ToString() ?? "All";
            }
        }

        return "All";
    }

    private void FilterButton_Click(object sender, RoutedEventArgs e)
    {
        var clicked = sender as Microsoft.UI.Xaml.Controls.Primitives.ToggleButton;
        foreach (var child in FilterPanel.Children)
        {
            if (child is Microsoft.UI.Xaml.Controls.Primitives.ToggleButton toggleButton && toggleButton != clicked)
            {
                toggleButton.IsChecked = false;
            }
        }

        SearchInput.Focus(FocusState.Programmatic);
        _ = UpdateSearchAsync();
    }

    private void CycleFilter()
    {
        var current = GetActiveFilter();
        var filters = new[] { "All", "Apps", "FilesAndFolders", "Image", "Video" };
        var nextIndex = (Array.IndexOf(filters, current) + 1) % filters.Length;
        SetActiveFilter(filters[nextIndex]);
        _ = UpdateSearchAsync();
    }

    private void SetActiveFilter(string filter)
    {
        foreach (var child in FilterPanel.Children)
        {
            if (child is Microsoft.UI.Xaml.Controls.Primitives.ToggleButton toggleButton)
            {
                toggleButton.IsChecked = filter != "All" && string.Equals(toggleButton.Tag?.ToString(), filter, StringComparison.Ordinal);
            }
        }
    }

    private void ResizeWindow(int widthEpx, int heightEpx)
    {
        var scale = _windowChromeService.GetDpiScale(_hwnd);
        var width = (int)Math.Round(widthEpx * scale);
        var height = (int)Math.Round(heightEpx * scale);

        var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(_hwnd);
        var appWindow = AppWindow.GetFromWindowId(windowId);
        if (appWindow.ClientSize.Width != width || appWindow.ClientSize.Height != height)
        {
            appWindow.ResizeClient(new SizeInt32(width, height));
        }
    }

    private async void SearchInput_TextChanged(object sender, TextChangedEventArgs e)
    {
        await UpdateSearchAsync();
    }

    private async System.Threading.Tasks.Task UpdateSearchAsync()
    {
        var applied = await ViewModel.SearchAsync(SearchInput.Text, GetActiveFilter());
        if (!applied)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(SearchInput.Text) && ViewModel.Results.Count > 0)
        {
            ResultsContainer.Visibility = Visibility.Visible;
            ResultsList.SelectedIndex = 0;
            ResizeWindow((int)(1024 * BaseScale), (int)(600 * BaseScale));
        }
        else
        {
            ResultsContainer.Visibility = Visibility.Collapsed;
            ResizeWindow((int)(1024 * BaseScale), (int)(TopBarHeight + 48 * BaseScale));
        }
    }

    private void SearchInput_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        HandleKeyDown(e);
    }

    private void ResultsList_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        HandleKeyDown(e);
    }

    private void HandleKeyDown(KeyRoutedEventArgs e)
    {
        var ctrlPressed = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Control)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

        if (e.Key == Windows.System.VirtualKey.Escape)
        {
            _windowChromeService.Hide(_hwnd);
            e.Handled = true;
        }
        else if (e.Key == Windows.System.VirtualKey.Tab)
        {
            CycleFilter();
            e.Handled = true;
        }
        else if (e.Key == Windows.System.VirtualKey.Down && ViewModel.Results.Count > 0)
        {
            ResultsList.SelectedIndex = Math.Min(ViewModel.Results.Count - 1, ResultsList.SelectedIndex + 1);
            ResultsList.Focus(FocusState.Programmatic);
            e.Handled = true;
        }
        else if (e.Key == Windows.System.VirtualKey.Up && ViewModel.Results.Count > 0)
        {
            if (ResultsList.SelectedIndex <= 0)
            {
                ResultsList.SelectedIndex = 0;
                SearchInput.Focus(FocusState.Programmatic);
            }
            else
            {
                ResultsList.SelectedIndex--;
            }

            e.Handled = true;
        }
        else if (e.Key == Windows.System.VirtualKey.Enter && ResultsList.SelectedItem is SearchResult result)
        {
            _ = ExecuteAndHideAsync(result, ctrlPressed);
            e.Handled = true;
        }
        else if (e.Key == Windows.System.VirtualKey.C && ctrlPressed && ResultsList.SelectedItem is SearchResult copyResult)
        {
            ViewModel.CopyPath(copyResult);
            e.Handled = true;
        }
    }

    private async void ResultsList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is SearchResult result)
        {
            await ExecuteAndHideAsync(result, revealInExplorer: false);
        }
    }

    private async System.Threading.Tasks.Task ExecuteAndHideAsync(SearchResult result, bool revealInExplorer)
    {
        await ViewModel.ExecuteAsync(result, revealInExplorer);
        _windowChromeService.Hide(_hwnd);
    }

    private void MainWindow_Activated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated)
        {
            _windowChromeService.Hide(_hwnd);
        }
        else
        {
            _windowChromeService.ApplyBorderlessChrome(_hwnd);
        }
    }
}
