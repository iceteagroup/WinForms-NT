// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.ExceptionServices;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Testing;

/// <summary>
///  WinForms NT: runs an application's forms on the headless platform for UI tests, in any test framework: no display,
///  no window manager, the same pixels on every machine. Input goes through the window as the platform delivers it
///  (mouse down and up at the middle of a control, key down, text and key up), so handlers, focus, validation and
///  painting run as for a user.
/// </summary>
/// <remarks>
///  WinForms NT has one UI thread per process: create the app on the thread that runs the test, one app at a time, and
///  run the UI tests of an assembly one after the other (xUnit: a collection, or <c>[assembly:
///  CollectionBehavior(DisableTestParallelization = true)]</c>). An exception a handler throws on the UI thread is thrown
///  again by the call that ran it (<see cref="Click(Control)"/>, <see cref="DoEvents"/>...), so the test fails with it.
/// </remarks>
/// <example>
///  <code>
///  using var app = HeadlessApp.Start();
///  var form = app.Show(new MainForm());
///  app.Type("nameBox", "Linus");
///  app.Click("okButton");
///  Assert.Equal("Hello, Linus", app.Find&lt;Label&gt;("status").Text);
///  app.Screenshot(form).Save("main.png");
///  </code>
/// </example>
public sealed class HeadlessApp : IDisposable
{
    private static HeadlessPlatform? s_platform;
    private static HeadlessApp? s_current;

    private readonly ThreadExceptionEventHandler _onThreadException;
    private ExceptionDispatchInfo? _exception;
    private bool _disposed;

    private HeadlessApp(HeadlessPlatform platform)
    {
        Platform = platform;
        _onThreadException = (_, e) => _exception ??= ExceptionDispatchInfo.Capture(e.Exception);
        Application.ThreadException += _onThreadException;
    }

    /// <summary>The headless platform: the screen size, the windows, the clipboard, the cursor, preferences.</summary>
    public HeadlessPlatform Platform { get; }

    /// <summary>
    ///  Starts the headless platform on the calling thread (the UI thread from now on) with a screen of
    ///  <paramref name="screenSize"/> (default 1280 by 800), reduced motion and English texts.
    /// </summary>
    /// <exception cref="InvalidOperationException">Another <see cref="HeadlessApp"/> is running.</exception>
    public static HeadlessApp Start(Size? screenSize = null)
    {
        if (s_current is not null)
        {
            throw new InvalidOperationException("A HeadlessApp is running: dispose it first (WinForms NT has one UI thread per process).");
        }

        Globalization.CultureInfo.CurrentUICulture = Globalization.CultureInfo.GetCultureInfo("en-US");
        s_platform ??= new HeadlessPlatform(screenSize ?? new Size(1280, 800));
        if (screenSize is { } size && s_platform.SurfaceBounds.Size != size)
        {
            s_platform.ResizeSurface(size);
        }

        NTPlatform.Reset(s_platform);
        NTDispatcher.Reset();
        NTDispatcher.EnsureUIThread();
        s_platform.MouseButtons = MouseButtons.None;
        s_platform.ModifierKeys = Keys.None;
        s_platform.PrefersReducedMotion = true;
        s_platform.AnimationClock = null;
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        return s_current = new HeadlessApp(s_platform);
    }

    /// <summary>Shows a form (not modal), lays it out and paints it; returns it.</summary>
    public T Show<T>(T form) where T : Form
    {
        ArgumentNullException.ThrowIfNull(form);
        ThrowIfDisposed();
        form.Show();
        DoEvents();
        return form;
    }

    /// <summary>Runs pending work: input, layout, timers, <see cref="Control.BeginInvoke(Delegate)"/> calls, painting.</summary>
    public void DoEvents()
    {
        ThrowIfDisposed();
        for (int i = 0; i < 3; i++)
        {
            NTDispatcher.RunOnce(TimeSpan.Zero);
        }

        ThrowPending();
    }

    /// <summary>
    ///  Runs pending work until <paramref name="condition"/> is true (an async load finished, a timer fired), for at most
    ///  <paramref name="timeout"/> (default 5 seconds).
    /// </summary>
    /// <exception cref="TimeoutException">The condition stayed false.</exception>
    public void WaitUntil(Func<bool> condition, TimeSpan? timeout = null)
    {
        ArgumentNullException.ThrowIfNull(condition);
        ThrowIfDisposed();
        Diagnostics.Stopwatch watch = Diagnostics.Stopwatch.StartNew();
        TimeSpan limit = timeout ?? TimeSpan.FromSeconds(5);
        while (!condition())
        {
            if (watch.Elapsed > limit)
            {
                throw new TimeoutException($"The condition was still false after {limit.TotalSeconds:0.#} s.");
            }

            NTDispatcher.RunOnce(TimeSpan.FromMilliseconds(10));
            ThrowPending();
        }
    }

    /// <summary>The open forms, the last shown last.</summary>
    public IReadOnlyList<Form> Forms => [.. Application.OpenForms.Cast<Form>()];

    /// <summary>A control of an open form by its <see cref="Control.Name"/> (the newest form first).</summary>
    /// <exception cref="InvalidOperationException">No open form has such a control.</exception>
    public Control Find(string name) => Find<Control>(name);

    /// <summary>A control of type <typeparamref name="T"/> of an open form by its <see cref="Control.Name"/>.</summary>
    /// <exception cref="InvalidOperationException">No open form has such a control.</exception>
    public T Find<T>(string name) where T : Control
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        foreach (Form form in Forms.Reverse())
        {
            if (form.Name == name && form is T self)
            {
                return self;
            }

            if (form.Controls.Find(name, searchAllChildren: true).OfType<T>().FirstOrDefault() is { } found)
            {
                return found;
            }
        }

        throw new InvalidOperationException($"No open form has a {typeof(T).Name} named '{name}'.");
    }

    /// <summary>Clicks the middle of a control (or the point <paramref name="x"/>, <paramref name="y"/> of its client area).</summary>
    public void Click(Control control, int? x = null, int? y = null, MouseButtons button = MouseButtons.Left)
        => Input(() => NTAutomationInput.Click(NTAutomationInput.At(control, x, y), button));

    /// <summary>Clicks the middle of a control.</summary>
    public void Click(Control control) => Click(control, null, null);

    /// <summary>Clicks the middle of the control named <paramref name="name"/>.</summary>
    public void Click(string name) => Click(Find(name));

    /// <summary>Clicks a tool strip item (a menu item, a toolbar button).</summary>
    public void Click(ToolStripItem item) => Input(() => NTAutomationInput.Click(NTAutomationInput.At(item)));

    /// <summary>Double-clicks the middle of a control.</summary>
    public void DoubleClick(Control control) => Input(() => NTAutomationInput.DoubleClick(NTAutomationInput.At(control)));

    /// <summary>Focuses a control and types <paramref name="text"/> into it, a key at a time (\n is Enter, \t is Tab).</summary>
    public void Type(Control control, string text)
    {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(text);
        Input(() =>
        {
            control.Focus();
            NTAutomationInput.Type(WindowOf(control), text);
        });
    }

    /// <summary>Focuses the control named <paramref name="name"/> and types <paramref name="text"/> into it.</summary>
    public void Type(string name, string text) => Type(Find(name), text);

    /// <summary>
    ///  Presses keys on the focused control of the active form: "Enter", "Escape", "Ctrl+S", "Alt+F4", "Shift+Tab" (the
    ///  names of <see cref="Keys"/>, modifiers joined by '+').
    /// </summary>
    public void Press(string keys)
    {
        ArgumentException.ThrowIfNullOrEmpty(keys);
        Input(() => NTAutomationInput.Press(NTAutomationInput.ActiveWindow(), NTAutomationInput.ParseKeys(keys)));
    }

    /// <summary>The last painted frame of a form's window, as the screen shows it.</summary>
    public Bitmap Screenshot(Form form)
    {
        ArgumentNullException.ThrowIfNull(form);
        DoEvents();
        HeadlessWindow window = (HeadlessWindow)(form.NTOwnWindow ?? throw new InvalidOperationException("The form is not shown.")).Window;
        Bitmap surface = window.Surface ?? throw new InvalidOperationException("The form has not painted yet.");
        return (Bitmap)surface.Clone();
    }

    /// <summary>Saves the last painted frame of a form's window as a PNG file.</summary>
    public void Screenshot(Form form, string path)
    {
        using Bitmap bitmap = Screenshot(form);
        bitmap.Save(path, ImageFormat.Png);
    }

    /// <summary>Closes every form and ends the headless application.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Application.ThreadException -= _onThreadException;
        Application.ResetForTests();
        s_current = null;
    }

    private void Input(Action action)
    {
        ThrowIfDisposed();
        try
        {
            action();
        }
        catch (NTAutomationException e)
        {
            throw new InvalidOperationException(e.Message, e);
        }

        DoEvents();
    }

    private static NTTopLevelWindow WindowOf(Control control)
        => control.NTTopLevel ?? throw new InvalidOperationException($"{control.GetType().Name} '{control.Name}' is not on a shown form.");

    private void ThrowPending()
    {
        if (_exception is { } pending)
        {
            _exception = null;
            pending.Throw();
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
}
