using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Serilog;
using System.Windows.Input;
using Winlight.Infrastructure;
using Winlight.Models;
using Winlight.Services;
using Winlight.ViewModels;
using Windows.Graphics;
using WinRT.Interop;
using WinUIEx;

namespace Winlight;

public sealed partial class MainWindow : WindowEx
{
    private const int SearchDebounceMilliseconds = 16;
    private readonly IHotkeyService _hotkeyService;
    private readonly IWindowChromeService _windowChromeService;
    private readonly IntPtr _hwnd;
    private readonly AppWindow _appWindow;
    private LauncherLayout _layout;
    private bool _isFirstRunDialogOpen;
    private CancellationTokenSource? _searchDebounceCancellation;

    public MainWindow(MainViewModel viewModel, IHotkeyService hotkeyService, IWindowChromeService windowChromeService)
    {
        ViewModel = viewModel;
        _hotkeyService = hotkeyService;
        _windowChromeService = windowChromeService;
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
        ViewModel.Initialize();
    }

    public MainViewModel ViewModel { get; }

    public ICommand SelectLauncherHotkeyCommand { get; }

    public double BaseScale => _layout.Scale;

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

    private DisplayArea CurrentDisplay => DisplayArea.GetFromWindowId(_appWindow.Id, DisplayAreaFallback.Primary);

    private LauncherLayout CalculateLayout()
    {
        var workArea = CurrentDisplay.WorkArea;
        return LauncherLayout.Calculate(workArea.Width, workArea.Height, _windowChromeService.GetDpiScale(_hwnd));
    }

    private void PlaceWindow()
    {
        ResizeWindow();
        var workArea = CurrentDisplay.WorkArea;
        _appWindow.Move(new PointInt32(
            workArea.X + (workArea.Width - _appWindow.Size.Width) / 2,
            workArea.Y + _layout.Top));
    }

    private void ResizeWindow()
    {
        var height = _resultsPanelVisible || _isFirstRunDialogOpen ? _layout.ExpandedHeight : _layout.CollapsedHeight;
        if (_appWindow.ClientSize.Width != _layout.Width || _appWindow.ClientSize.Height != height)
        {
            _appWindow.ResizeClient(new SizeInt32(_layout.Width, height));
        }
    }

    private void ToggleVisibility()
    {
        if (_windowChromeService.IsVisible(_hwnd) && !_isFirstRunDialogOpen)
        {
            _windowChromeService.Hide(_hwnd);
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
            Bindings.Update();
            PlaceWindow();
        }

        _windowChromeService.Show(_hwnd);
        _windowChromeService.BringToForeground(_hwnd);
        Activate();
        if (!_isFirstRunDialogOpen)
        {
            SearchInput.Focus(FocusState.Programmatic);
            SearchInput.SelectAll();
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
        _searchDebounceCancellation?.Cancel();
        _hotkeyService.Dispose();
        DisposeTrayIcon();
        TrayIcon?.Dispose();
        ViewModel.Dispose();
    }

    private bool _resultsPanelVisible;

    private void SearchInput_TextChanged(object sender, TextChangedEventArgs e)
    {
        ScheduleSearch();
    }

    private void ScheduleSearch(bool runImmediately = false)
    {
        ViewModel.InvalidateSearch();
        _searchDebounceCancellation?.Cancel();
        var cancellation = new CancellationTokenSource();
        _searchDebounceCancellation = cancellation;
        _ = UpdateSearchAfterDelayAsync(cancellation, runImmediately);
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
        var query = SearchInput.Text;
        var applied = await ViewModel.SearchAsync(query, GetActiveFilter(), cancellationToken);
        if (!applied)
        {
            return;
        }

        var shouldShowResults = !string.IsNullOrWhiteSpace(query) && ViewModel.Results.Count > 0;
        if (shouldShowResults)
        {
            if (!_resultsPanelVisible)
            {
                ResultsContainer.Visibility = Visibility.Visible;
                _resultsPanelVisible = true;
                ResizeWindow();
            }

            ResultsList.SelectedIndex = 0;
            return;
        }

        if (_resultsPanelVisible)
        {
            ResultsContainer.Visibility = Visibility.Collapsed;
            _resultsPanelVisible = false;
            ResizeWindow();
        }
    }

    private void SearchInput_KeyDown(object sender, KeyRoutedEventArgs e) => HandleKeyDown(e);

    private void ResultsList_KeyDown(object sender, KeyRoutedEventArgs e) => HandleKeyDown(e);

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

    private async Task ExecuteAndHideAsync(SearchResult result, bool revealInExplorer)
    {
        var execution = ViewModel.ExecuteAsync(result, revealInExplorer);
        _windowChromeService.Hide(_hwnd);
        await execution;
    }

    private void MainWindow_Activated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated)
        {
            // The first-run question must stay on screen: the window has no taskbar button to bring it back.
            if (!_isFirstRunDialogOpen)
            {
                _windowChromeService.Hide(_hwnd);
            }
        }
        else
        {
            _windowChromeService.ApplyBorderlessChrome(_hwnd);
        }
    }
}
