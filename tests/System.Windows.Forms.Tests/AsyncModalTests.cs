// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Design;
using System.Windows.Forms.Design;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The asynchronous counterparts of the blocking calls (docs/WASM.md, "Two modes"): Form.ShowDialogAsync,
///  MessageBox.ShowAsync, CommonDialog.ShowDialogAsync, TaskDialog.ShowDialogAsync, Control.DoDragDropAsync,
///  Application.RunAsync and DoEventsAsync run no nested message loop. Each test runs where the platform can block
///  (the desktop) and with blocking forced off (Application.NTNoBlocking: what a browser without JSPI reports), where
///  the blocking calls must throw.
/// </summary>
public class AsyncModalTests : HeadlessTest
{
    public static TheoryData<bool> Modes => new() { false, true };

    /// <summary>Runs a test with the WinForms synchronization context (the continuations of await run in DoEvents).</summary>
    private static void Run(bool noBlocking, Action test)
    {
        SynchronizationContext? previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        Application.NTNoBlocking = noBlocking;
        try
        {
            test();
        }
        finally
        {
            Application.NTNoBlocking = false;
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    /// <summary>The call itself must throw (not the task it would return).</summary>
    private static void ThrowsNow<T>(Func<Task> call)
        where T : Exception
    {
        try
        {
            call();
        }
        catch (T)
        {
            return;
        }

        Assert.Fail($"{typeof(T).Name} was not thrown.");
    }

    private static void Pump(int passes = 4)
    {
        for (int i = 0; i < passes; i++)
        {
            DoEvents();
        }
    }

    private static void Click(Control control)
    {
        Form form = control.FindForm()!;
        Point p = control.PointToScreen(new Point(control.Width / 2, control.Height / 2));
        WindowOf(form).Click(p.X - form.Left, p.Y - form.Top);
    }

    /// <summary>The window coordinates of a point of a control (the window includes the frame of the form).</summary>
    private static Point InWindow(Control control, int x, int y)
    {
        Form form = control.FindForm()!;
        Point p = control.PointToScreen(new Point(x, y));
        return new Point(p.X - form.Left, p.Y - form.Top);
    }

    private static void ClickClient(Form form, int x, int y)
    {
        Point p = InWindow(form, x, y);
        WindowOf(form).Click(p.X, p.Y);
    }

    private static Form CreateOwner()
    {
        Form owner = new() { Text = "Owner", ClientSize = new Size(500, 400) };
        owner.Show();
        owner.Activate();
        DoEvents();
        return owner;
    }

    [Fact]
    public void CanBlock_IsTrueOnTheHeadlessPlatform_AndFalseWhenForcedOff()
    {
        Assert.True(Application.CanBlock);
        Application.NTNoBlocking = true;
        try
        {
            Assert.False(Application.CanBlock);
        }
        finally
        {
            Application.NTNoBlocking = false;
        }
    }

    [Fact]
    public void CanBlock_IsForcedOffByTheEnvironmentVariable()
    {
        Environment.SetEnvironmentVariable("WINFORMS_NT_NO_BLOCKING", "1");
        try
        {
            // The variable is read once: ResetForTests forgets the value read.
            Application.ResetForTests();
            Assert.False(Application.CanBlock);
            Assert.Throws<PlatformNotSupportedException>(Application.DoEvents);
        }
        finally
        {
            Environment.SetEnvironmentVariable("WINFORMS_NT_NO_BLOCKING", null);
            Application.ResetForTests();
        }

        Assert.True(Application.CanBlock);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void ShowDialogAsync_ShowsAModalDialog_AndCompletesWithItsResult(bool noBlocking) => Run(noBlocking, () =>
    {
        using Form owner = CreateOwner();
        using Form dialog = new() { Text = "Dialog", ClientSize = new Size(300, 200) };
        Button ok = new() { Text = "OK", DialogResult = DialogResult.OK, Bounds = new Rectangle(10, 10, 80, 30) };
        dialog.Controls.Add(ok);
        dialog.AcceptButton = ok;
        List<string> events = [];
        dialog.Shown += (s, e) => events.Add("Shown");
        dialog.FormClosing += (s, e) => events.Add($"FormClosing {e.CloseReason}");
        dialog.FormClosed += (s, e) => events.Add("FormClosed");
        int enterModal = 0, leaveModal = 0;
        EventHandler enter = (s, e) => enterModal++;
        EventHandler leave = (s, e) => leaveModal++;
        Application.EnterThreadModal += enter;
        Application.LeaveThreadModal += leave;
        try
        {
            Task<DialogResult> task = dialog.ShowDialogAsync(owner);

            // Nothing happened yet: the dialog is shown by the loop, and the call did not block.
            Assert.False(dialog.Visible);
            Pump();
            Assert.False(task.IsCompleted);
            Assert.True(dialog.Visible);
            Assert.True(dialog.Modal);
            Assert.Same(owner, dialog.Owner);
            Assert.Same(dialog, Form.ActiveForm);
            Assert.True(owner.NTOwnWindow!.ModalBlocked);
            Assert.Equal(1, enterModal);
            Assert.Equal(["Shown"], events);

            // The owner does not take input while the dialog is open.
            bool ownerClicked = false;
            owner.MouseDown += (s, e) => ownerClicked = true;
            ClickClient(owner, 50, 50);
            Assert.False(ownerClicked);

            Click(ok);
            Pump();
            Assert.True(task.IsCompletedSuccessfully);
            Assert.Equal(DialogResult.OK, task.Result);
            Assert.Equal(DialogResult.OK, dialog.DialogResult);
            Assert.Equal(["Shown", "FormClosing None", "FormClosed"], events);

            // Hidden, not disposed; the owner is enabled and active again.
            Assert.False(dialog.Visible);
            Assert.False(dialog.IsDisposed);
            Assert.False(dialog.Modal);
            Assert.Null(dialog.Owner);
            Assert.False(owner.NTOwnWindow!.ModalBlocked);
            Assert.Same(owner, Form.ActiveForm);
            Assert.Equal(1, leaveModal);
            ClickClient(owner, 50, 50);
            Assert.True(ownerClicked);

            // The dialog can be shown again.
            Task<DialogResult> again = dialog.ShowDialogAsync(owner);
            Pump();
            Assert.True(dialog.Visible);
            dialog.Close();
            Pump();
            Assert.Equal(DialogResult.Cancel, again.Result);
        }
        finally
        {
            Application.EnterThreadModal -= enter;
            Application.LeaveThreadModal -= leave;
        }
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void ShowDialogAsync_WithoutOwner_UsesTheActiveForm_AndEscapeCancels(bool noBlocking) => Run(noBlocking, () =>
    {
        using Form owner = CreateOwner();
        using Form dialog = new() { ClientSize = new Size(300, 200) };
        Button cancel = new() { Text = "Cancel", DialogResult = DialogResult.Cancel, Bounds = new Rectangle(10, 10, 80, 30) };
        dialog.Controls.Add(cancel);
        dialog.CancelButton = cancel;
        Task<DialogResult> task = dialog.ShowDialogAsync();
        Pump();
        Assert.True(dialog.Modal);
        Assert.Same(owner, dialog.Owner);
        WindowOf(dialog).KeyPress(Keys.Escape);
        Pump();
        Assert.Equal(DialogResult.Cancel, task.Result);
        Assert.Same(owner, Form.ActiveForm);
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void ShowDialogAsync_FormClosingCanCancelTheClose(bool noBlocking) => Run(noBlocking, () =>
    {
        using Form owner = CreateOwner();
        using Form dialog = new() { ClientSize = new Size(300, 200) };
        bool allow = false;
        int closing = 0, closed = 0;
        dialog.FormClosing += (s, e) =>
        {
            closing++;
            e.Cancel = !allow;
        };
        dialog.FormClosed += (s, e) => closed++;
        Task<DialogResult> task = dialog.ShowDialogAsync(owner);
        Pump();

        dialog.DialogResult = DialogResult.Yes;
        Pump();
        Assert.False(task.IsCompleted);
        Assert.True(dialog.Visible);
        Assert.Equal(DialogResult.None, dialog.DialogResult);
        Assert.True(closing >= 1);
        Assert.Equal(0, closed);

        allow = true;
        dialog.DialogResult = DialogResult.Yes;
        Pump();
        Assert.Equal(DialogResult.Yes, task.Result);
        Assert.Equal(1, closed);
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void ShowDialogAsync_NestedDialogs_CloseInReverseOrder(bool noBlocking) => Run(noBlocking, () =>
    {
        using Form owner = CreateOwner();
        using Form first = new() { Text = "First", ClientSize = new Size(300, 200) };
        using Form second = new() { Text = "Second", ClientSize = new Size(200, 100) };
        Task<DialogResult> firstTask = first.ShowDialogAsync(owner);
        Pump();
        Task<DialogResult> secondTask = second.ShowDialogAsync(first);
        Pump();
        Assert.True(first.Visible && second.Visible);
        Assert.True(first.NTOwnWindow!.ModalBlocked);
        Assert.True(owner.NTOwnWindow!.ModalBlocked);
        Assert.Same(second, Form.ActiveForm);

        // The outer dialog asked to close while the inner one is open: it ends after the inner one, as with nested loops.
        first.DialogResult = DialogResult.OK;
        Pump();
        Assert.False(firstTask.IsCompleted);
        Assert.False(secondTask.IsCompleted);

        second.DialogResult = DialogResult.Retry;
        Pump();
        Assert.Equal(DialogResult.Retry, secondTask.Result);
        Assert.Equal(DialogResult.OK, firstTask.Result);
        Assert.False(owner.NTOwnWindow!.ModalBlocked);
        Assert.Same(owner, Form.ActiveForm);
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void ShowDialogAsync_Throws_WhenAlreadyShownAsync_AndReportsInvalidStatesInTheTask(bool noBlocking) => Run(noBlocking, () =>
    {
        using Form owner = CreateOwner();
        using Form dialog = new() { ClientSize = new Size(300, 200) };
        Task<DialogResult> task = dialog.ShowDialogAsync(owner);
        ThrowsNow<InvalidOperationException>(() => dialog.ShowDialogAsync(owner));
        ThrowsNow<InvalidOperationException>(() => dialog.ShowAsync());
        Pump();
        ThrowsNow<InvalidOperationException>(() => dialog.ShowDialogAsync(owner));
        dialog.Close();
        Pump();
        Assert.True(task.IsCompletedSuccessfully);

        // A visible form cannot be shown as a dialog: the task is faulted (the form is shown by the loop).
        using Form visible = new();
        visible.Show();
        Task<DialogResult> faulted = visible.ShowDialogAsync(owner);
        Pump();
        Assert.True(faulted.IsFaulted);
        Assert.IsType<InvalidOperationException>(faulted.Exception!.InnerException);
        Assert.False(owner.NTOwnWindow!.ModalBlocked);

        // And it can be shown again once hidden.
        visible.Hide();
        Task<DialogResult> shown = visible.ShowDialogAsync(owner);
        Pump();
        Assert.True(visible.Modal);
        visible.Close();
        Pump();
        Assert.Equal(DialogResult.Cancel, shown.Result);
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void ShowDialogAsync_DisposedWhileOpen_Completes(bool noBlocking) => Run(noBlocking, () =>
    {
        using Form owner = CreateOwner();
        Form dialog = new() { ClientSize = new Size(300, 200) };
        Task<DialogResult> task = dialog.ShowDialogAsync(owner);
        Pump();
        dialog.Dispose();
        Pump();
        Assert.True(task.IsCompleted);
        Assert.False(owner.NTOwnWindow!.ModalBlocked);
    });

    [Fact]
    public void ShowDialog_StillBlocks_AndMixesWithAsyncDialogs() => Run(false, () =>
    {
        using Form owner = CreateOwner();
        using Form asyncDialog = new() { Text = "Async", ClientSize = new Size(300, 200) };
        using Form blocking = new() { Text = "Blocking", ClientSize = new Size(200, 100) };
        Task<DialogResult> task = asyncDialog.ShowDialogAsync(owner);
        Pump();

        // A blocking dialog over the asynchronous one: the asynchronous one is asked to close meanwhile and ends only
        // after the blocking loop has returned.
        bool completedInside = true;
        blocking.Shown += (s, e) => blocking.BeginInvoke(() =>
        {
            asyncDialog.DialogResult = DialogResult.OK;
            blocking.BeginInvoke(() => blocking.BeginInvoke(() =>
            {
                completedInside = task.IsCompleted;
                blocking.DialogResult = DialogResult.Ignore;
            }));
        });
        Assert.Equal(DialogResult.Ignore, blocking.ShowDialog(asyncDialog));
        Assert.False(completedInside);
        Pump();
        Assert.Equal(DialogResult.OK, task.Result);
        Assert.False(owner.NTOwnWindow!.ModalBlocked);
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void MessageBox_ShowAsync_ReturnsTheButtonClicked(bool noBlocking) => Run(noBlocking, () =>
    {
        using Form owner = CreateOwner();
        (MessageBoxButtons Buttons, string Text, DialogResult Result)[] cases =
        [
            (MessageBoxButtons.OK, "OK", DialogResult.OK),
            (MessageBoxButtons.OKCancel, "Cancel", DialogResult.Cancel),
            (MessageBoxButtons.YesNo, "Yes", DialogResult.Yes),
            (MessageBoxButtons.YesNo, "No", DialogResult.No),
            (MessageBoxButtons.YesNoCancel, "Cancel", DialogResult.Cancel),
            (MessageBoxButtons.RetryCancel, "Retry", DialogResult.Retry),
            (MessageBoxButtons.AbortRetryIgnore, "Ignore", DialogResult.Ignore),
            (MessageBoxButtons.CancelTryContinue, "Continue", DialogResult.Continue),
        ];
        foreach ((MessageBoxButtons buttons, string text, DialogResult expected) in cases)
        {
            NTMessageBoxForm? box = null;
            EventHandler<NTMessageBoxForm> showing = (s, form) => box = form;
            MessageBox.NTShowing += showing;
            try
            {
                Task<DialogResult> task = MessageBox.ShowAsync(owner, "Message", "Caption", buttons, MessageBoxIcon.Question);
                Pump();
                Assert.NotNull(box);
                Assert.False(task.IsCompleted);
                Assert.True(box.Visible);
                Assert.Equal("Caption", box.Text);
                Assert.True(owner.NTOwnWindow!.ModalBlocked);
                Click(box.NTButtons.Single(b => b.Text.Replace("&", "") == text));
                Pump();
                Assert.True(task.IsCompletedSuccessfully, $"{buttons} {text}");
                Assert.Equal(expected, task.Result);
                Assert.True(box.IsDisposed);
                Assert.False(owner.NTOwnWindow!.ModalBlocked);
            }
            finally
            {
                MessageBox.NTShowing -= showing;
            }
        }
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void MessageBox_ShowAsync_DefaultButtonAndEscape(bool noBlocking) => Run(noBlocking, () =>
    {
        using Form owner = CreateOwner();
        NTMessageBoxForm? box = null;
        EventHandler<NTMessageBoxForm> showing = (s, form) => box = form;
        MessageBox.NTShowing += showing;
        try
        {
            // Enter presses the default button (the second one here).
            Task<DialogResult> task = MessageBox.ShowAsync("Delete?", "Caption", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            Pump();
            WindowOf(box!).KeyPress(Keys.Enter);
            Pump();
            Assert.Equal(DialogResult.No, task.Result);

            // Escape is Cancel when there is a Cancel button.
            task = MessageBox.ShowAsync(owner, "Delete?", "Caption", MessageBoxButtons.OKCancel);
            Pump();
            WindowOf(box!).KeyPress(Keys.Escape);
            Pump();
            Assert.Equal(DialogResult.Cancel, task.Result);

            // The overloads without an owner and with text only.
            task = MessageBox.ShowAsync("Text only");
            Pump();
            Assert.Equal(string.Empty, box!.Text);
            WindowOf(box).KeyPress(Keys.Enter);
            Pump();
            Assert.Equal(DialogResult.OK, task.Result);
        }
        finally
        {
            MessageBox.NTShowing -= showing;
        }

        // The same argument checks as MessageBox.Show.
        ThrowsNow<InvalidEnumArgumentException>(() => MessageBox.ShowAsync("x", "y", (MessageBoxButtons)99));
    });

    [Fact]
    public void MessageBox_ShowAsync_HasTheOverloadsOfShow()
    {
        static string Signature(Reflection.MethodInfo m) => string.Join(",", m.GetParameters().Select(p => p.ParameterType.Name));
        string[] show = [.. typeof(MessageBox).GetMethods().Where(m => m.Name == "Show").Select(Signature).Order()];
        string[] showAsync = [.. typeof(MessageBox).GetMethods().Where(m => m.Name == "ShowAsync").Select(Signature).Order()];
        Assert.Equal(21, show.Length);
        Assert.Equal(show, showAsync);
        Assert.All(typeof(MessageBox).GetMethods().Where(m => m.Name == "ShowAsync"), m => Assert.Equal(typeof(Task<DialogResult>), m.ReturnType));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void ColorDialog_ShowDialogAsync_SetsTheColorOnOK_AndKeepsItOnCancel(bool noBlocking) => Run(noBlocking, () =>
    {
        using Form owner = CreateOwner();
        using ColorDialog dialog = new() { Color = Color.Red };
        Form? form = null;
        EventHandler<Form> showing = (s, f) => form = f;
        CommonDialog.NTShowing += showing;
        try
        {
            Task<DialogResult> task = dialog.ShowDialogAsync(owner);
            Pump();
            Assert.NotNull(form);
            Assert.True(form.Visible);
            Assert.False(task.IsCompleted);

            // A second ShowDialogAsync while the dialog is open: Cancel, like ShowDialog.
            Assert.Equal(DialogResult.Cancel, dialog.ShowDialogAsync(owner).Result);

            form.DialogResult = DialogResult.Cancel;
            Pump();
            Assert.Equal(DialogResult.Cancel, task.Result);
            Assert.Equal(Color.Red.ToArgb(), dialog.Color.ToArgb());
            Assert.True(form.IsDisposed);

            form = null;
            task = dialog.ShowDialogAsync();
            Pump();
            Assert.NotNull(form);
            ((Button)form!.AcceptButton!).PerformClick();
            Pump();
            Assert.Equal(DialogResult.OK, task.Result);
            Assert.Equal(Color.Red.ToArgb(), dialog.Color.ToArgb());
        }
        finally
        {
            CommonDialog.NTShowing -= showing;
        }
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void CommonDialogs_ShowDialogAsync_EveryBuiltInDialogShowsItsForm(bool noBlocking) => Run(noBlocking, () =>
    {
        using Form owner = CreateOwner();
        using Drawing.Printing.PrintDocument document = new();
        CommonDialog[] dialogs =
        [
            new ColorDialog(),
            new FontDialog(),
            new FolderBrowserDialog(),
            new OpenFileDialog(),
            new SaveFileDialog(),
            new PrintDialog { Document = document, UseEXDialog = true },
            new PageSetupDialog { Document = document },
        ];
        foreach (CommonDialog dialog in dialogs)
        {
            Form? form = null;
            EventHandler<Form> showing = (s, f) => form ??= f;
            CommonDialog.NTShowing += showing;
            try
            {
                Task<DialogResult> task = dialog.ShowDialogAsync(owner);
                Pump();
                Assert.True(form is { Visible: true, Modal: true }, dialog.GetType().Name);
                Assert.False(task.IsCompleted);
                form!.Close();
                Pump();
                Assert.True(task.IsCompletedSuccessfully, dialog.GetType().Name);
                Assert.Equal(DialogResult.Cancel, task.Result);
                Assert.False(owner.NTOwnWindow!.ModalBlocked);
            }
            finally
            {
                CommonDialog.NTShowing -= showing;
                dialog.Dispose();
            }
        }
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void SaveFileDialog_ShowDialogAsync_OverwritePromptIsAnsweredWithoutBlocking(bool noBlocking) => Run(noBlocking, () =>
    {
        string directory = Path.Combine(Path.GetTempPath(), $"wfnt-async-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        string existing = Path.Combine(directory, "report.txt");
        File.WriteAllText(existing, "x");
        try
        {
            using Form owner = CreateOwner();
            using SaveFileDialog dialog = new() { InitialDirectory = directory, FileName = "report.txt", OverwritePrompt = true };
            Form? form = null;
            NTMessageBoxForm? prompt = null;
            EventHandler<Form> showing = (s, f) => form = f;
            EventHandler<NTMessageBoxForm> prompting = (s, f) => prompt = f;
            CommonDialog.NTShowing += showing;
            MessageBox.NTShowing += prompting;
            try
            {
                Task<DialogResult> task = dialog.ShowDialogAsync(owner);
                Pump();

                // Save: the overwrite prompt; No keeps the dialog open.
                Button save = ((NTFileDialogForm)form!).NTOkButton;
                if (noBlocking)
                {
                    save.PerformClick();
                    Pump();
                    Assert.NotNull(prompt);
                    Click(prompt.NTButtons.Single(b => b.Text.Replace("&", "") == "No"));
                    Pump();
                    Assert.False(task.IsCompleted);
                    Assert.True(form.Visible);

                    prompt = null;
                    save.PerformClick();
                    Pump();
                    Click(prompt!.NTButtons.Single(b => b.Text.Replace("&", "") == "Yes"));
                    Pump();
                }
                else
                {
                    // The prompt blocks inside the click: answer it from its Shown event.
                    MessageBox.NTShowing += Answer;
                    try
                    {
                        save.PerformClick();
                    }
                    finally
                    {
                        MessageBox.NTShowing -= Answer;
                    }

                    Pump();

                    static void Answer(object? sender, NTMessageBoxForm box)
                        => box.Shown += (s, e) => box.BeginInvoke(() => Click(box.NTButtons.Single(b => b.Text.Replace("&", "") == "Yes")));
                }

                Assert.True(task.IsCompletedSuccessfully);
                Assert.Equal(DialogResult.OK, task.Result);
                Assert.Equal(existing, dialog.FileName);
            }
            finally
            {
                CommonDialog.NTShowing -= showing;
                MessageBox.NTShowing -= prompting;
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void TaskDialog_ShowDialogAsync_CompletesWithTheButton(bool noBlocking) => Run(noBlocking, () =>
    {
        using Form owner = CreateOwner();
        TaskDialogButton yes = TaskDialogButton.Yes, no = TaskDialogButton.No;
        TaskDialogPage page = new() { Caption = "Task", Heading = "Heading", Buttons = { yes, no } };
        bool created = false, destroyed = false;
        page.Created += (s, e) => created = true;
        page.Destroyed += (s, e) => destroyed = true;
        Task<TaskDialogButton> task = TaskDialog.ShowDialogAsync(owner, page);
        Pump();
        Assert.False(task.IsCompleted);
        Assert.True(created);
        Assert.NotNull(page.BoundDialog);
        Assert.True(owner.NTOwnWindow!.ModalBlocked);
        no.PerformClick();
        Pump();
        Assert.True(task.IsCompletedSuccessfully);
        Assert.Same(no, task.Result);
        Assert.True(destroyed);
        Assert.Null(page.BoundDialog);
        Assert.False(owner.NTOwnWindow!.ModalBlocked);
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void DoDragDropAsync_RaisesTheDragEvents_AndCompletesWithTheEffect(bool noBlocking) => Run(noBlocking, () =>
    {
        using Form form = new() { ClientSize = new Size(400, 300) };
        Panel source = new() { Bounds = new Rectangle(10, 10, 100, 100) };
        Panel target = new() { Bounds = new Rectangle(200, 10, 150, 150), AllowDrop = true };
        form.Controls.AddRange([source, target]);
        form.Show();
        DoEvents();
        List<string> events = [];
        target.DragEnter += (s, e) =>
        {
            events.Add("DragEnter");
            e.Effect = DragDropEffects.Copy;
        };
        target.DragOver += (s, e) => e.Effect = DragDropEffects.Copy;
        target.DragDrop += (s, e) => events.Add($"DragDrop {e.Data!.GetData(DataFormats.Text)}");
        target.DragLeave += (s, e) => events.Add("DragLeave");

        Task<DragDropEffects>? task = null;
        source.MouseDown += (s, e) => task = source.DoDragDropAsync("payload", DragDropEffects.Copy | DragDropEffects.Move);
        HeadlessWindow window = WindowOf(form);
        Point from = InWindow(source, 20, 20);
        Point to = InWindow(target, 20, 20);

        // The mouse handler returns at once: the drag goes on in the loop.
        window.MouseDown(from.X, from.Y);
        Assert.NotNull(task);
        Assert.False(task.IsCompleted);
        Assert.True(NTDragDrop.IsDragging);
        Pump();
        Assert.False(task.IsCompleted);

        // A second drag while one is in progress does nothing.
        Assert.Equal(DragDropEffects.None, source.DoDragDropAsync("other", DragDropEffects.Copy).Result);

        window.MouseMove(to.X, to.Y);
        window.MouseMove(to.X + 1, to.Y);
        Pump();
        Assert.False(task.IsCompleted);
        window.MouseUp(to.X + 1, to.Y);
        Pump();
        Assert.True(task.IsCompletedSuccessfully);
        Assert.Equal(DragDropEffects.Copy, task.Result);
        Assert.Equal(["DragEnter", "DragDrop payload"], events);
        Assert.False(NTDragDrop.IsDragging);

        // Released outside a target: no effect.
        events.Clear();
        task = null;
        window.MouseDown(from.X, from.Y);
        window.MouseMove(from.X + 30, from.Y + 150);
        window.MouseUp(from.X + 30, from.Y + 150);
        Pump();
        Assert.Equal(DragDropEffects.None, task!.Result);
        Assert.Empty(events);
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void DoEventsAsync_CompletesAfterTheLoopProcessedThePendingWork(bool noBlocking) => Run(noBlocking, () =>
    {
        using Form form = CreateOwner();
        bool posted = false;
        form.BeginInvoke(() => posted = true);
        Task task = Application.DoEventsAsync();
        if (noBlocking)
        {
            Assert.False(task.IsCompleted);
            Pump();
        }

        Assert.True(task.IsCompletedSuccessfully);
        Assert.True(posted);
    });

    [Fact]
    public void RunAsync_WithoutBlocking_ReturnsAtOnce_AndCompletesWhenTheMainFormCloses() => Run(true, () =>
    {
        Form main = new() { Text = "Main" };
        bool threadExit = false, applicationExit = false;
        EventHandler onThreadExit = (s, e) => threadExit = true;
        EventHandler onExit = (s, e) => applicationExit = true;
        Application.ThreadExit += onThreadExit;
        Application.ApplicationExit += onExit;
        try
        {
            Task task = Application.RunAsync(main);
            Assert.False(task.IsCompleted);
            Assert.True(main.Visible);
            Assert.True(Application.MessageLoop);
            Pump();
            Assert.False(task.IsCompleted);

            // A second loop cannot start; a dialog shown from the running application works.
            ThrowsNow<InvalidOperationException>(() => Application.RunAsync(new Form()));
            using Form dialog = new();
            Task<DialogResult> dialogTask = dialog.ShowDialogAsync(main);
            Pump();
            dialog.DialogResult = DialogResult.OK;
            Pump();
            Assert.Equal(DialogResult.OK, dialogTask.Result);
            Assert.False(task.IsCompleted);

            main.Close();
            Pump();
            Assert.True(task.IsCompletedSuccessfully);
            Assert.True(threadExit);
            Assert.True(applicationExit);
            Assert.False(Application.MessageLoop);
        }
        finally
        {
            Application.ThreadExit -= onThreadExit;
            Application.ApplicationExit -= onExit;
        }
    });

    [Fact]
    public void RunAsync_WithoutBlocking_ApplicationExitCompletesTheTask_AndTheOpenDialogs() => Run(true, () =>
    {
        Form main = new();
        Task task = Application.RunAsync(new ApplicationContext(main));
        Pump();
        Form dialog = new();
        Task<DialogResult> dialogTask = dialog.ShowDialogAsync(main);
        Pump();
        Assert.False(dialogTask.IsCompleted);
        Application.Exit();
        Pump();
        Assert.True(task.IsCompletedSuccessfully);
        Assert.True(dialogTask.IsCompleted);
        Assert.True(main.IsDisposed);
    });

    [Fact]
    public void RunAsync_WithoutBlocking_NoMainForm_CompletesOnExitThread() => Run(true, () =>
    {
        Task task = Application.RunAsync();
        Pump();
        Assert.False(task.IsCompleted);
        Application.ExitThread();
        Pump();
        Assert.True(task.IsCompletedSuccessfully);
    });

    [Fact]
    public void RunAsync_WhereThePlatformCanBlock_RunsTheLoop_AndReturnsACompletedTask() => Run(false, () =>
    {
        Form main = new();
        bool shown = false;
        main.Shown += (s, e) =>
        {
            shown = true;
            main.BeginInvoke(main.Close);
        };
        Task task = Application.RunAsync(main);
        Assert.True(shown);
        Assert.True(task.IsCompletedSuccessfully);
    });

    [Fact]
    public void WithoutBlocking_TheBlockingCallsThrow_NamingTheAsyncReplacement() => Run(true, () =>
    {
        using Form owner = CreateOwner();
        using Form dialog = new();
        PlatformNotSupportedException e = Assert.Throws<PlatformNotSupportedException>(() => dialog.ShowDialog(owner));
        Assert.Contains("ShowDialogAsync", e.Message);
        Assert.False(dialog.Visible);
        Assert.False(dialog.Modal);
        Assert.False(owner.NTOwnWindow!.ModalBlocked);

        e = Assert.Throws<PlatformNotSupportedException>(() => MessageBox.Show(owner, "text"));
        Assert.Contains("MessageBox.ShowAsync", e.Message);
        e = Assert.Throws<PlatformNotSupportedException>(() => Application.DoEvents());
        Assert.Contains("DoEventsAsync", e.Message);
        e = Assert.Throws<PlatformNotSupportedException>(() => Application.Run(new Form()));
        Assert.Contains("RunAsync", e.Message);
        e = Assert.Throws<PlatformNotSupportedException>(() => Application.Run());
        Assert.Contains("RunAsync", e.Message);
        e = Assert.Throws<PlatformNotSupportedException>(() => owner.DoDragDrop("data", DragDropEffects.Copy));
        Assert.Contains("DoDragDropAsync", e.Message);
        Assert.False(NTDragDrop.IsDragging);
        using ColorDialog color = new();
        e = Assert.Throws<PlatformNotSupportedException>(() => color.ShowDialog(owner));
        Assert.Contains("ShowDialogAsync", e.Message);
        e = Assert.Throws<PlatformNotSupportedException>(() => TaskDialog.ShowDialog(owner, new TaskDialogPage()));
        Assert.Contains("TaskDialog.ShowDialogAsync", e.Message);
        Assert.Throws<PlatformNotSupportedException>(() => Application.RunModalLoop(() => true));

        // The dialogs are usable afterwards.
        Task<DialogResult> task = color.ShowDialogAsync(owner);
        Pump();
        Assert.False(task.IsCompleted);
        Form.ActiveForm!.Close();
        Pump();
        Assert.Equal(DialogResult.Cancel, task.Result);
    });

    [Fact]
    public void WithoutBlocking_ThreadExceptionDialog_IsShownWithoutBlocking() => Run(true, () =>
    {
        using Form owner = CreateOwner();
        using ThreadExceptionDialog dialog = new(new InvalidOperationException("boom"));
        bool completed = false;
        DialogResult shown = dialog.NTShowDialogOrBegin(null, r => completed = r == DialogResult.Cancel);
        Assert.Equal(DialogResult.None, shown);
        Pump();
        Assert.True(dialog.Visible);
        Assert.False(completed);
        Click(dialog.NTContinueButton);
        Pump();
        Assert.True(completed);
    });

    [Fact]
    public void WithoutBlocking_DataGridViewErrorDialog_DoesNotBlock() => Run(true, () =>
    {
        using Form owner = CreateOwner();
        NTMessageBoxForm? box = null;
        EventHandler<NTMessageBoxForm> showing = (s, form) => box = form;
        MessageBox.NTShowing += showing;
        try
        {
            DialogResult result = MessageBox.NTShowOrBegin(owner, "error", "caption", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Assert.Equal(DialogResult.None, result);
            Pump();
            Assert.True(box is { Visible: true });
            WindowOf(box!).KeyPress(Keys.Enter);
            Pump();
            Assert.True(box!.IsDisposed);
        }
        finally
        {
            MessageBox.NTShowing -= showing;
        }
    });

    private sealed class Sample
    {
        public Color Tint { get; set; } = Color.Red;

        public DockStyle Dock { get; set; } = DockStyle.Left;

        [Editor(typeof(BlockingEditor), typeof(UITypeEditor))]
        public string Legacy { get; set; } = "legacy";

        [Editor(typeof(DialogEditor), typeof(UITypeEditor))]
        public string Text { get; set; } = "before";
    }

    /// <summary>An editor written for Windows Forms: it only has the blocking EditValue.</summary>
    private sealed class BlockingEditor : UITypeEditor
    {
        public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.DropDown;

        public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        {
            IWindowsFormsEditorService service = (IWindowsFormsEditorService)provider.GetService(typeof(IWindowsFormsEditorService))!;
            using ListBox list = new();
            service.DropDownControl(list);
            return value;
        }
    }

    /// <summary>An editor with both methods: a dialog with a text box.</summary>
    private sealed class DialogEditor : UITypeEditor
    {
        internal static Form? Dialog;

        public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;

        public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
            => throw new InvalidOperationException("The grid must call EditValueAsync where the platform cannot block.");

        public override async Task<object?> EditValueAsync(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        {
            IWindowsFormsEditorService service = (IWindowsFormsEditorService)provider.GetService(typeof(IWindowsFormsEditorService))!;
            using Form dialog = new() { ClientSize = new Size(200, 100) };
            TextBox box = new() { Text = (string?)value };
            dialog.Controls.Add(box);
            Dialog = dialog;
            DialogResult result = await service.ShowDialogAsync(dialog);
            return result == DialogResult.OK ? box.Text : value;
        }
    }

    private static (PropertyGrid Grid, PropertyGridInternal.PropertyGridView View) CreateGrid(Form form, Sample sample, string property)
    {
        PropertyGrid grid = new() { Dock = DockStyle.Fill, SelectedObject = sample, PropertySort = PropertySort.Alphabetical };
        form.Controls.Add(grid);
        DoEvents();
        GridItem item = grid.SelectedGridItem!.Parent!.GridItems.Cast<GridItem>().Single(i => i.Label == property);
        item.Select();
        DoEvents();
        return (grid, grid.NTGridView);
    }

    [Fact]
    public void WithoutBlocking_PropertyGrid_DropDownEditorCommitsWhenTheDropDownCloses() => Run(true, () =>
    {
        using Form form = CreateOwner();
        Sample sample = new();
        (PropertyGrid grid, PropertyGridInternal.PropertyGridView view) = CreateGrid(form, sample, nameof(Sample.Dock));

        // The editor of DockStyle opens its drop-down and PopupEditor returns: nothing blocks.
        view.PopupEditor(view.GetRowFromGridEntry((PropertyGridInternal.GridEntry)grid.SelectedGridItem!));
        Pump();
        Assert.True(view.DropDownVisible);
        DockEditor.DockUI ui = Assert.IsType<DockEditor.DockUI>(view.DropDownControlHolder!.Component);
        Assert.Equal(DockStyle.Left, sample.Dock);

        // A click on Fill picks the value and closes the drop-down: the grid commits it then.
        Rectangle fill = ui.Cell(DockStyle.Fill);
        ui.ClickAt(new Point(fill.X + fill.Width / 2, fill.Y + fill.Height / 2));
        Pump();
        Assert.False(view.DropDownVisible);
        Assert.Equal(DockStyle.Fill, sample.Dock);
    });

    [Fact]
    public void WithoutBlocking_PropertyGrid_EnumListCommitsTheSelection() => Run(true, () =>
    {
        using Form form = CreateOwner();
        Sample sample = new();
        (PropertyGrid grid, PropertyGridInternal.PropertyGridView view) = CreateGrid(form, sample, nameof(Sample.Tint));

        // Color has a drop-down editor too (ColorEditor): opened and closed without a change.
        view.PopupEditor(view.GetRowFromGridEntry((PropertyGridInternal.GridEntry)grid.SelectedGridItem!));
        Pump();
        Assert.True(view.DropDownVisible);
        view.CloseDropDown();
        Pump();
        Assert.False(view.DropDownVisible);
        Assert.Equal(Color.Red, sample.Tint);
    });

    [Fact]
    public void WithoutBlocking_PropertyGrid_ModalEditorWithEditValueAsync_CommitsWhenTheDialogCloses() => Run(true, () =>
    {
        using Form form = CreateOwner();
        Sample sample = new();
        (PropertyGrid grid, PropertyGridInternal.PropertyGridView view) = CreateGrid(form, sample, nameof(Sample.Text));
        DialogEditor.Dialog = null;
        view.PopupEditor(view.GetRowFromGridEntry((PropertyGridInternal.GridEntry)grid.SelectedGridItem!));
        Pump();
        Form dialog = DialogEditor.Dialog!;
        Assert.True(dialog is { Visible: true, Modal: true });
        Assert.Equal("before", sample.Text);
        dialog.Controls.OfType<TextBox>().Single().Text = "after";
        dialog.DialogResult = DialogResult.OK;
        Pump();
        Assert.Equal("after", sample.Text);
    });

    [Fact]
    public void WithoutBlocking_PropertyGrid_EditorWithOnlyEditValue_ReportsThatItCannotBlock() => Run(true, () =>
    {
        using Form form = CreateOwner();
        Sample sample = new();
        (PropertyGrid grid, PropertyGridInternal.PropertyGridView view) = CreateGrid(form, sample, nameof(Sample.Legacy));
        NTMessageBoxForm? box = null;
        EventHandler<NTMessageBoxForm> showing = (s, f) => box = f;
        MessageBox.NTShowing += showing;
        try
        {
            view.PopupEditor(view.GetRowFromGridEntry((PropertyGridInternal.GridEntry)grid.SelectedGridItem!));
            Pump();

            // The error of the editor is shown (a message box, itself not blocking), naming the asynchronous methods.
            Assert.NotNull(box);
            Assert.True(box.Visible);
            Assert.Contains("DropDownControlAsync", box.NTText);
            Assert.False(view.DropDownVisible);
            WindowOf(box).KeyPress(Keys.Enter);
            Pump();
            Assert.Equal("legacy", sample.Legacy);
        }
        finally
        {
            MessageBox.NTShowing -= showing;
        }
    });

    [Fact]
    public void PropertyGrid_BlockingEditorsStillWork_WhereThePlatformCanBlock() => Run(false, () =>
    {
        using Form form = CreateOwner();
        Sample sample = new();
        (PropertyGrid grid, PropertyGridInternal.PropertyGridView view) = CreateGrid(form, sample, nameof(Sample.Dock));
        bool sawDropDown = false;
        form.BeginInvoke(() =>
        {
            // Inside the modal loop of DropDownControl.
            sawDropDown = view.DropDownVisible;
            DockEditor.DockUI ui = (DockEditor.DockUI)view.DropDownControlHolder!.Component!;
            Rectangle top = ui.Cell(DockStyle.Top);
            ui.ClickAt(new Point(top.X + top.Width / 2, top.Y + top.Height / 2));
        });
        view.PopupEditor(view.GetRowFromGridEntry((PropertyGridInternal.GridEntry)grid.SelectedGridItem!));
        Assert.True(sawDropDown);
        Assert.Equal(DockStyle.Top, sample.Dock);
    });
}
