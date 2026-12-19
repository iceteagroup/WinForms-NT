// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Text.Json.Nodes;
using WinFormsNT.Mcp;

namespace System.Windows.Forms.Mcp;

/// <summary>
///  Runs the agent's work on the UI thread, from the pipe's threads (or from the browser's event loop), through
///  <see cref="NTDispatcher"/>: posted work also runs inside nested message loops, so requests are served while a
///  modal dialog is up.
/// </summary>
internal static class McpUi
{
    /// <summary>How long a request waits for the UI thread by default.</summary>
    internal static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Whether the application has a UI thread yet (it created a window or runs a message loop).</summary>
    internal static bool HasUIThread => NTDispatcher.UIThread is not null && NTPlatform.IsInitialized;

    /// <summary>Waits until the application has a UI thread (an application that is still starting).</summary>
    internal static async Task WaitForUIThreadAsync(TimeSpan timeout)
    {
        var watch = Stopwatch.StartNew();
        while (!HasUIThread)
        {
            if (watch.Elapsed > timeout)
            {
                throw new McpToolException("the application has no UI yet (no window was created, no message loop runs)", McpWire.Busy);
            }

            await Task.Delay(50).ConfigureAwait(false);
        }
    }

    /// <summary>Runs <paramref name="work"/> on the UI thread and returns its result.</summary>
    internal static async Task<T> RunAsync<T>(Func<T> work, TimeSpan? timeout = null)
    {
        TimeSpan limit = timeout ?? DefaultTimeout;
        await WaitForUIThreadAsync(limit).ConfigureAwait(false);
        if (NTDispatcher.IsUIThread && OperatingSystem.IsBrowser())
        {
            // The browser has one thread: the work runs at the next pass of the loop.
            await Task.Yield();
        }

        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool started = false;
        NTDispatcher.Post(() =>
        {
            started = true;
            try
            {
                completion.TrySetResult(work());
            }
            catch (Exception ex)
            {
                completion.TrySetException(ex);
            }
        });

        Task finished = await Task.WhenAny(completion.Task, Task.Delay(limit)).ConfigureAwait(false);
        if (finished != completion.Task)
        {
            throw new McpToolException(Volatile.Read(ref started)
                ? $"the request is still running on the UI thread after {limit.TotalSeconds:0} s"
                : $"the UI thread did not take the request within {limit.TotalSeconds:0} s: it is busy or blocked", McpWire.Busy);
        }

        return await completion.Task.ConfigureAwait(false);
    }

    /// <summary>
    ///  Runs an action that may open a modal dialog (a click, a menu item, a key): the result comes when it returns, or
    ///  as soon as a nested message loop runs while it has not returned, with <c>"modal"</c> naming the dialog. The
    ///  requests that follow run inside that loop and address the dialog.
    /// </summary>
    internal static async Task<JsonObject> RunActionAsync(Func<JsonObject> action, TimeSpan? timeout = null)
    {
        TimeSpan limit = timeout ?? DefaultTimeout;
        await WaitForUIThreadAsync(limit).ConfigureAwait(false);
        var completion = new TaskCompletionSource<JsonObject>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool started = false;
        bool returned = false;
        int depth = 0;
        NTDispatcher.Post(() =>
        {
            started = true;
            depth = Application.NTModalDepth;
            try
            {
                completion.TrySetResult(action());
            }
            catch (Exception ex)
            {
                completion.TrySetException(ex);
            }
            finally
            {
                returned = true;
            }
        });

        var watch = Stopwatch.StartNew();
        while (!completion.Task.IsCompleted)
        {
            // A probe: it runs only when a loop runs, and inside the action only when that is a nested loop. A modal
            // loop the action started (a dialog, a native picker, a drag) answers the call; the next requests run in it.
            NTDispatcher.Post(() =>
            {
                if (started && !returned && Application.NTModalDepth > depth)
                {
                    JsonObject modal = McpEngine.ModalForm() is { } form
                        ? McpEngine.DescribeWindow(form)
                        : new JsonObject
                        {
                            ["type"] = "modal-loop",
                            ["note"] = "a modal loop without a WinForms form: a native dialog of the platform (a file picker) or a drag; "
                                + "it ends when the platform's dialog closes",
                        };
                    completion.TrySetResult(new JsonObject { ["modal"] = modal, ["pending"] = "the action continues when the dialog closes" });
                }
            });

            await Task.WhenAny(completion.Task, Task.Delay(100)).ConfigureAwait(false);
            if (watch.Elapsed > limit && !completion.Task.IsCompleted)
            {
                throw new McpToolException(started
                    ? $"the action is still running on the UI thread after {limit.TotalSeconds:0} s"
                    : $"the UI thread did not take the request within {limit.TotalSeconds:0} s: it is busy or blocked", McpWire.Busy);
            }
        }

        return await completion.Task.ConfigureAwait(false);
    }

    /// <summary>
    ///  Waits until the UI is idle: nothing queued, nothing to lay out or paint, for <paramref name="quiet"/> in a row.
    ///  Repeating timers do not count (a clock would never let it be idle).
    /// </summary>
    internal static async Task<bool> WaitIdleAsync(TimeSpan timeout, TimeSpan? quiet = null)
    {
        TimeSpan calm = quiet ?? TimeSpan.FromMilliseconds(150);
        var watch = Stopwatch.StartNew();
        TimeSpan? idleSince = null;
        while (watch.Elapsed < timeout)
        {
            bool idle;
            try
            {
                idle = await RunAsync(IsIdle, timeout - watch.Elapsed).ConfigureAwait(false);
            }
            catch (McpToolException)
            {
                return false;
            }

            if (idle)
            {
                idleSince ??= watch.Elapsed;
                if (watch.Elapsed - idleSince.Value >= calm)
                {
                    return true;
                }
            }
            else
            {
                idleSince = null;
            }

            await Task.Delay(30).ConfigureAwait(false);
        }

        return false;
    }

    /// <summary>Whether nothing is queued (but this check) or waiting to be painted. On the UI thread.</summary>
    internal static bool IsIdle() => !NTDispatcher.HasPendingWork && !NTWindowManager.HasPendingPaint && !NTScrollLayer.HasIdleWork;
}
