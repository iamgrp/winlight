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
    private CancellationTokenSource? _searchDebounceCancellation;

    public MainWindow(MainViewModel viewModel, IHotkeyService hotkeyService, IWindowChromeService windowChromeService)
    {
        ViewModel = viewModel;
        _hotkeyService = hotkeyService;
        _windowChromeService = windowChromeService;
        SelectLauncherHotkeyCommand = new ParameterizedRelayCommand(SelectLauncherHotkey);

        _hwnd = WindowNative.GetWindowHandle(this);
        var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(_hwnd);
        var appWindow = AppWindow.GetFromWindowId(windowId);
        appWindow.SetIcon(AppAssets.ApplicationIconPath);

        var displayArea = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Primary);
        if (displayArea != null)
        {
            BaseScale = Math.Clamp((displayArea.WorkArea.Width / 1920.0) * 0.75, 0.4, 2.0);
        }

        InitializeComponent();
        ConfigureTrayIcon();
        RootGrid.Loaded += RootGrid_Loaded;
        Activated += MainWindow_Activated;

        ConfigurePresenter(appWindow);
        _windowChromeService.ApplyBorderlessChrome(_hwnd);
        _windowChromeService.HideFromTaskbar(_hwnd);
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

    public ICommand SelectLauncherHotkeyCommand { get; }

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
        if (displayArea == null)
        {
            return;
        }

        var center = new PointInt32(
            displayArea.WorkArea.X + (displayArea.WorkArea.Width - appWindow.Size.Width) / 2,
            displayArea.WorkArea.Y + (displayArea.WorkArea.Height - appWindow.Size.Height) / 3);
        appWindow.Move(center);
    }

    private void ToggleVisibility()
    {
        Log.Information("Launcher hotkey invoked. Window visible: {IsVisible}", _windowChromeService.IsVisible(_hwnd));
        if (_windowChromeService.IsVisible(_hwnd))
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
        var requestedHotkey = ViewModel.LauncherHotkey;
        if (TryRegisterAndSaveLauncherHotkey(requestedHotkey))
        {
            return;
        }

        if (!string.Equals(requestedHotkey, HotkeyGesture.DefaultGesture, StringComparison.Ordinal)
            && TryRegisterAndSaveLauncherHotkey(HotkeyGesture.DefaultGesture))
        {
            return;
        }

        foreach (var option in MainViewModel.SupportedHotkeys)
        {
            if (string.Equals(option.Gesture, requestedHotkey, StringComparison.Ordinal)
                || string.Equals(option.Gesture, HotkeyGesture.DefaultGesture, StringComparison.Ordinal))
            {
                continue;
            }

            if (TryRegisterAndSaveLauncherHotkey(option.Gesture))
            {
                return;
            }
        }

        Log.Warning("Failed to register any supported launcher hotkey");
    }

    private bool RegisterLauncherHotkey(string gesture)
        => _hotkeyService.RegisterHotkey(_hwnd, gesture, () => DispatcherQueue.TryEnqueue(ToggleVisibility));

    private bool TryRegisterAndSaveLauncherHotkey(string gesture)
    {
        if (!RegisterLauncherHotkey(gesture))
        {
            return false;
        }

        ViewModel.SaveLauncherHotkey(gesture);
        Log.Information("Registered launcher hotkey {Gesture}", gesture);
        return true;
    }

    private void SelectLauncherHotkey(object? parameter)
    {
        if (parameter is not string gesture)
        {
            return;
        }

        var currentHotkey = ViewModel.LauncherHotkey;
        if (string.Equals(gesture, currentHotkey, StringComparison.Ordinal))
        {
            return;
        }

        if (TryRegisterAndSaveLauncherHotkey(gesture))
        {
            return;
        }

        Log.Warning("Selected launcher hotkey {Gesture} is unavailable; restoring {CurrentHotkey}", gesture, currentHotkey);
        if (!TryRegisterAndSaveLauncherHotkey(currentHotkey))
        {
            TryRegisterAndSaveLauncherHotkey(HotkeyGesture.DefaultGesture);
        }
    }

    private void Window_Closed(object sender, WindowEventArgs args)
    {
        _searchDebounceCancellation?.Cancel();
        _hotkeyService.Dispose();
        DisposeTrayIcon();
        TrayIcon?.Dispose();
        ViewModel.Dispose();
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
                ResizeWindow((int)(1024 * BaseScale), (int)(600 * BaseScale));
                _resultsPanelVisible = true;
            }

            ResultsList.SelectedIndex = 0;
            return;
        }

        if (_resultsPanelVisible)
        {
            ResultsContainer.Visibility = Visibility.Collapsed;
            ResizeWindow((int)(1024 * BaseScale), (int)(TopBarHeight + 48 * BaseScale));
            _resultsPanelVisible = false;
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
