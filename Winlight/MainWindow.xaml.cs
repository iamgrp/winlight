using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Serilog;
using System.Windows.Input;
using Winlight.Infrastructure;
using Winlight.Models;
using Winlight.Services;
using Winlight.ViewModels;
using Windows.Graphics;
using Windows.System;
using Windows.UI.ViewManagement;
using WinRT.Interop;
using WinUIEx;
using CoreVirtualKeyStates = Windows.UI.Core.CoreVirtualKeyStates;

namespace Winlight;

public sealed partial class MainWindow : WindowEx
{
    private const int SearchDebounceMilliseconds = 16;
    private const double PanelCornerRadius = 22;
    private const double SeparateButtonGap = 10;
    private readonly IHotkeyService _hotkeyService;
    private readonly IWindowChromeService _windowChromeService;
    private readonly IntPtr _hwnd;
    private readonly bool _startHidden;
    private readonly AppWindow _appWindow;
    private LauncherLayout _layout;
    private bool _isFirstRunDialogOpen;
    private int _visibleRows;
    private CancellationTokenSource? _searchDebounceCancellation;
    private Task _latestSearch = Task.CompletedTask;
    private string _latestSearchText = string.Empty;

    public MainWindow(MainViewModel viewModel, IHotkeyService hotkeyService, IWindowChromeService windowChromeService, bool startHidden)
    {
        _startHidden = startHidden;
        ViewModel = viewModel;
        _hotkeyService = hotkeyService;
        _windowChromeService = windowChromeService;
        ShowLauncherCommand = new RelayCommand(ShowLauncher);
        SelectLauncherHotkeyCommand = new ParameterizedRelayCommand(SelectLauncherHotkey);

        _hwnd = WindowNative.GetWindowHandle(this);
        _appWindow = AppWindow.GetFromWindowId(Microsoft.UI.Win32Interop.GetWindowIdFromWindow(_hwnd));
        _appWindow.SetIcon(AppAssets.ApplicationIconPath);
        _layout = CalculateLayout();

        InitializeComponent();
        ConfigureTrayIcon();
        RootGrid.Loaded += RootGrid_Loaded;
        Activated += MainWindow_Activated;

        ConfigurePresenter(_appWindow);
        _windowChromeService.ApplyBorderlessChrome(_hwnd);
        _windowChromeService.HideFromTaskbar(_hwnd);
        AppWindow.IsShownInSwitchers = false;

        PlaceWindow();

        RegisterInitialLauncherHotkey();
        ResultsList.ItemsSource = ViewModel.Results;
        ViewModel.IndexingStateChanged += OnIndexingStateChanged;
        UpdateSuggestion();
        ViewModel.Initialize();
    }

    public MainViewModel ViewModel { get; }

    public ICommand ShowLauncherCommand { get; }

    public ICommand SelectLauncherHotkeyCommand { get; }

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

    private DisplayArea CurrentDisplay => DisplayArea.GetFromWindowId(_appWindow.Id, DisplayAreaFallback.Primary);

    private LauncherLayout CalculateLayout()
    {
        var workArea = CurrentDisplay.WorkArea;
        return LauncherLayout.Calculate(workArea.Width, workArea.Height, _windowChromeService.GetDpiScale(_hwnd), new UISettings().TextScaleFactor);
    }

    private void PlaceWindow()
    {
        SearchRow.Height = _layout.SearchRowHeight;
        ResizeWindow();
        var workArea = CurrentDisplay.WorkArea;
        _appWindow.Move(new PointInt32(
            workArea.X + (workArea.Width - _appWindow.Size.Width) / 2,
            workArea.Y + _layout.Top));
    }

    private void ResizeWindow()
    {
        ApplyShape(isPanel: _visibleRows > 0 || _isFirstRunDialogOpen);
        var height = _isFirstRunDialogOpen ? _layout.DialogHeight : _layout.GetHeight(_visibleRows);
        if (_appWindow.ClientSize.Width != _layout.Width || _appWindow.ClientSize.Height != height)
        {
            _appWindow.ResizeClient(new SizeInt32(_layout.Width, height));
        }
    }

    /// <summary>
    /// Switches between the search box with its separate round buttons, and one panel that holds everything.
    /// </summary>
    private void ApplyShape(bool isPanel)
    {
        var rowHeight = _layout.SearchRowHeight;

        // The first-run dialog dims the whole rectangular window, which would show outside rounded corners.
        var panelRadius = _isFirstRunDialogOpen ? 0 : PanelCornerRadius;
        var corners = new CornerRadius(isPanel ? panelRadius : rowHeight / 2);
        Grid.SetColumnSpan(Panel, isPanel ? 3 : 1);
        Grid.SetRowSpan(Panel, isPanel ? 2 : 1);
        PanelBlur.CornerRadius = corners;
        PanelSurface.CornerRadius = corners;

        SelectedIconSlot.Visibility = isPanel ? Visibility.Visible : Visibility.Collapsed;
        FilterPanel.Spacing = isPanel ? 2 : SeparateButtonGap;
        FilterPanel.Margin = new Thickness(isPanel ? 0 : SeparateButtonGap, 0, 0, 0);
        var buttonSize = isPanel ? 34 : rowHeight;
        foreach (var slot in FilterPanel.Children.Cast<Grid>())
        {
            var blur = (SystemBackdropElement)slot.Children[0];
            var surface = (Border)slot.Children[1];
            var button = (ToggleButton)slot.Children[2];
            slot.Width = buttonSize;
            slot.Height = buttonSize;
            button.CornerRadius = new CornerRadius(buttonSize / 2);
            button.FontSize = isPanel ? 15 : 20;

            // Inside the panel the buttons need no background of their own.
            var ownBackground = isPanel ? Visibility.Collapsed : Visibility.Visible;
            blur.CornerRadius = button.CornerRadius;
            blur.Visibility = ownBackground;
            surface.CornerRadius = button.CornerRadius;
            surface.Visibility = ownBackground;
        }
    }

    /// <summary>
    /// Hides the launcher and clears it, so it always opens as an empty search box.
    /// </summary>
    private void HideLauncher()
    {
        _windowChromeService.Hide(_hwnd);
        SetActiveFilter(SearchFilters.All);
        SearchInput.Text = string.Empty;
        ScheduleSearch(runImmediately: true);
    }

    private void ToggleVisibility()
    {
        if (_windowChromeService.IsVisible(_hwnd) && !_isFirstRunDialogOpen)
        {
            HideLauncher();
            return;
        }

        ShowLauncher();
    }

    public void ShowLauncher()
    {
        // The display or its scaling may have changed while the launcher was hidden.
        var layout = CalculateLayout();
        if (layout != _layout)
        {
            _layout = layout;
            PlaceWindow();
        }

        _windowChromeService.Show(_hwnd);
        _windowChromeService.BringToForeground(_hwnd);
        Activate();
        if (!_isFirstRunDialogOpen)
        {
            SearchInput.Focus(FocusState.Programmatic);
        }
    }

    private void RegisterInitialLauncherHotkey()
    {
        var requested = ViewModel.LauncherHotkey;
        var active = HotkeyGesture.RegisterFirstAvailable(requested, RegisterLauncherHotkey);

        // The saved choice stays as it is, so it works again once the other app lets go of it.
        ViewModel.ActiveHotkey = active;
        if (active == null)
        {
            Log.Warning("Failed to register any supported launcher hotkey");
            NotifyFromTray(
                "No hotkey available",
                "Other apps are using every hotkey Winlight supports. To open Winlight, start it again from the Start menu.");
        }
        else if (!string.Equals(active, requested, StringComparison.Ordinal))
        {
            Log.Warning("Launcher hotkey {Requested} is taken; using {Active}", requested, active);
            NotifyFromTray(
                "Hotkey changed for now",
                $"Another app is using {DisplayName(requested)}. Press {DisplayName(active)} to open Winlight.");
        }
        else
        {
            Log.Information("Registered launcher hotkey {Gesture}", active);
        }
    }

    private static string DisplayName(string gesture) => HotkeyGesture.Normalize(gesture).DisplayName;

    private bool RegisterLauncherHotkey(string gesture)
        => _hotkeyService.RegisterHotkey(_hwnd, gesture, () => DispatcherQueue.TryEnqueue(ToggleVisibility));

    private void SelectLauncherHotkey(object? parameter)
    {
        var previous = ViewModel.ActiveHotkey;
        if (parameter is not string gesture || string.Equals(gesture, previous, StringComparison.Ordinal))
        {
            return;
        }

        if (RegisterLauncherHotkey(gesture))
        {
            ViewModel.SaveLauncherHotkey(gesture);
            Log.Information("Registered launcher hotkey {Gesture}", gesture);
            return;
        }

        var active = HotkeyGesture.RegisterFirstAvailable(previous ?? HotkeyGesture.DefaultGesture, RegisterLauncherHotkey);
        ViewModel.ActiveHotkey = active;
        Log.Warning("Launcher hotkey {Gesture} is taken; using {Active}", gesture, active);
        var message = $"Another app is using {DisplayName(gesture)}.";
        if (active != null)
        {
            message += $" Winlight still opens with {DisplayName(active)}.";
        }

        NotifyFromTray("Hotkey not available", message);
    }

    private void Window_Closed(object sender, WindowEventArgs args)
    {
        ViewModel.IndexingStateChanged -= OnIndexingStateChanged;
        _searchDebounceCancellation?.Cancel();
        _hotkeyService.Dispose();
        DisposeTrayIcon();
        TrayIcon?.Dispose();
        ViewModel.Dispose();
    }

    private void SearchInput_TextChanged(object sender, TextChangedEventArgs e)
    {
        // Pressing Enter may already have started this search.
        if (SearchInput.Text != _latestSearchText)
        {
            PlaceSuggestion(null);
            ScheduleSearch();
        }
    }

    private void ScheduleSearch(bool runImmediately = false)
    {
        _latestSearchText = SearchInput.Text;
        ViewModel.InvalidateSearch();
        _searchDebounceCancellation?.Cancel();
        var cancellation = new CancellationTokenSource();
        _searchDebounceCancellation = cancellation;
        _latestSearch = UpdateSearchAfterDelayAsync(cancellation, runImmediately);
    }

    private async Task UpdateSearchAfterDelayAsync(CancellationTokenSource cancellation, bool runImmediately)
    {
        try
        {
            if (!runImmediately)
            {
                await Task.Delay(SearchDebounceMilliseconds, cancellation.Token);
            }

            if (!cancellation.IsCancellationRequested)
            {
                await UpdateSearchAsync(cancellation.Token);
            }
        }
        catch (OperationCanceledException)
        {
            // A newer input superseded this pending search.
        }
        finally
        {
            if (ReferenceEquals(_searchDebounceCancellation, cancellation))
            {
                _searchDebounceCancellation = null;
            }

            cancellation.Dispose();
        }
    }

    private async Task UpdateSearchAsync(CancellationToken cancellationToken)
    {
        if (await ViewModel.SearchAsync(SearchInput.Text, GetActiveFilter(), cancellationToken))
        {
            ShowResults();
        }
    }

    private void SearchInput_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var ctrlPressed = IsKeyDown(VirtualKey.Control);
        switch (e.Key)
        {
            case VirtualKey.Escape:
                HideLauncher();
                break;
            case VirtualKey.Tab:
                CycleFilter(backwards: IsKeyDown(VirtualKey.Shift));
                break;
            case VirtualKey.Down:
                MoveSelection(1);
                break;
            case VirtualKey.Up:
                MoveSelection(-1);
                break;
            case VirtualKey.Enter when e.KeyStatus.WasKeyDown:
                // Holding Enter down opens only once.
                break;
            case VirtualKey.Enter when ctrlPressed && IsKeyDown(VirtualKey.Shift):
                _ = RunSelectedAsAdminAsync();
                break;
            case VirtualKey.Enter:
                _ = OpenSelectedAsync(revealInExplorer: ctrlPressed);
                break;
            case VirtualKey.C when ctrlPressed && SearchInput.SelectionLength == 0:
                CopySelectedPath();
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private static bool IsKeyDown(VirtualKey key)
        => InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);

    private void MainWindow_Activated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated)
        {
            // The first-run question must stay on screen: the window has no taskbar button to bring it back.
            if (!_isFirstRunDialogOpen)
            {
                HideLauncher();
            }
        }
        else
        {
            _windowChromeService.ApplyBorderlessChrome(_hwnd);
        }
    }
}
