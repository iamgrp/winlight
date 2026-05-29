using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Serilog;
using Winlight.Models;
using Winlight.Services;
using WinRT.Interop;
using WinRT;
using Microsoft.UI.Windowing;
using Windows.Graphics;
using WinUIEx;
using System.Windows.Input;

namespace Winlight;

public class RelayCommand : ICommand
{
    private Action _execute;
    public RelayCommand(Action execute) { _execute = execute; }
    public event EventHandler CanExecuteChanged;
    public bool CanExecute(object parameter) => true;
    public void Execute(object parameter) => _execute();
}

public sealed partial class MainWindow : WinUIEx.WindowEx, INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private WinlightSettings _settings;

    private bool _runAtStartup;
    public bool RunAtStartup
    {
        get => _runAtStartup;
        set { 
            if (_runAtStartup != value) { 
                _runAtStartup = value; 
                if (_settings != null) {
                    _settings.RunAtStartup = value;
                    SettingsManager.SaveSettings(_settings);
                }
                UpdateStartupRegistry(value);
                OnPropertyChanged(); 
            } 
        }
    }

    private bool _enableBackgroundIndexing;
    public bool EnableBackgroundIndexing
    {
        get => _enableBackgroundIndexing;
        set { 
            if (_enableBackgroundIndexing != value) { 
                _enableBackgroundIndexing = value; 
                if (_settings != null) {
                    _settings.EnableBackgroundIndexing = value;
                    SettingsManager.SaveSettings(_settings);
                }
                if (_fileWatcher != null)
                {
                    _fileWatcher.EnableRaisingEvents = value;
                }
                OnPropertyChanged(); 
            } 
        }
    }

    private void UpdateStartupRegistry(bool enable)
    {
        try
        {
            var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
            if (key != null)
            {
                if (enable)
                {
                    string? exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName;
                    if (exePath != null && exePath.EndsWith("Winlight.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        key.SetValue("Winlight", exePath);
                    }
                }
                else
                {
                    key.DeleteValue("Winlight", false);
                }
            }
        }
        catch { }
    }

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern bool SetWindowSubclass(IntPtr hWnd, SubclassProc pfnSubclass, nuint uIdSubclass, IntPtr dwRefData);

    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern bool RemoveWindowSubclass(IntPtr hWnd, SubclassProc pfnSubclass, nuint uIdSubclass);

    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern IntPtr DefSubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
    
    private const int DWMWA_BORDER_COLOR = 34;
    private const int DWMWA_COLOR_NONE = unchecked((int)0xFFFFFFFE);
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_DONOTROUND = 1;
    private const int DWMWA_VISIBLE_FRAME_BORDER_THICKNESS = 37;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    private const int GWL_STYLE = -16;
    private const int WS_BORDER = 0x00800000;
    private const int WS_DLGFRAME = 0x00400000;
    private const int WS_THICKFRAME = 0x00040000;
    private const int WS_CAPTION = WS_BORDER | WS_DLGFRAME;

    private delegate IntPtr SubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam, nuint uIdSubclass, IntPtr dwRefData);

    private SubclassProc _subclassDelegate;
    private IntPtr _hwnd;
    private const int HOTKEY_ID = 9000;
    private const uint MOD_ALT = 0x0001;
    private const uint VK_SPACE = 0x20;
    private const uint WM_HOTKEY = 0x0312;

    public ObservableCollection<SearchResult> Results { get; } = new ObservableCollection<SearchResult>();
    
    public double BaseScale { get; private set; } = 1.0;
    public double TopBarHeight => 64 * BaseScale;
    public double SearchTextSize => 24 * BaseScale;
    public double SearchIconSize => 24 * BaseScale;
    public double FilterSize => 64 * BaseScale;
    public double FilterIconSize => 18 * BaseScale;
    public CornerRadius FilterCornerRadius => new CornerRadius(32 * BaseScale);
    public CornerRadius SearchPillCornerRadius => new CornerRadius(32 * BaseScale);

    private readonly IndexManager _indexManager;
    private readonly AppIndexer _appIndexer;
    private readonly FileIndexer _fileIndexer;
    private FileWatcherService? _fileWatcher;
    private System.Threading.PeriodicTimer? _reconciliationTimer;

    public ICommand ToggleStartupCommand { get; }
    public ICommand ToggleIndexingCommand { get; }
    public ICommand RebuildIndexCommand { get; }
    public ICommand OpenLogsCommand { get; }
    public ICommand ClearLogsCommand { get; }
    public ICommand ExitCommand { get; }

    private double GetDpiScale()
    {
        uint dpi = GetDpiForWindow(_hwnd);
        return dpi / 96.0;
    }

    private void ApplyWindowBorderSettings()
    {
        int style = GetWindowLong(_hwnd, GWL_STYLE);
        style &= ~WS_CAPTION;
        style &= ~WS_THICKFRAME;
        SetWindowLong(_hwnd, GWL_STYLE, style);

        int colorNone = DWMWA_COLOR_NONE;
        DwmSetWindowAttribute(_hwnd, DWMWA_BORDER_COLOR, ref colorNone, sizeof(int));
        
        int cornerPreference = DWMWCP_DONOTROUND;
        DwmSetWindowAttribute(_hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref cornerPreference, sizeof(int));
        
        int borderThickness = 0;
        DwmSetWindowAttribute(_hwnd, DWMWA_VISIBLE_FRAME_BORDER_THICKNESS, ref borderThickness, sizeof(int));
    }

    public MainWindow()
    {
        var logFolder = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Winlight", "Logs");
        System.IO.Directory.CreateDirectory(logFolder);
        
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Debug()
            .WriteTo.File(System.IO.Path.Combine(logFolder, "winlight-.log"), 
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 7)
            .CreateLogger();

        Log.Information("Winlight started");

        _hwnd = WindowNative.GetWindowHandle(this);
        var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(_hwnd);
        var appWindow = Microsoft.UI.Windowing.AppWindow.GetFromWindowId(windowId);
        
        // Calculate BaseScale before InitializeComponent so x:Bind values are ready
        var displayArea = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Primary);
        if (displayArea != null)
        {
            // Calculate scale based on screen width, reduced to keep the UI from becoming too large
            BaseScale = Math.Clamp((displayArea.WorkArea.Width / 1920.0) * 0.75, 0.4, 2.0);
        }

        _settings = SettingsManager.LoadSettings();
        _runAtStartup = _settings.RunAtStartup;
        _enableBackgroundIndexing = _settings.EnableBackgroundIndexing;

        InitializeComponent();
        
        this.Activated += MainWindow_Activated;

        ToggleStartupCommand = new RelayCommand(() => RunAtStartup = !RunAtStartup);
        ToggleIndexingCommand = new RelayCommand(() => EnableBackgroundIndexing = !EnableBackgroundIndexing);
        RebuildIndexCommand = new RelayCommand(async () => await InitializeIndexAsync());
        
        OpenLogsCommand = new RelayCommand(() => {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Winlight", "Logs"), UseShellExecute = true }); } catch { }
        });
        
        ClearLogsCommand = new RelayCommand(() => {
            try { 
                var folder = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Winlight", "Logs");
                foreach (var file in System.IO.Directory.GetFiles(folder, "*.log")) {
                    try { System.IO.File.Delete(file); } catch { }
                }
            } catch { }
        });

        ExitCommand = new RelayCommand(() => {
            TrayIcon?.Dispose();
            Log.Information("Winlight exiting");
            Log.CloseAndFlush();
            Application.Current.Exit();
        });
        
        var presenter = appWindow.Presenter as OverlappedPresenter;
        if (presenter != null)
        {
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsResizable = false;
            presenter.SetBorderAndTitleBar(false, false);
        }

        ApplyWindowBorderSettings();
        this.AppWindow.IsShownInSwitchers = false;

        var scale = GetDpiScale();
        int initialWidth = (int)Math.Round(1024 * BaseScale * scale); // Wider to accommodate floating buttons
        int initialHeight = (int)Math.Round((TopBarHeight + (48 * BaseScale)) * scale); // Top bar + padding
        appWindow.ResizeClient(new SizeInt32(initialWidth, initialHeight));
        CenterWindow(appWindow);

        _subclassDelegate = new SubclassProc(WindowSubClass);
        SetWindowSubclass(_hwnd, _subclassDelegate, 1, IntPtr.Zero);
        
        RegisterHotKey(_hwnd, HOTKEY_ID, MOD_ALT, VK_SPACE);
        
        this.Activated += MainWindow_Activated;

        ResultsList.ItemsSource = Results;
        
        _indexManager = new IndexManager();
        _appIndexer = new AppIndexer();
        _fileIndexer = new FileIndexer();
        
        _ = InitializeIndexAsync();
        StartPeriodicReconciliation();
    }

    private async void StartPeriodicReconciliation()
    {
        _reconciliationTimer = new System.Threading.PeriodicTimer(TimeSpan.FromHours(1));
        try
        {
            while (await _reconciliationTimer.WaitForNextTickAsync())
            {
                await InitializeIndexAsync();
        
                if (_fileWatcher != null)
                {
                    _fileWatcher.EnableRaisingEvents = _enableBackgroundIndexing;
                }
                UpdateStartupRegistry(_runAtStartup);
            }
        }
        catch (Exception ex) 
        { 
            Log.Error(ex, "Periodic reconciliation loop failed");
        }
    }

    private async Task InitializeIndexAsync()
    {
        try
        {
            _indexManager.Initialize();
            
            var apps = await Task.Run(() => _appIndexer.GetApps());
            await _indexManager.InsertOrUpdateAsync(apps);

            var files = await Task.Run(() => _fileIndexer.GetFilesAndFolders());
            await _indexManager.InsertOrUpdateAsync(files);
            
            if (_fileWatcher == null)
            {
                var dirs = new[] {
                    Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
                    Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
                    System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
                };
                _fileWatcher = new FileWatcherService(_indexManager, dirs);
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to initialize index");
        }
    }

    private void CenterWindow(AppWindow appWindow)
    {
        var displayArea = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Primary);
        if (displayArea != null)
        {
            var center = new PointInt32(
                displayArea.WorkArea.X + (displayArea.WorkArea.Width - appWindow.Size.Width) / 2,
                displayArea.WorkArea.Y + (displayArea.WorkArea.Height - appWindow.Size.Height) / 3
            );
            appWindow.Move(center);
        }
    }

    private IntPtr WindowSubClass(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam, nuint uIdSubclass, IntPtr dwRefData)
    {
        if (uMsg == WM_HOTKEY && wParam.ToInt32() == HOTKEY_ID)
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                ToggleVisibility();
            });
        }
        return DefSubclassProc(hWnd, uMsg, wParam, lParam);
    }

    private void ToggleVisibility()
    {
        if (this.AppWindow.IsVisible)
        {
            this.Hide();
        }
        else
        {
            this.Show();
            this.SetForegroundWindow();
            this.BringToFront();
            this.Activate();
            SearchInput.Focus(FocusState.Programmatic);
            SearchInput.SelectAll();
        }
    }

    private void Window_Closed(object sender, WindowEventArgs args)
    {
        UnregisterHotKey(_hwnd, HOTKEY_ID);
        RemoveWindowSubclass(_hwnd, _subclassDelegate, 1);
        _fileWatcher?.Dispose();
        _reconciliationTimer?.Dispose();
    }

    private string GetActiveFilter()
    {
        foreach (var child in FilterPanel.Children)
        {
            if (child is Microsoft.UI.Xaml.Controls.Primitives.ToggleButton tb && tb.IsChecked == true)
            {
                return tb.Tag?.ToString() ?? "All";
            }
        }
        return "All";
    }

    private void FilterButton_Click(object sender, RoutedEventArgs e)
    {
        var clicked = sender as Microsoft.UI.Xaml.Controls.Primitives.ToggleButton;
        foreach (var child in FilterPanel.Children)
        {
            if (child is Microsoft.UI.Xaml.Controls.Primitives.ToggleButton tb && tb != clicked)
            {
                tb.IsChecked = false;
            }
        }
        
        // Return focus to search input so the window doesn't accidentally deactivate
        // if the user clicks a filter and then clicks away
        SearchInput.Focus(FocusState.Programmatic);
        
        SearchInput_TextChanged(this, null!);
    }

    private void ResizeWindow(int widthEpx, int heightEpx)
    {
        var scale = GetDpiScale();
        int width = (int)Math.Round(widthEpx * scale);
        int height = (int)Math.Round(heightEpx * scale);

        var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(_hwnd);
        var appWindow = Microsoft.UI.Windowing.AppWindow.GetFromWindowId(windowId);
        
        if (appWindow.ClientSize.Width != width || appWindow.ClientSize.Height != height)
        {
            appWindow.ResizeClient(new SizeInt32(width, height));
        }
    }

    private async void SearchInput_TextChanged(object sender, TextChangedEventArgs e)
    {
        var query = SearchInput.Text;

        Results.Clear();
        if (!string.IsNullOrWhiteSpace(query))
        {
            try
            {
                var filter = GetActiveFilter();
                var searchResults = await _indexManager.SearchAsync(query, filter);
                foreach (var result in searchResults)
                {
                    Results.Add(result);
                }
            }
            catch (Exception ex) 
            { 
                Log.Error(ex, "Search failed for query: {Query}", query);
            }
            
            if (Results.Count > 0)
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
        var ctrlPressed = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Control).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

        if (e.Key == Windows.System.VirtualKey.Escape)
        {
            this.Hide();
        }
        else if (e.Key == Windows.System.VirtualKey.Down && Results.Count > 0)
        {
            ResultsList.SelectedIndex = 0;
            ResultsList.Focus(FocusState.Programmatic);
        }
        else if (e.Key == Windows.System.VirtualKey.Enter)
        {
            if (ResultsList.SelectedItem is SearchResult result)
            {
                _ = _indexManager.IncrementUsageCountAsync(result.Id);
                if (ctrlPressed) ActionExecutor.RevealInExplorer(result);
                else ActionExecutor.Execute(result);
                this.Hide();
            }
        }
        else if (e.Key == Windows.System.VirtualKey.C && ctrlPressed)
        {
            if (ResultsList.SelectedItem is SearchResult result)
            {
                ActionExecutor.CopyPath(result);
            }
        }
    }

    private void ResultsList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is SearchResult result)
        {
            _ = _indexManager.IncrementUsageCountAsync(result.Id);
            ActionExecutor.Execute(result);
            this.Hide();
        }
    }
    
    private void MainWindow_Activated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated)
        {
            this.Hide();
        }
        else
        {
            ApplyWindowBorderSettings();
        }
    }
}
