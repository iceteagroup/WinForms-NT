// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>
///  Runs every test on a dedicated UI thread with a fresh headless platform. WinForms-NT has one UI thread per
///  process, so the tests of this assembly run sequentially (see AssemblyInfo).
/// </summary>
public abstract class HeadlessTest : IDisposable
{
    private static readonly HeadlessPlatform s_platform = CreatePlatform();

    private static HeadlessPlatform CreatePlatform()
    {
        HeadlessPlatform platform = new(new Size(1280, 800));
        NTPlatform.Reset(platform);

        // The AutoComplete lists (URL history, recently used files) of the tests are not the user's.
        AutoCompleteHistory.NTFilePathOverride = Path.Combine(Path.GetTempPath(), $"winforms-nt-tests-{Environment.ProcessId}", "AutoCompleteHistory.json");

        // Quit in a ThreadExceptionDialog ends the process (Environment.Exit, as in Windows Forms): in the tests it would
        // silently end the test host, so report it instead (the test that pressed it fails on its own assertions).
        ThreadExceptionDialog.NTExitProcess = exception =>
        {
            QuitPressed = exception;
            Console.Error.WriteLine($"ThreadExceptionDialog Quit pressed in a test (the process would exit): {exception.GetType().Name}: {exception.Message}");
            Console.Error.WriteLine(Environment.StackTrace);
        };
        return platform;
    }

    protected HeadlessTest()
    {
        // The tests check the English texts: the user interface language of the machine (satellite assemblies of
        // System.Windows.Forms) must not change them. Tests of other languages set it themselves.
        Globalization.CultureInfo.CurrentUICulture = Globalization.CultureInfo.DefaultThreadCurrentUICulture = Globalization.CultureInfo.GetCultureInfo("en-US");
        NTPlatform.Reset(s_platform);
        NTDispatcher.Reset();
        NTDispatcher.EnsureUIThread();
        Platform.MouseButtons = MouseButtons.None;
        Platform.ModifierKeys = Keys.None;
        Platform.PrefersOverlayScrollBars = false;
        Platform.PrefersReducedMotion = true;
        Platform.PrefersReducedTransparency = false;
        Glass.ResetPreferSolid();
        Platform.AnimationClock = null;
        Animation.AnimationSettings.ReduceMotion = null;
        Animation.AnimationSettings.ThemeAnimationsEnabled = true;
        Platform.WindowScale = 1f;
        Platform.TextSmoothing = NTTextSmoothing.Grayscale;
        Platform.HasPrimarySelection = false;
        Platform.PrimarySelectionText = null;

        // A web view factory of an earlier test class (a fake engine) must not serve the WebBrowser controls of this one.
        Platform.ResetWebViews();
        NTTextRendering.ClearTypeOverride = null;
    }

    protected static HeadlessPlatform Platform => s_platform;

    /// <summary>The exception of a ThreadExceptionDialog whose Quit was pressed in a test (see CreatePlatform).</summary>
    internal static Exception? QuitPressed { get; set; }

    /// <summary>Processes pending work (layout, timers, invocations, painting).</summary>
    protected static void DoEvents()
    {
        for (int i = 0; i < 3; i++)
        {
            NTDispatcher.RunOnce(TimeSpan.Zero);
        }
    }

    protected static HeadlessWindow WindowOf(Control topLevel)
        => (HeadlessWindow)(topLevel.NTOwnWindow ?? throw new InvalidOperationException("The control has no window.")).Window;

    /// <summary>Saves the last presented frame of a window under artifacts/screenshots for inspection.</summary>
    protected static Bitmap Snapshot(Control topLevel, string name)
    {
        DoEvents();
        Bitmap surface = WindowOf(topLevel).Surface ?? throw new InvalidOperationException("Nothing was presented.");
        string directory = Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(directory);
        surface.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png);
        return surface;
    }

    public void Dispose()
    {
        AutoCompleteHistory.Clear();
        AutoCompleteHistory.Enabled = true;
        Application.ResetForTests();
        GC.SuppressFinalize(this);
    }
}
