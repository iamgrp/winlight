using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace Winlight.UiTests;

/// <summary>
/// Compares sizes, positions, colors, transparency, corners and icons with the layouts in ApprovedLayouts, which a person has agreed to.
/// </summary>
/// <remarks>
/// After a change to the design that is meant to stay, run these tests once with WINLIGHT_APPROVE_LAYOUT=1 to accept it,
/// and review the changed files like any other change.
/// </remarks>
public sealed partial class LayoutTests(WinlightApp app) : IClassFixture<WinlightApp>
{
    private static readonly TimeSpan IconLoadingTime = TimeSpan.FromSeconds(3);

    [Theory]
    [InlineData("empty", "", "Dark")]
    [InlineData("empty", "", "Light")]
    [InlineData("results", "zqitem", "Dark")]
    [InlineData("results", "zqitem", "Light")]
    [InlineData("no-results", "zqnothing", "Dark")]
    public void Window_LooksAsApproved(string state, string text, string theme)
    {
        app.Reopen();
        app.SearchText = text;
        app.WaitUntil("the search to finish", () => state switch
        {
            "results" => app.Results.Length == 2,
            "no-results" => app.Message.Contains(text, StringComparison.Ordinal),
            _ => app.TryElement("ResultsList") == null
        });

        CompareWithApproved($"{state}-{theme.ToLowerInvariant()}", () => LayoutProbe.Read(app.PipeName, theme));
    }

    private static void CompareWithApproved(string name, Func<string> readLayout, [CallerFilePath] string thisFile = "")
    {
        var folder = Path.Combine(Path.GetDirectoryName(thisFile)!, "ApprovedLayouts");
        var approvedFile = Path.Combine(folder, $"{name}.txt");
        var receivedFile = Path.Combine(folder, $"{name}.received.txt");
        if (Environment.GetEnvironmentVariable("WINLIGHT_APPROVE_LAYOUT") == "1")
        {
            Directory.CreateDirectory(folder);
            Thread.Sleep(IconLoadingTime);
            File.WriteAllText(approvedFile, readLayout());
            File.Delete(receivedFile);
            return;
        }

        Assert.True(File.Exists(approvedFile), $"There is no approved layout named {name}.");
        var approved = File.ReadAllLines(approvedFile);
        var stopwatch = Stopwatch.StartNew();
        string actual;
        List<string> differences;
        do
        {
            // The icons of the results appear a moment after the results.
            actual = readLayout();
            differences = FindDifferences(approved, actual.TrimEnd('\n').Split('\n'));
        }
        while (differences.Count > 0 && stopwatch.Elapsed < IconLoadingTime);

        if (differences.Count == 0)
        {
            File.Delete(receivedFile);
            return;
        }

        File.WriteAllText(receivedFile, actual);
        Assert.Fail($"""
            The window no longer looks as approved ({name}):

            {string.Join(Environment.NewLine, differences)}

            If this was not meant to change, undo it. If a person has agreed to the new look, run the layout tests once with
            WINLIGHT_APPROVE_LAYOUT=1 and commit the changed files in ApprovedLayouts.
            """);
    }

    private static List<string> FindDifferences(string[] approved, string[] actual)
    {
        var differences = new List<string>();
        for (var line = 0; line < Math.Max(approved.Length, actual.Length); line++)
        {
            var before = approved.ElementAtOrDefault(line) ?? "(nothing)";
            var after = actual.ElementAtOrDefault(line) ?? "(nothing)";
            if (!IsSameLine(before, after))
            {
                differences.Add($"  approved: {before.Trim()}");
                differences.Add($"  now:      {after.Trim()}");
            }
        }

        return differences;
    }

    /// <summary>Rounding on displays with another scaling can move an element by one pixel. Everything else has to be the same.</summary>
    private static bool IsSameLine(string approved, string actual)
        => Bounds().Replace(approved, string.Empty) == Bounds().Replace(actual, string.Empty)
            && ReadBounds(approved).Zip(ReadBounds(actual)).All(pair => Math.Abs(pair.First - pair.Second) <= 1);

    private static int[] ReadBounds(string line)
        => Bounds().Match(line).Groups.Cast<Group>().Skip(1).Where(group => group.Success)
            .Select(group => int.Parse(group.Value, CultureInfo.InvariantCulture)).ToArray();

    [GeneratedRegex(@"(?<= at )(-?\d+),(-?\d+) size (\d+)x(\d+)")]
    private static partial Regex Bounds();
}
