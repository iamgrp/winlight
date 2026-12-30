using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows.Automation;
using Winlight.Models;
using Winlight.Services;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Winlight.UiTests;

/// <summary>
/// Runs the real Winlight.exe with its own data and a few files to find, and drives it from outside.
/// </summary>
/// <remarks>
/// Keys are posted to Winlight's own window instead of being typed on the keyboard, so they cannot end up in another program.
/// </remarks>
public sealed partial class WinlightApp : IDisposable
{
    public const string FirstItem = "zqitem one";
    public const string SecondItem = "zqitem two";
    public const string OtherItem = "zqother";
    public const string FolderItem = "zqfolder";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);
    private static readonly string ExePath = Assembly.GetExecutingAssembly()
        .GetCustomAttributes<AssemblyMetadataAttribute>().Single(attribute => attribute.Key == "WinlightExe").Value!;

    private readonly string _profile = $"UiTest-{Guid.NewGuid():N}";
    private readonly string _workFolder;
    private readonly Process? _process;

    public WinlightApp()
        : this(isFirstRun: false)
    {
    }

    internal WinlightApp(bool isFirstRun, params string[] arguments)
    {
        _workFolder = Path.Combine(Path.GetTempPath(), $"Winlight-{_profile}");
        try
        {
            CreateIndexAsync().GetAwaiter().GetResult();
            if (!isFirstRun)
            {
                SaveSettings();
            }

            _process = Start(arguments);
            Window = WaitFor("the window to exist", FindWindow, window => window != IntPtr.Zero);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public IntPtr Window { get; }

    public bool IsVisible => IsWindowVisible(Window);

    public double DpiScale => GetDpiForWindow(Window) / 96d;

    public AutomationElement Root => AutomationElement.FromHandle(Window);

    public string PipeName => $"Winlight-{_profile}";

    public string SearchText
    {
        get => ((ValuePattern)Element("SearchInput").GetCurrentPattern(ValuePattern.Pattern)).Current.Value;
        set => ((ValuePattern)Element("SearchInput").GetCurrentPattern(ValuePattern.Pattern)).SetValue(value);
    }

    /// <summary>The names of the listed results. Each starts with the title.</summary>
    public string[] Results => ResultItems.Select(item => item.Current.Name).ToArray();

    public string? SelectedResult => ResultItems
        .FirstOrDefault(item => ((SelectionItemPattern)item.GetCurrentPattern(SelectionItemPattern.Pattern)).Current.IsSelected)?.Current.Name;

    /// <summary>The message shown in place of results.</summary>
    public string Message => TryElement("StatusText")?.Current.Name ?? string.Empty;

    /// <summary>The titles of the test files that were really opened, oldest first.</summary>
    public string[] OpenedItems => File.Exists(OpenedFile) ? File.ReadAllLines(OpenedFile).Select(line => line.Trim()).ToArray() : [];

    private string OpenedFile => Path.Combine(_workFolder, "opened.txt");

    private IEnumerable<AutomationElement> ResultItems => TryElement("ResultsList")
        ?.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem))
        .Cast<AutomationElement>() ?? [];

    public AutomationElement? TryElement(string automationId)
        => Root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, automationId));

    public AutomationElement Element(string automationId)
        => WaitFor($"{automationId} to exist", () => TryElement(automationId), element => element != null)!;

    /// <summary>Whether the text is on screen, including text that is hidden from screen readers.</summary>
    public bool ShowsText(string text)
    {
        var everything = new CacheRequest { TreeFilter = Automation.RawViewCondition };
        using (everything.Activate())
        {
            return Root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, text)) != null;
        }
    }

    /// <summary>Closes and opens Winlight, so a test starts the same way whatever ran before it.</summary>
    public void Reopen()
    {
        if (IsVisible)
        {
            Press(VirtualKey.Escape);
            WaitUntil("Winlight to close", () => !IsVisible);
        }

        StartAgain();

        // Normally empty already. Making sure keeps one broken behavior from failing every test.
        SearchText = string.Empty;
        WaitUntil("the results to disappear", () => TryElement("ResultsList") == null);
    }

    public bool IsFilterOn(string automationId)
        => ((TogglePattern)Element(automationId).GetCurrentPattern(TogglePattern.Pattern)).Current.ToggleState == ToggleState.On;

    public void SearchFor(string text, string expectedTitle)
    {
        SearchText = text;
        WaitFor($"'{expectedTitle}' to be selected", () => SelectedResult, result => result?.StartsWith(expectedTitle, StringComparison.Ordinal) == true);
    }

    public void Press(VirtualKey key) => Press(key, isRepeat: false);

    /// <summary>Sends what the keyboard sends again and again while a key is held down.</summary>
    public void KeepHolding(VirtualKey key) => Press(key, isRepeat: true);

    private void Press(VirtualKey key, bool isRepeat)
    {
        const nint wasDown = 1 << 30;
        // Winlight is on screen a moment before it takes the keyboard, and until then the outer window may have the focus.
        var focus = WaitFor("Winlight to take the keyboard focus", GetFocusedWindow, window => window != IntPtr.Zero && window != Window);
        PostMessage(focus, WmKeyDown, (nint)key, isRepeat ? 1 | wasDown : 1);
        PostMessage(focus, WmKeyUp, (nint)key, unchecked((nint)0xC0000001));
    }

    /// <summary>Presses a key while Winlight sees others held down. The real keyboard stays as it is.</summary>
    public void Press(VirtualKey key, params VirtualKey[] held)
    {
        const byte down = 0x80;
        var thisThread = GetCurrentThreadId();
        var winlightThread = GetWindowThreadProcessId(Window, out _);
        Assert.True(AttachThreadInput(thisThread, winlightThread, attach: true), "Winlight's keyboard state is out of reach.");
        try
        {
            var before = new byte[256];
            GetKeyboardState(before);
            var during = before.ToArray();
            foreach (var other in held)
            {
                during[(int)other] = down;
            }

            SetKeyboardState(during);
            Press(key);

            // Winlight reads which keys are held when it gets to the message.
            Thread.Sleep(250);
            SetKeyboardState(before);
        }
        finally
        {
            AttachThreadInput(thisThread, winlightThread, attach: false);
        }
    }

    /// <summary>Right-clicks a result with the real mouse.</summary>
    public void RightClick(string title)
    {
        var row = ResultItems.Single(item => item.Current.Name.StartsWith(title, StringComparison.Ordinal)).Current.BoundingRectangle;
        SetCursorPos((int)(row.Left + row.Width / 2), (int)(row.Top + row.Height / 2));
        SendMouse(MouseRightDown, 0, 0, 0, 0);
        SendMouse(MouseRightUp, 0, 0, 0, 0);
    }

    /// <summary>Waits for a menu with exactly these commands, or for no menu.</summary>
    public void WaitForMenu(params string[] commands)
        => WaitFor(
            commands.Length > 0 ? "the menu" : "the menu to close",
            () => string.Join('|', ReadMenu()),
            shown => shown == string.Join('|', commands));

    /// <summary>Does what Windows does when the hotkey is pressed.</summary>
    public void PressHotkey() => PostMessage(Window, WmHotkey, HotkeyId, 0);

    /// <summary>Whether another program can still claim Ctrl+Alt+K, the hotkey in the test settings.</summary>
    public static bool IsHotkeyFree()
    {
        const int testId = 1;
        if (!RegisterHotKey(IntPtr.Zero, testId, ModAlt | ModControl, 'K'))
        {
            return false;
        }

        UnregisterHotKey(IntPtr.Zero, testId);
        return true;
    }

    /// <summary>Starts Winlight again, which shows the one that is already running.</summary>
    public void StartAgain()
    {
        using var second = Start([]);
        Assert.True(second.WaitForExit(Patience), "The second Winlight kept running.");
        WaitUntil("Winlight to open", () => IsVisible);
    }

    public void WaitUntil(string what, Func<bool> condition) => WaitFor(what, condition, isTrue => isTrue);

    public T WaitFor<T>(string what, Func<T> read, Func<T, bool> isExpected)
    {
        var stopwatch = Stopwatch.StartNew();
        while (true)
        {
            T value = default!;
            try
            {
                value = read();
                if (isExpected(value))
                {
                    return value;
                }
            }
            catch (Exception ex) when (ex is ElementNotAvailableException or COMException or InvalidOperationException)
            {
                // The window changed while it was being read.
            }

            if (_process!.HasExited)
            {
                Assert.Fail(Describe($"Winlight closed while waiting for {what}."));
            }

            if (stopwatch.Elapsed > Patience)
            {
                Assert.Fail(Describe($"Waited too long for {what}. Last value: {value}"));
            }

            Thread.Sleep(30);
        }
    }

    public void Dispose()
    {
        if (_process is { HasExited: false })
        {
            _process.Kill();
            _process.WaitForExit();
        }

        _process?.Dispose();
        foreach (var folder in new[] { _workFolder, DataFolder(Environment.SpecialFolder.ApplicationData), DataFolder(Environment.SpecialFolder.LocalApplicationData) })
        {
            try
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, recursive: true);
                }
            }
            catch (IOException)
            {
                // Windows can hold on to a file for a moment. A leftover test folder does no harm.
            }
        }
    }

    private string DataFolder(Environment.SpecialFolder parent) => Path.Combine(Environment.GetFolderPath(parent), $"Winlight-{_profile}");

    /// <summary>
    /// Fills the index with the test files only. Background indexing stays off, so nothing of the user's is read.
    /// </summary>
    private async Task CreateIndexAsync()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_workFolder, "files")).FullName;
        var items = new List<SearchResult>();
        foreach (var title in new[] { FirstItem, SecondItem, OtherItem })
        {
            // Opening one of these writes down its own name, which proves what was opened.
            var file = Path.Combine(folder, title + ".cmd");
            File.WriteAllText(file, "@echo %~n0>> \"%~dp0..\\opened.txt\"\r\n");
            items.Add(IndexedItemFactory.Create(file)!);
        }

        items.Add(IndexedItemFactory.Create(Directory.CreateDirectory(Path.Combine(folder, FolderItem)).FullName)!);
        using var index = new IndexManager(Path.Combine(DataFolder(Environment.SpecialFolder.LocalApplicationData), "index.db"));
        index.Initialize();
        await index.InsertOrUpdateAsync(items);

        // Opened items rank higher, up to a limit. Starting everything at that limit keeps the order the same whatever a test opens.
        foreach (var item in items)
        {
            for (var use = 0; use < 12; use++)
            {
                await index.IncrementUsageCountAsync(item.Id);
            }
        }
    }

    private void SaveSettings()
        => File.WriteAllText(
            Path.Combine(Directory.CreateDirectory(DataFolder(Environment.SpecialFolder.ApplicationData)).FullName, "config.json"),
            JsonSerializer.Serialize(new
            {
                HasCompletedFirstRun = true,
                LauncherHotkey = "Ctrl+Alt+K"
            }));

    private Process Start(string[] arguments)
    {
        Assert.True(File.Exists(ExePath), $"Build Winlight first: {ExePath} does not exist.");
        var startInfo = new ProcessStartInfo(ExePath, arguments) { UseShellExecute = false };
        startInfo.Environment["WINLIGHT_PROFILE"] = _profile;
        startInfo.Environment["DOTNET_STARTUP_HOOKS"] = Assembly.GetExecutingAssembly().Location;
        startInfo.Environment[LayoutProbe.PipeVariable] = PipeName;
        var process = Process.Start(startInfo)!;
        AssignProcessToJobObject(KillOnExitJob.Value, process.Handle);
        return process;
    }

    // The menu has a window of its own.
    private IEnumerable<string> ReadMenu() => AutomationElement.RootElement
        .FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, _process!.Id)).Cast<AutomationElement>()
        .SelectMany(window => window.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem)).Cast<AutomationElement>())
        .Select(command => command.Current.Name)
        .Distinct();

    private IntPtr GetFocusedWindow()
    {
        var info = new GuiThreadInfo { Size = Marshal.SizeOf<GuiThreadInfo>() };
        return GetGUIThreadInfo(GetWindowThreadProcessId(Window, out _), ref info) ? info.Focus : IntPtr.Zero;
    }

    private IntPtr FindWindow()
    {
        var found = IntPtr.Zero;
        EnumWindows(
            (window, _) =>
            {
                GetWindowThreadProcessId(window, out var processId);
                var className = new StringBuilder(64);
                GetClassName(window, className, className.Capacity);
                if (processId == _process!.Id && className.ToString() == "WinUIDesktopWin32WindowClass")
                {
                    found = window;
                }

                return found == IntPtr.Zero;
            },
            IntPtr.Zero);
        return found;
    }

    private string Describe(string problem)
    {
        var description = new StringBuilder(problem);
        try
        {
            description.AppendLine().AppendLine($"Visible: {IsVisible}. Search box found: {TryElement("SearchInput") != null}. Results: {string.Join(" | ", Results)}");
        }
        catch (Exception ex)
        {
            description.AppendLine().AppendLine($"The window could not be read: {ex.Message}");
        }

        var logs = Path.Combine(DataFolder(Environment.SpecialFolder.ApplicationData), "Logs");
        foreach (var log in Directory.Exists(logs) ? Directory.GetFiles(logs) : [])
        {
            using var reader = new StreamReader(new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
            description.AppendLine("Log:").Append(reader.ReadToEnd());
        }

        return description.ToString();
    }
}
