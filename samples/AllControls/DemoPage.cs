// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace AllControls;

/// <summary>What the pages share: the data scale, the deterministic clock and the log of the main window.</summary>
public sealed class DemoContext
{
    /// <summary>The factor applied to the sizes of the generated data sets (1: full; the tests use less).</summary>
    public double DataScale { get; init; } = 1;

    /// <summary>False for screenshots and tests: the live timers do not start, so pictures are stable.</summary>
    public bool Live { get; init; } = true;

    /// <summary>The "current" time of the demo data: fixed, so data and pictures are stable.</summary>
    public DateTime Now { get; } = new(2026, 3, 9, 10, 30, 0);

    /// <summary>Writes to the log of the main window (and the console with --smoke).</summary>
    public Action<string> Log { get; set; } = _ => { };

    /// <summary>A data set size: <paramref name="full"/> scaled, at least <paramref name="minimum"/>.</summary>
    public int Count(int full, int minimum = 20) => Math.Max(Math.Min(minimum, full), (int)Math.Round(full * DataScale));
}

/// <summary>
///  A tab of the sample: a user control built on the first selection of its tab. <see cref="RunSmoke"/> exercises its
///  dynamic actions from code (<c>--smoke</c> and the headless test).
/// </summary>
public abstract class DemoPage : UserControl
{
    protected DemoPage(DemoContext context)
    {
        Context = context;
        Dock = DockStyle.Fill;
        Padding = new Padding(6);
    }

    protected DemoContext Context { get; }

    /// <summary>The counts shown in the status strip of the main window.</summary>
    public virtual string Counts => string.Empty;

    /// <summary>Raised when <see cref="Counts"/> changes.</summary>
    public event EventHandler? CountsChanged;

    protected void NotifyCounts() => CountsChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>Runs the dynamic actions of the page and checks their effect.</summary>
    public abstract void RunSmoke(Smoke smoke);

    /// <summary>A labelled section: a GroupBox docked or placed by the caller.</summary>
    protected static GroupBox Section(string text, DockStyle dock = DockStyle.None)
        => new() { Text = text, Dock = dock, Padding = new Padding(6) };

    /// <summary>A button of a command bar.</summary>
    protected static Button Command(string text, EventHandler click, string? name = null)
    {
        Button button = new() { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(2), Name = name ?? text.Replace(" ", string.Empty, StringComparison.Ordinal) };
        button.Click += click;
        return button;
    }

    /// <summary>A wrapping bar of commands docked at the top.</summary>
    protected static FlowLayoutPanel CommandBar(params Control[] controls)
    {
        FlowLayoutPanel bar = new() { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Padding = new Padding(0, 0, 0, 4) };
        bar.Controls.AddRange(controls);
        return bar;
    }

    /// <summary>
    ///  Puts the splitter of <paramref name="split"/> at a fraction of its size the first time it is laid out at a real
    ///  size (a SplitterDistance or minimum sizes set before the container is sized would be clamped, or throw, at the default 150 pixels).
    /// </summary>
    protected static void SplitAt(SplitContainer split, double fraction, int panel1MinSize = -1, int panel2MinSize = -1)
    {
        void Apply(object? sender, EventArgs e)
        {
            int size = split.Orientation == Orientation.Vertical ? split.Width : split.Height;
            if (size < Math.Max(split.Panel1MinSize, panel1MinSize) + Math.Max(split.Panel2MinSize, panel2MinSize) + split.SplitterWidth + 20)
            {
                return;
            }

            split.SizeChanged -= Apply;
            if (panel1MinSize >= 0)
            {
                split.Panel1MinSize = panel1MinSize;
            }

            if (panel2MinSize >= 0)
            {
                split.Panel2MinSize = panel2MinSize;
            }

            split.SplitterDistance = Math.Clamp((int)(size * fraction), split.Panel1MinSize, size - split.Panel2MinSize - split.SplitterWidth);
        }

        split.SizeChanged += Apply;
        Apply(split, EventArgs.Empty);
    }

    /// <summary>A label sized to its text, aligned with the buttons of a command bar.</summary>
    protected static Label Caption(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(6, 8, 2, 2) };
}

/// <summary>The checks of a smoke run: each step runs in isolation; failures are collected.</summary>
public sealed class Smoke
{
    private string _page = string.Empty;

    public List<string> Failures { get; } = [];

    public int Steps { get; private set; }

    public Action<string> Log { get; set; } = _ => { };

    public void BeginPage(string page) => _page = page;

    /// <summary>Runs <paramref name="action"/>; an exception is a failure.</summary>
    public void Step(string name, Action action)
    {
        Steps++;
        try
        {
            action();
            Log($"  ok   {_page}: {name}");
        }
        catch (Exception exception)
        {
            Failures.Add($"{_page}: {name}: {exception.GetType().Name}: {exception.Message}");
            Log($"  FAIL {_page}: {name}: {exception}");
        }
    }

    /// <summary>A condition that must hold.</summary>
    public static void Check(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException("Check failed: " + message);
        }
    }

    /// <summary>Two values that must be equal.</summary>
    public static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"Check failed: {what}: expected {expected}, got {actual}");
        }
    }
}
