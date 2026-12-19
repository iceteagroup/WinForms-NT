// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

// WinForms-NT: the application without nested message loops (docs/WASM.md, "Two modes"). A platform whose own event
// loop drives the application and must never be blocked (a browser without JavaScript Promise Integration) reports
// IPlatform.CanBlock = false: Application.Run, ShowDialog, MessageBox.Show, DoEvents and DoDragDrop throw there, and
// their asynchronous counterparts (RunAsync, ShowDialogAsync, MessageBox.ShowAsync, DoEventsAsync, DoDragDropAsync)
// work on every platform. An asynchronous "modal loop" is a condition checked after each pass of the dispatcher
// (NTBeginWait), where the blocking one is a loop around the dispatcher (RunModalLoop).
public sealed partial class Application
{
    private static readonly List<AsyncWait> s_asyncWaits = [];
    private static int s_asyncModalCount;
    private static bool? s_noBlockingEnvironment;
    private static TaskCompletionSource? s_asyncRun;
    private static ApplicationContext? s_asyncRunContext;

    private sealed class AsyncWait(Func<bool> done, Action<Exception?> completed, int depth, bool modal)
    {
        public Func<bool> Done { get; } = done;
        public Action<Exception?> Completed { get; } = completed;
        public int Depth { get; set; } = depth;
        public bool Modal { get; } = modal;
    }

    /// <summary>
    ///  WinForms-NT: whether the calling code can block in a nested message loop: <see cref="Run()"/>,
    ///  <see cref="Form.ShowDialog()"/>, <see cref="MessageBox"/>.Show, <see cref="DoEvents"/>,
    ///  <see cref="Control.DoDragDrop(object, DragDropEffects)"/>. <see langword="true"/> on every platform except a
    ///  browser without JavaScript Promise Integration (Safari, Firefox, the browsers of iOS), where these methods
    ///  throw <see cref="PlatformNotSupportedException"/> and the asynchronous ones must be used:
    ///  <see cref="RunAsync()"/>, <see cref="Form.ShowDialogAsync()"/>, <see cref="MessageBox"/>.ShowAsync,
    ///  <see cref="DoEventsAsync"/>, <see cref="Control.DoDragDropAsync(object, DragDropEffects)"/>. The asynchronous
    ///  methods work everywhere, so an application written with them runs on every platform.
    /// </summary>
    public static bool CanBlock => !NTNoBlocking && NTPlatform.Current.CanBlock;

    /// <summary>
    ///  Forces <see cref="CanBlock"/> off on a platform that can block (tests of the asynchronous paths on the
    ///  headless backend); also set by the environment variable <c>WINFORMS_NT_NO_BLOCKING=1</c>. The code that pumps
    ///  then calls <see cref="NTPump"/>.
    /// </summary>
    internal static bool NTNoBlocking
    {
        get => s_noBlockingEnvironment ??= Environment.GetEnvironmentVariable("WINFORMS_NT_NO_BLOCKING") is "1" or "true";
        set => s_noBlockingEnvironment = value;
    }

    /// <summary>Throws when <paramref name="api"/>, which blocks, is called where <see cref="CanBlock"/> is <see langword="false"/>.</summary>
    internal static void ThrowIfCannotBlock(string api, string replacement)
    {
        if (!CanBlock)
        {
            throw new PlatformNotSupportedException(string.Format(SR.NTBlockingNotSupported, api, replacement));
        }
    }

    /// <summary>
    ///  One pass of the dispatcher without waiting, for the platforms that cannot block (the browser calls it for each
    ///  event, wakeup and timer) and for the tests that force <see cref="NTNoBlocking"/>. Returns the time until the
    ///  next pass is needed: zero when work is pending, <see langword="null"/> when only an event can bring more.
    /// </summary>
    internal static TimeSpan? NTPump()
    {
        NTDispatcher.RunOnce(TimeSpan.Zero);
        return NTDispatcher.HasPendingWork || NTWindowManager.HasPendingPaint || NTScrollLayer.HasIdleWork
            ? TimeSpan.Zero
            : NTDispatcher.TimeToNextTimer();
    }

    /// <summary>
    ///  The asynchronous counterpart of <see cref="RunModalLoop"/>: <paramref name="done"/> is checked after each pass
    ///  of the dispatcher, and <paramref name="completed"/> runs (on the UI thread, inside the dispatcher) once it
    ///  returns <see langword="true"/>, the application exits, or it throws (the exception is passed on). The waits
    ///  end in the reverse order of their start, and never inside a blocking loop started after them, like nested
    ///  loops would. <paramref name="modal"/> raises EnterThreadModal and LeaveThreadModal.
    /// </summary>
    internal static void NTBeginWait(Func<bool> done, Action<Exception?> completed, bool modal = true)
    {
        NTDispatcher.EnsureUIThread();
        s_asyncWaits.Add(new AsyncWait(done, completed, s_loopDepth, modal));
        if (modal)
        {
            s_asyncModalCount++;
            s_enterModalHandler?.Invoke(null, EventArgs.Empty);
        }

        // A pass follows, also when the condition is already met.
        NTDispatcher.Post(static () => { });
    }

    /// <summary>A task for <see cref="NTBeginWait"/>.</summary>
    internal static Task NTWaitAsync(Func<bool> done, bool modal = true)
    {
        TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        NTBeginWait(
            done,
            exception =>
            {
                if (exception is null)
                {
                    completion.TrySetResult();
                }
                else
                {
                    completion.TrySetException(exception);
                }
            },
            modal);
        return completion.Task;
    }

    /// <summary>Called by the dispatcher after each pass: ends the asynchronous waits that are done, and RunAsync.</summary>
    internal static void NTAfterRunOnce()
    {
        if (s_asyncWaits.Count > 0)
        {
            NTCompleteAsyncWaits(all: false);
        }

        if (s_asyncRun is not null && s_loopDepth == 1)
        {
            if (!s_exitRequested && s_messageLoopCallback is { } callback && !callback())
            {
                s_exitRequested = true;
            }

            if (s_exitRequested)
            {
                EndAsyncRun(null);
            }
        }
    }

    private static void NTCompleteAsyncWaits(bool all)
    {
        while (s_asyncWaits.Count > 0)
        {
            AsyncWait wait = s_asyncWaits[^1];
            Exception? exception = null;
            if (!all)
            {
                if (wait.Depth < s_loopDepth)
                {
                    // A blocking loop (a dialog, DoEvents) started after it is still running.
                    return;
                }

                try
                {
                    if (!s_exitRequested && !wait.Done())
                    {
                        return;
                    }
                }
                catch (Exception ex) when (!ex.IsCriticalException())
                {
                    exception = ex;
                }
            }

            s_asyncWaits.Remove(wait);
            if (wait.Modal)
            {
                s_asyncModalCount--;
            }

            try
            {
                wait.Completed(exception);
            }
            catch (Exception ex) when (!ex.IsCriticalException())
            {
                OnThreadException(ex);
            }

            if (wait.Modal)
            {
                s_leaveModalHandler?.Invoke(null, EventArgs.Empty);
            }
        }
    }

    private static void NTRebaseAsyncWaits()
    {
        foreach (AsyncWait wait in s_asyncWaits)
        {
            wait.Depth++;
        }
    }

    private static void NTResetAsync()
    {
        s_asyncWaits.Clear();
        s_asyncModalCount = 0;
        s_asyncRun = null;
        s_asyncRunContext = null;
        s_noBlockingEnvironment = null;
    }

    /// <summary>
    ///  WinForms-NT: runs the application's message loop without a main form and returns a task that completes when
    ///  the application exits (<see cref="Exit()"/>, <see cref="ExitThread"/>). See <see cref="RunAsync(ApplicationContext)"/>.
    /// </summary>
    public static Task RunAsync() => RunAsyncCore(null);

    /// <summary>
    ///  WinForms-NT: shows <paramref name="mainForm"/> and runs the application's message loop; the task completes
    ///  when the form is closed or the application exits. See <see cref="RunAsync(ApplicationContext)"/>.
    /// </summary>
    public static Task RunAsync(Form mainForm) => RunAsync(new ApplicationContext(mainForm));

    /// <summary>
    ///  WinForms-NT: the asynchronous <see cref="Run(ApplicationContext)"/>, for an application that runs on every
    ///  platform: <c>await Application.RunAsync(new MainForm());</c> in an <c>async Task Main</c>. Where the platform's
    ///  own event loop drives the application (<see cref="CanBlock"/> is <see langword="false"/>: a browser without
    ///  JavaScript Promise Integration) it shows the main form and returns at once a task that completes when the
    ///  application exits. Elsewhere the calling thread has to run the loop, so the method runs it like
    ///  <see cref="Run(ApplicationContext)"/> and returns a completed task when the application has exited. In both
    ///  cases the code after the <see langword="await"/> runs once the application has exited.
    /// </summary>
    public static Task RunAsync(ApplicationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return RunAsyncCore(context);
    }

    private static Task RunAsyncCore(ApplicationContext? context)
    {
        if (CanBlock)
        {
            RunMessageLoop(context);
            return Task.CompletedTask;
        }

        if (s_loopDepth > 0 || s_asyncRun is not null)
        {
            throw new InvalidOperationException(SR.CantNestMessageLoops);
        }

        TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        BeginMessageLoop(context);
        s_asyncRun = completion;
        s_asyncRunContext = context;

        // The first pass (layout and painting of the main form) follows.
        NTDispatcher.Post(static () => { });
        return completion.Task;
    }

    private static void EndAsyncRun(Exception? exception)
    {
        if (s_asyncRun is not { } completion)
        {
            return;
        }

        ApplicationContext? context = s_asyncRunContext;
        s_asyncRun = null;
        s_asyncRunContext = null;
        try
        {
            EndMessageLoop(context);
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            exception ??= ex;
        }

        if (exception is null)
        {
            completion.TrySetResult();
        }
        else
        {
            completion.TrySetException(exception);
        }
    }

    /// <summary>
    ///  WinForms-NT: the asynchronous <see cref="DoEvents"/>: the task completes after the message loop has processed
    ///  the pending events, timers, layout and painting, so <c>await Application.DoEventsAsync();</c> in a long
    ///  operation keeps the user interface alive on every platform. Where <see cref="CanBlock"/> is
    ///  <see langword="true"/> it calls <see cref="DoEvents"/> and returns a completed task.
    /// </summary>
    public static Task DoEventsAsync()
    {
        if (CanBlock)
        {
            DoEvents();
            return Task.CompletedTask;
        }

        // Two passes of the dispatcher: the first one processes the events and paints after its queued callbacks.
        TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        NTDispatcher.Post(() => NTDispatcher.Post(() => completion.TrySetResult()));
        return completion.Task;
    }
}
