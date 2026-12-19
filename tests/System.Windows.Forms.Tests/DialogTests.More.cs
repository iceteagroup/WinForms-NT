// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;

namespace System.Windows.Forms.Tests;

public partial class DialogTests
{
    /// <summary>Runs <paramref name="drive"/> when the next task dialog is shown (watchdog: closes it after 5 s).</summary>
    private static IDisposable OnTaskDialog(Action<TaskDialog, NTTaskDialogForm> drive)
    {
        void Handler(object? sender, TaskDialog dialog)
        {
            NTTaskDialogForm form = dialog.NTForm!;
            Watchdog(form);
            form.Shown += (s, e) => form.BeginInvoke(() => drive(dialog, form));
        }

        TaskDialog.NTShowing += Handler;
        return new Unsubscribe(() => TaskDialog.NTShowing -= Handler);
    }

    /// <summary>Runs <paramref name="drive"/> when the next common dialog form is shown.</summary>
    private static IDisposable OnCommonDialog<T>(Action<T> drive)
        where T : Form
    {
        void Handler(object? sender, Form form)
        {
            Watchdog(form);
            form.Shown += (s, e) => form.BeginInvoke(() => drive((T)form));
        }

        CommonDialog.NTShowing += Handler;
        return new Unsubscribe(() => CommonDialog.NTShowing -= Handler);
    }

    private static void Watchdog(Form form)
    {
        Timer watchdog = new() { Interval = 8000 };
        watchdog.Tick += (s, e) =>
        {
            watchdog.Dispose();
            if (!form.IsDisposed && form.Visible)
            {
                form.DialogResult = DialogResult.Abort;
            }
        };
        watchdog.Start();
    }

    // -----------------------------------------------------------------------------------------------------------------
    // ThreadExceptionDialog
    // -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void ThreadExceptionDialog_DetailsExpandAndContinueCloses()
    {
        using ThreadExceptionDialog dialog = new(new InvalidOperationException("Something went wrong."));
        int collapsedHeight = 0;
        int expandedHeight = 0;
        dialog.Shown += (s, e) => dialog.BeginInvoke(() =>
        {
            collapsedHeight = dialog.Height;
            Assert.False(dialog.NTDetails.Visible);
            Snapshot(dialog, "dialogs-threadexception-windows11-light");
            Click(dialog.NTDetailsButton);
            DoEvents();
            expandedHeight = dialog.Height;
            Assert.True(dialog.NTDetails.Visible);
            Assert.Contains("Something went wrong.", dialog.NTDetails.Text);
            Snapshot(dialog, "dialogs-threadexception-details-windows11-light");
            Click(dialog.NTContinueButton);
        });

        Assert.Equal(DialogResult.Cancel, ShowWithWatchdog(dialog));
        Assert.True(expandedHeight > collapsedHeight);
    }

    private static DialogResult ShowWithWatchdog(Form dialog)
    {
        Watchdog(dialog);
        return dialog.ShowDialog();
    }

    [Fact]
    public void Application_UnhandledException_ShowsTheThreadExceptionDialog()
    {
        ThreadExceptionDialog.NTShowOnUnhandledException = true;
        try
        {
            using Form owner = CreateOwner();
            bool shown = false;
            string? text = null;

            // Timers tick in the modal loop of the dialog: find it in the open forms (not through Form.ActiveForm or
            // Application.Idle, which depend on the activation order of the platform) and press Continue.
            using Timer find = new() { Interval = 50 };
            find.Tick += (s, e) =>
            {
                if (!shown && Application.OpenForms.OfType<ThreadExceptionDialog>().FirstOrDefault() is { Visible: true } dialog)
                {
                    shown = true;
                    text = dialog.Text;

                    // PerformClick, not a click at screen coordinates: the timer can find the dialog before it is at
                    // its final position, and a click that lands on Quit ends the process (Environment.Exit, as in
                    // Windows Forms), which killed the test host on Windows.
                    dialog.NTContinueButton.PerformClick();
                }
            };
            find.Start();

            // Watchdog: close a dialog that did not close, then the owner, so that the test cannot hang.
            int ticks = 0;
            using Timer stop = new() { Interval = 500 };
            stop.Tick += (s, e) =>
            {
                if (++ticks < 6)
                {
                    return;
                }

                foreach (ThreadExceptionDialog open in Application.OpenForms.OfType<ThreadExceptionDialog>().ToList())
                {
                    open.DialogResult = DialogResult.Cancel;
                }

                owner.Close();
            };
            stop.Start();
            owner.BeginInvoke(() => throw new InvalidOperationException("Boom"));
            Application.Run(owner);
            Assert.True(shown);
            Assert.Contains("Owner", text);
        }
        finally
        {
            ThreadExceptionDialog.NTShowOnUnhandledException = null;
        }
    }

    // -----------------------------------------------------------------------------------------------------------------
    // TaskDialog
    // -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void TaskDialog_StandardButtons_ReturnTheClickedButton()
    {
        using Form owner = CreateOwner();
        TaskDialogPage page = new()
        {
            Heading = "Heading",
            Text = "Text",
            Buttons = { TaskDialogButton.Yes, TaskDialogButton.No },
        };

        string[] texts = [];
        using (OnTaskDialog((dialog, form) =>
        {
            texts = [.. form.NTButtons.Select(b => b.Text)];
            Click(form.NTButtons[1]);
        }))
        {
            Assert.Equal(TaskDialogButton.No, TaskDialog.ShowDialog(owner, page));
        }

        Assert.Equal(["&Yes", "&No"], texts);
    }

    [Fact]
    public void TaskDialog_Events_CreatedClickDestroyed_InOrder()
    {
        using Form owner = CreateOwner();
        List<string> events = [];
        TaskDialogButton custom = new("Custom");
        TaskDialogPage page = new() { Text = "Events", Buttons = { custom, TaskDialogButton.Cancel } };
        page.Created += (s, e) => events.Add("created");
        page.Destroyed += (s, e) => events.Add("destroyed");
        custom.Click += (s, e) => events.Add("click");

        using (OnTaskDialog((dialog, form) => custom.PerformClick()))
        {
            Assert.Same(custom, TaskDialog.ShowDialog(owner, page));
        }

        Assert.Equal(["created", "click", "destroyed"], events);
        Assert.Null(page.BoundDialog);
    }

    [Fact]
    public void TaskDialog_AllowCloseDialogFalse_KeepsTheDialogOpen()
    {
        using Form owner = CreateOwner();
        TaskDialogButton stay = new("Stay") { AllowCloseDialog = false };
        int clicks = 0;
        stay.Click += (s, e) => clicks++;
        TaskDialogPage page = new() { Text = "Stay", Buttons = { stay, TaskDialogButton.OK } };
        using (OnTaskDialog((dialog, form) =>
        {
            Click(form.NTGetButton(100)!);
            DoEvents();
            Assert.True(form.Visible);
            Click(form.NTGetButton((int)TaskDialogResult.OK)!);
        }))
        {
            Assert.Equal(TaskDialogButton.OK, TaskDialog.ShowDialog(owner, page));
        }

        Assert.Equal(1, clicks);
    }

    [Fact]
    public void TaskDialog_Navigation_ReplacesThePage()
    {
        using Form owner = CreateOwner();
        TaskDialogButton next = new("Next");
        TaskDialogPage first = new() { Heading = "Step 1", Buttons = { next, TaskDialogButton.Cancel } };
        TaskDialogPage second = new() { Heading = "Step 2", Text = "Done.", Buttons = { TaskDialogButton.Close } };
        List<string> events = [];
        first.Created += (s, e) => events.Add("first created");
        first.Destroyed += (s, e) => events.Add("first destroyed");
        second.Created += (s, e) => events.Add("second created");
        second.Destroyed += (s, e) => events.Add("second destroyed");
        next.Click += (s, e) => first.Navigate(second);

        string? heading = null;
        using (OnTaskDialog((dialog, form) =>
        {
            Click(form.NTGetButton(100)!);
            DoEvents();
            Assert.True(form.Visible);
            heading = form.NTHeading?.Text;
            Assert.Same(dialog, second.BoundDialog);
            Assert.Null(first.BoundDialog);
            Click(form.NTGetButton((int)TaskDialogResult.Close)!);
        }))
        {
            Assert.Equal(TaskDialogButton.Close, TaskDialog.ShowDialog(owner, first));
        }

        Assert.Equal("Step 2", heading);
        Assert.Equal(["first created", "first destroyed", "second created", "second destroyed"], events);
    }

    [Fact]
    public void TaskDialog_RadioButtons_VerificationAndExpander()
    {
        using Form owner = CreateOwner();
        TaskDialogRadioButton one = new("One") { Checked = true };
        TaskDialogRadioButton two = new("Two");
        TaskDialogVerificationCheckBox verification = new("Do not ask again");
        TaskDialogExpander expander = new("Details text") { CollapsedButtonText = "More", ExpandedButtonText = "Less" };
        TaskDialogPage page = new()
        {
            Text = "Choose",
            RadioButtons = { one, two },
            Verification = verification,
            Expander = expander,
            Buttons = { TaskDialogButton.OK },
        };

        List<string> events = [];
        two.CheckedChanged += (s, e) => events.Add($"two {two.Checked}");
        one.CheckedChanged += (s, e) => events.Add($"one {one.Checked}");
        verification.CheckedChanged += (s, e) => events.Add($"verification {verification.Checked}");
        expander.ExpandedChanged += (s, e) => events.Add($"expanded {expander.Expanded}");

        using (OnTaskDialog((dialog, form) =>
        {
            Assert.False(form.NTExpandedText!.Visible);
            Click(form.NTRadioButtons[1]);
            Click(form.NTVerification!);
            Click(form.NTExpanderButton!);
            DoEvents();
            Assert.True(form.NTExpandedText.Visible);
            Assert.Equal("Less", form.NTExpanderButton!.Text);
            Click(form.NTGetButton((int)TaskDialogResult.OK)!);
        }))
        {
            TaskDialog.ShowDialog(owner, page);
        }

        Assert.Equal(["one False", "two True", "verification True", "expanded True"], events);
        Assert.True(two.Checked);
        Assert.True(verification.Checked);
    }

    [Fact]
    public void TaskDialog_EscapeAndClose()
    {
        using Form owner = CreateOwner();
        TaskDialogPage cancellable = new() { Text = "Esc", AllowCancel = true, Buttons = { TaskDialogButton.OK } };
        using (OnTaskDialog((dialog, form) => WindowOf(form).KeyPress(Keys.Escape)))
        {
            Assert.Equal(TaskDialogButton.Cancel, TaskDialog.ShowDialog(owner, cancellable));
        }

        TaskDialogPage notCancellable = new() { Text = "No Esc", Buttons = { TaskDialogButton.Yes, TaskDialogButton.No } };
        using (OnTaskDialog((dialog, form) =>
        {
            WindowOf(form).KeyPress(Keys.Escape);
            WindowOf(form).RequestClose();
            DoEvents();
            Assert.True(form.Visible);
            dialog.Close();
        }))
        {
            Assert.Equal(TaskDialogButton.Cancel, TaskDialog.ShowDialog(owner, notCancellable));
        }
    }

    [Fact]
    public void TaskDialog_UpdatesWhileShown_ProgressAndText()
    {
        using Form owner = CreateOwner();
        TaskDialogProgressBar progress = new() { Maximum = 10, Value = 2 };
        TaskDialogPage page = new() { Heading = "Copying", Text = "1 of 10", ProgressBar = progress, Buttons = { TaskDialogButton.Cancel } };
        using (OnTaskDialog((dialog, form) =>
        {
            Assert.Equal(2, form.NTProgressBar!.Value);
            progress.Value = 7;
            page.Text = "7 of 10";
            page.Heading = "Still copying";
            progress.State = TaskDialogProgressBarState.Error;
            Assert.Equal(7, form.NTProgressBar.Value);
            Assert.Equal(2, form.NTProgressBar.NTFillState);
            Assert.Equal("7 of 10", form.NTTextLabel!.Text);
            Assert.Equal("Still copying", form.NTHeading!.Text);
            progress.State = TaskDialogProgressBarState.Marquee;
            Assert.Equal(ProgressBarStyle.Marquee, form.NTProgressBar.Style);
            dialog.Close();
        }))
        {
            Assert.Equal(TaskDialogButton.Cancel, TaskDialog.ShowDialog(owner, page));
        }
    }

    [Fact]
    public void TaskDialog_LinksAndHelp()
    {
        using Form owner = CreateOwner();
        TaskDialogPage page = new()
        {
            Text = "Read the <a href=\"https://example.com\">documentation</a>.",
            EnableLinks = true,
            Buttons = { TaskDialogButton.Help, TaskDialogButton.OK },
        };

        string? href = null;
        int help = 0;
        page.LinkClicked += (s, e) => href = e.LinkHref;
        page.HelpRequest += (s, e) => help++;
        using (OnTaskDialog((dialog, form) =>
        {
            LinkLabel link = Assert.IsType<LinkLabel>(form.NTTextLabel);
            Assert.Equal("Read the documentation.", link.Text);
            dialog.OnLinkClicked((string)link.Links[0].LinkData!);
            Click(form.NTGetButton((int)TaskDialogResult.Help)!);
            DoEvents();
            Assert.True(form.Visible);
            Click(form.NTGetButton((int)TaskDialogResult.OK)!);
        }))
        {
            Assert.Equal(TaskDialogButton.OK, TaskDialog.ShowDialog(owner, page));
        }

        Assert.Equal("https://example.com", href);
        Assert.Equal(1, help);
    }

    private static TaskDialogPage CreateSnapshotPage()
    {
        return new TaskDialogPage
        {
            Caption = "WinForms-NT",
            Heading = "Do you want to replace the existing file?",
            Text = "A file named \"report.docx\" already exists in this folder. Replacing it will overwrite its contents.",
            Icon = TaskDialogIcon.Warning,
            Buttons =
            {
                new TaskDialogCommandLinkButton("&Replace the file", "Overwrite report.docx with the new version."),
                new TaskDialogCommandLinkButton("&Keep both files", "The new file will be renamed report (2).docx."),
                TaskDialogButton.Cancel,
            },
            Verification = new TaskDialogVerificationCheckBox("&Do this for all conflicts"),
            Expander = new TaskDialogExpander("Size: 24 KB\r\nDate modified: today") { CollapsedButtonText = "More details" },
            Footnote = new TaskDialogFootnote("Files are kept in the recycle bin for 30 days.") { Icon = TaskDialogIcon.Information },
        };
    }

    [Theory]
    [MemberData(nameof(ThemeNames))]
    public void TaskDialog_Snapshots(string theme)
    {
        Application.SetTheme(theme);
        using Form owner = CreateOwner();
        using (OnTaskDialog((dialog, form) =>
        {
            Snapshot(form, $"dialogs-taskdialog-{theme}");
            dialog.Close();
        }))
        {
            TaskDialog.ShowDialog(owner, CreateSnapshotPage());
        }

        TaskDialogPage progress = new()
        {
            Caption = "WinForms-NT",
            Heading = "Copying 12 items",
            Text = "From Documents to Backup",
            Icon = TaskDialogIcon.ShieldBlueBar,
            ProgressBar = new TaskDialogProgressBar { Value = 40 },
            RadioButtons = { new TaskDialogRadioButton("Skip existing files") { Checked = true }, new TaskDialogRadioButton("Replace existing files") },
            Buttons = { TaskDialogButton.OK, TaskDialogButton.Cancel },
        };
        using (OnTaskDialog((dialog, form) =>
        {
            Snapshot(form, $"dialogs-taskdialog-progress-{theme}");
            dialog.Close();
        }))
        {
            TaskDialog.ShowDialog(owner, progress);
        }
    }

    // -----------------------------------------------------------------------------------------------------------------
    // File dialogs
    // -----------------------------------------------------------------------------------------------------------------

    private sealed class TempTree : IDisposable
    {
        public TempTree()
        {
            Root = Path.Combine(Path.GetTempPath(), "wfnt-dialogs-" + Guid.NewGuid().ToString("N")[..8]);
            Directory.CreateDirectory(Path.Combine(Root, "Folder A", "Nested"));
            Directory.CreateDirectory(Path.Combine(Root, "Folder B"));
            Directory.CreateDirectory(Path.Combine(Root, ".hidden"));
            File.WriteAllText(Path.Combine(Root, "notes.txt"), "notes");
            File.WriteAllText(Path.Combine(Root, "readme.md"), new string('x', 3000));
            File.WriteAllText(Path.Combine(Root, "data.csv"), "a,b");
            File.WriteAllText(Path.Combine(Root, "Folder A", "inner.txt"), "inner");
            File.WriteAllText(Path.Combine(Root, ".secret.txt"), "hidden");
        }

        public string Root { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    [Fact]
    public void OpenFileDialog_ListsTheFolder_FiltersAndOpensAFile()
    {
        using TempTree tree = new();
        using Form owner = CreateOwner();
        using OpenFileDialog dialog = new() { InitialDirectory = tree.Root, Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*" };
        string[] listedTxt = [];
        string[] listedAll = [];
        using (OnCommonDialog<NTFileDialogForm>(form =>
        {
            Assert.Equal(tree.Root, form.NTCurrentDirectory);
            listedTxt = form.NTListedNames;
            form.NTTypeBox!.SelectedIndex = 1;
            listedAll = form.NTListedNames;
            form.NTNameBox.Text = "notes.txt";
            Click(form.NTOkButton);
        }))
        {
            Assert.Equal(DialogResult.OK, dialog.ShowDialog(owner));
        }

        Assert.Equal(["Folder A", "Folder B", "notes.txt"], listedTxt);
        Assert.Equal(["Folder A", "Folder B", "data.csv", "notes.txt", "readme.md"], listedAll);
        Assert.Equal(Path.Combine(tree.Root, "notes.txt"), dialog.FileName);
        Assert.Equal(2, dialog.FilterIndex);
        Assert.Equal("notes.txt", dialog.SafeFileName);

        // The chosen file goes to the recently used list of AutoComplete.
        Assert.Equal(Path.Combine(tree.Root, "notes.txt"), AutoCompleteHistory.RecentlyUsed[0]);
    }

    [Fact]
    public void OpenFileDialog_NavigatesFolders_BackAndUp_DoubleClick()
    {
        using TempTree tree = new();
        using Form owner = CreateOwner();
        using OpenFileDialog dialog = new() { InitialDirectory = tree.Root };
        using (OnCommonDialog<NTFileDialogForm>(form =>
        {
            // Double-click a folder opens it.
            ListView list = form.NTList;
            int row = Array.IndexOf(form.NTListedNames, "Folder A");
            Rectangle cell = list.GetItemRect(row, ItemBoundsPortion.Label);
            Point p = list.PointToScreen(new Point(cell.X + 10, cell.Y + cell.Height / 2));
            WindowOf(form).DoubleClick(p.X - form.Left, p.Y - form.Top);
            DoEvents();
            Assert.Equal(Path.Combine(tree.Root, "Folder A"), form.NTCurrentDirectory);
            Assert.Equal(["Nested", "inner.txt"], form.NTListedNames);

            // Typing a folder name navigates; Enter in the list opens the current folder.
            form.NTNameBox.Text = "Nested";
            Click(form.NTOkButton);
            Assert.Equal(Path.Combine(tree.Root, "Folder A", "Nested"), form.NTCurrentDirectory);

            Click(form.NTUpButton);
            Assert.Equal(Path.Combine(tree.Root, "Folder A"), form.NTCurrentDirectory);
            Click(form.NTBackButton);
            Assert.Equal(Path.Combine(tree.Root, "Folder A", "Nested"), form.NTCurrentDirectory);

            // The path box.
            form.NTPathBox.Focus();
            form.NTPathBox.Text = tree.Root;
            WindowOf(form).KeyPress(Keys.Enter);
            DoEvents();
            Assert.Equal(tree.Root, form.NTCurrentDirectory);

            // Keyboard in the list: Enter opens the selected folder, Backspace goes up.
            form.NTList.Focus();
            form.NTSelect("Folder B");
            WindowOf(form).KeyPress(Keys.Enter);
            DoEvents();
            Assert.Equal(Path.Combine(tree.Root, "Folder B"), form.NTCurrentDirectory);
            WindowOf(form).KeyPress(Keys.Back);
            DoEvents();
            Assert.Equal(tree.Root, form.NTCurrentDirectory);

            form.NTNameBox.Text = Path.Combine("Folder A", "inner.txt");
            Click(form.NTOkButton);
        }))
        {
            Assert.Equal(DialogResult.OK, dialog.ShowDialog(owner));
        }

        Assert.Equal(Path.Combine(tree.Root, "Folder A", "inner.txt"), dialog.FileName);
    }

    [Fact]
    public void OpenFileDialog_Multiselect_ReturnsAllSelectedFiles()
    {
        using TempTree tree = new();
        using Form owner = CreateOwner();
        using OpenFileDialog dialog = new() { InitialDirectory = tree.Root, Multiselect = true };
        string? typed = null;
        using (OnCommonDialog<NTFileDialogForm>(form =>
        {
            ListView list = form.NTList;
            list.SelectedIndices.Clear();
            list.Items[Array.IndexOf(form.NTListedNames, "notes.txt")].Selected = true;
            list.Items[Array.IndexOf(form.NTListedNames, "data.csv")].Selected = true;
            typed = form.NTNameBox.Text;
            Click(form.NTOkButton);
        }))
        {
            Assert.Equal(DialogResult.OK, dialog.ShowDialog(owner));
        }

        Assert.Equal("\"data.csv\" \"notes.txt\"", typed);
        Assert.Equal([Path.Combine(tree.Root, "data.csv"), Path.Combine(tree.Root, "notes.txt")], dialog.FileNames);
        Assert.Equal(["data.csv", "notes.txt"], dialog.SafeFileNames);
    }

    [Fact]
    public void OpenFileDialog_CheckFileExists_WarnsAndStaysOpen()
    {
        using TempTree tree = new();
        using Form owner = CreateOwner();
        using OpenFileDialog dialog = new() { InitialDirectory = tree.Root };
        string? warning = null;
        using (OnCommonDialog<NTFileDialogForm>(form =>
        {
            using (OnMessageBox(box =>
            {
                warning = box.NTText;
                WindowOf(box).KeyPress(Keys.Enter);
            }))
            {
                form.NTNameBox.Text = "missing.txt";
                Click(form.NTOkButton);
            }

            Assert.True(form.Visible);
            Click(form.NTCancelButton);
        }))
        {
            Assert.Equal(DialogResult.Cancel, dialog.ShowDialog(owner));
        }

        Assert.Contains("missing.txt", warning);
    }

    [Fact]
    public void OpenFileDialog_ShowHiddenFiles()
    {
        using TempTree tree = new();
        using Form owner = CreateOwner();
        using OpenFileDialog dialog = new() { InitialDirectory = tree.Root, ShowHiddenFiles = true };
        string[] listed = [];
        using (OnCommonDialog<NTFileDialogForm>(form =>
        {
            listed = form.NTListedNames;
            Click(form.NTCancelButton);
        }))
        {
            dialog.ShowDialog(owner);
        }

        Assert.Contains(".hidden", listed);
        Assert.Contains(".secret.txt", listed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SaveFileDialog_OverwritePrompt(bool answerYes)
    {
        using TempTree tree = new();
        using Form owner = CreateOwner();
        using SaveFileDialog dialog = new() { InitialDirectory = tree.Root, Filter = "Text|*.txt", DefaultExt = "txt" };
        string? prompt = null;
        using (OnCommonDialog<NTFileDialogForm>(form =>
        {
            using (OnMessageBox(box =>
            {
                prompt = box.NTText;
                Click(box.NTButtons[answerYes ? 0 : 1]);
            }))
            {
                // AddExtension: "notes" becomes notes.txt, which exists.
                form.NTNameBox.Text = "notes";
                Click(form.NTOkButton);
            }

            if (!answerYes)
            {
                Assert.True(form.Visible);
                form.NTNameBox.Text = "fresh";
                Click(form.NTOkButton);
            }
        }))
        {
            Assert.Equal(DialogResult.OK, dialog.ShowDialog(owner));
        }

        Assert.Contains("notes.txt", prompt);
        Assert.Equal(Path.Combine(tree.Root, answerYes ? "notes.txt" : "fresh.txt"), dialog.FileName);
    }

    [Fact]
    public void SaveFileDialog_CreatePrompt_AndFileOkCancel()
    {
        using TempTree tree = new();
        using Form owner = CreateOwner();
        using SaveFileDialog dialog = new() { InitialDirectory = tree.Root, CreatePrompt = true, OverwritePrompt = false };
        int fileOk = 0;
        dialog.FileOk += (s, e) =>
        {
            fileOk++;
            e.Cancel = fileOk == 1;
        };

        int prompts = 0;
        using (OnCommonDialog<NTFileDialogForm>(form =>
        {
            using (OnMessageBox(box =>
            {
                prompts++;
                Click(box.NTButtons[0]);
            }))
            {
                form.NTNameBox.Text = "new.dat";
                Click(form.NTOkButton);
                Assert.True(form.Visible);
            }

            using (OnMessageBox(box =>
            {
                prompts++;
                Click(box.NTButtons[0]);
            }))
            {
                Click(form.NTOkButton);
            }
        }))
        {
            Assert.Equal(DialogResult.OK, dialog.ShowDialog(owner));
        }

        Assert.Equal(2, fileOk);
        Assert.Equal(2, prompts);
        Assert.Equal(Path.Combine(tree.Root, "new.dat"), dialog.FileName);
    }

    [Fact]
    public void SaveFileDialog_NewFolder_AndSorting()
    {
        using TempTree tree = new();
        using Form owner = CreateOwner();
        using SaveFileDialog dialog = new() { InitialDirectory = tree.Root };
        string[] bySizeDescending = [];
        using (OnCommonDialog<NTFileDialogForm>(form =>
        {
            Click(form.NTNewFolderButton!);
            DoEvents();
            // Commit the in-place rename (the label edit box) with Enter.
            WindowOf(form).KeyPress(Keys.Enter);
            DoEvents();
            Assert.True(Directory.Exists(Path.Combine(tree.Root, "New folder")));

            // Size column twice: descending; folders stay first.
            form.NTList.Focus();
            ListView list = form.NTList;
            int left = list.Columns[0].Width + list.Columns[1].Width + list.Columns[2].Width;
            Rectangle header = new(left, 0, list.Columns[3].Width, list.NTHeaderHeightForTest);
            Point p = form.NTList.PointToScreen(new Point(header.X + header.Width / 2, header.Y + header.Height / 2));
            WindowOf(form).Click(p.X - form.Left, p.Y - form.Top);
            DoEvents();
            WindowOf(form).Click(p.X - form.Left, p.Y - form.Top);
            DoEvents();
            bySizeDescending = form.NTListedNames;
            Click(form.NTCancelButton);
        }))
        {
            Assert.Equal(DialogResult.Cancel, dialog.ShowDialog(owner));
        }

        Assert.Equal(["readme.md"], bySizeDescending.Where(n => n.EndsWith(".md", StringComparison.Ordinal)));
        Assert.True(Array.IndexOf(bySizeDescending, "readme.md") < Array.IndexOf(bySizeDescending, "notes.txt"));
        Assert.True(Array.IndexOf(bySizeDescending, "Folder B") < Array.IndexOf(bySizeDescending, "readme.md"));
    }

    [Fact]
    public void FolderBrowserDialog_SelectsAFolder()
    {
        using TempTree tree = new();
        using Form owner = CreateOwner();
        using FolderBrowserDialog dialog = new() { InitialDirectory = tree.Root, Description = "Pick the backup folder" };
        string[] listed = [];
        using (OnCommonDialog<NTFileDialogForm>(form =>
        {
            listed = form.NTListedNames;
            form.NTList.Items[Array.IndexOf(form.NTListedNames, "Folder B")].Selected = true;
            Assert.Equal("Folder B", form.NTNameBox.Text);
            Click(form.NTOkButton);
        }))
        {
            Assert.Equal(DialogResult.OK, dialog.ShowDialog(owner));
        }

        Assert.Equal(["Folder A", "Folder B"], listed);
        Assert.Equal(Path.Combine(tree.Root, "Folder B"), dialog.SelectedPath);
    }

    [Fact]
    public void FolderBrowserDialog_Multiselect()
    {
        using TempTree tree = new();
        using Form owner = CreateOwner();
        using FolderBrowserDialog dialog = new() { InitialDirectory = tree.Root, Multiselect = true };
        using (OnCommonDialog<NTFileDialogForm>(form =>
        {
            form.NTNameBox.Text = "\"Folder A\" \"Folder B\"";
            Click(form.NTOkButton);
        }))
        {
            Assert.Equal(DialogResult.OK, dialog.ShowDialog(owner));
        }

        Assert.Equal([Path.Combine(tree.Root, "Folder A"), Path.Combine(tree.Root, "Folder B")], dialog.SelectedPaths);
    }

    [Fact]
    public void FileDialog_OnAPhone_IsFullScreen()
    {
        IReadOnlyList<PlatformScreen> screens = Platform.Screens;
        Platform.Screens = [new PlatformScreen("PHONE", new Rectangle(0, 0, 400, 800), new Rectangle(0, 0, 400, 800), true)];
        try
        {
            using TempTree tree = new();
            using Form owner = CreateOwner();
            using OpenFileDialog dialog = new() { InitialDirectory = tree.Root };
            Rectangle bounds = Rectangle.Empty;
            bool compact = false;
            using (OnCommonDialog<NTFileDialogForm>(form =>
            {
                bounds = form.Bounds;
                compact = form.NTCompact;
                Snapshot(form, "dialogs-openfile-phone");
                Click(form.NTCancelButton);
            }))
            {
                dialog.ShowDialog(owner);
            }

            Assert.True(compact);
            Assert.Equal(new Rectangle(0, 0, 400, 800), bounds);
        }
        finally
        {
            Platform.Screens = screens;
        }
    }

    [Theory]
    [MemberData(nameof(ThemeNames))]
    public void FileDialogs_Snapshots(string theme)
    {
        Application.SetTheme(theme);
        using TempTree tree = new();
        using Form owner = CreateOwner();
        using (OpenFileDialog open = new() { InitialDirectory = tree.Root, Filter = "All files (*.*)|*.*|Text files (*.txt)|*.txt" })
        using (OnCommonDialog<NTFileDialogForm>(form =>
        {
            form.NTList.Items[Array.IndexOf(form.NTListedNames, "notes.txt")].Selected = true;
            Snapshot(form, $"dialogs-openfile-{theme}");
            Click(form.NTCancelButton);
        }))
        {
            open.ShowDialog(owner);
        }

        using (FolderBrowserDialog folder = new() { InitialDirectory = tree.Root, Description = "Choose the folder to back up." })
        using (OnCommonDialog<NTFileDialogForm>(form =>
        {
            Snapshot(form, $"dialogs-folderbrowser-{theme}");
            Click(form.NTCancelButton);
        }))
        {
            folder.ShowDialog(owner);
        }
    }

    // -----------------------------------------------------------------------------------------------------------------
    // ColorDialog
    // -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void ColorDialog_BasicColor_ReturnsIt()
    {
        using Form owner = CreateOwner();
        using ColorDialog dialog = new() { Color = Color.Red };
        int selected = -1;
        using (OnCommonDialog<NTColorDialogForm>(form =>
        {
            selected = form.NTBasicColors.SelectedIndex;
            NTColorDialogForm.NTSwatchGrid grid = form.NTBasicColors;
            Rectangle cell = grid.GetCellBounds(12);
            Point p = grid.PointToScreen(new Point(cell.X + cell.Width / 2, cell.Y + cell.Height / 2));
            WindowOf(form).Click(p.X - form.Left, p.Y - form.Top);
            WindowOf(form).KeyPress(Keys.Right);
            WindowOf(form).KeyPress(Keys.Enter);
        }))
        {
            Assert.Equal(DialogResult.OK, dialog.ShowDialog(owner));
        }

        Assert.Equal(8, selected);
        Assert.Equal(Color.FromArgb(0x00, 0x80, 0xC0), dialog.Color);
        Assert.False(dialog.Color.IsNamedColor);
    }

    [Fact]
    public void ColorDialog_FullOpen_RgbAndCustomColors()
    {
        using Form owner = CreateOwner();
        using ColorDialog dialog = new() { FullOpen = true, Color = Color.Black };
        using (OnCommonDialog<NTColorDialogForm>(form =>
        {
            Assert.True(form.NTFullOpen);
            Snapshot(form, "dialogs-color-full-windows11-light");
            form.NTRed.Value = 10;
            form.NTGreen.Value = 20;
            form.NTBlue.Value = 30;
            Click(form.NTAddButton);
            Click(form.NTRed.FindForm()!.AcceptButton as Button ?? throw new InvalidOperationException());
        }))
        {
            Assert.Equal(DialogResult.OK, dialog.ShowDialog(owner));
        }

        Assert.Equal(Color.FromArgb(10, 20, 30), dialog.Color);
        Assert.Equal(10 | (20 << 8) | (30 << 16), dialog.CustomColors[0]);
        Assert.Equal(0xFFFFFF, dialog.CustomColors[1]);
    }

    [Fact]
    public void ColorDialog_DefineCustomColors_AndHls()
    {
        using Form owner = CreateOwner();
        using ColorDialog dialog = new() { Color = Color.FromArgb(255, 0, 0) };
        using (OnCommonDialog<NTColorDialogForm>(form =>
        {
            Assert.False(form.NTFullOpen);
            Click(form.NTDefineButton);
            DoEvents();
            Assert.True(form.NTFullOpen);
            Assert.Equal(0, (int)form.NTHue.Value);
            form.NTHue.Value = 80;
            Click(form.CancelButton as Button ?? throw new InvalidOperationException());
        }))
        {
            Assert.Equal(DialogResult.Cancel, dialog.ShowDialog(owner));
        }

        Assert.Equal(Color.FromArgb(255, 0, 0), dialog.Color);
        Assert.Equal((0, 240, 120), NTColorDialogForm.RgbToHls(Color.Red));
        Assert.Equal(Color.FromArgb(0, 255, 0), NTColorDialogForm.HlsToRgb(80, 240, 120));

        using ColorDialog prevented = new() { AllowFullOpen = false, FullOpen = true };
        using (OnCommonDialog<NTColorDialogForm>(form =>
        {
            Assert.False(form.NTFullOpen);
            Assert.False(form.NTDefineButton.Enabled);
            Click(form.CancelButton as Button ?? throw new InvalidOperationException());
        }))
        {
            prevented.ShowDialog(owner);
        }
    }

    [Theory]
    [MemberData(nameof(ThemeNames))]
    public void ColorAndFontDialogs_Snapshots(string theme)
    {
        Application.SetTheme(theme);
        using Form owner = CreateOwner();
        using (ColorDialog color = new() { Color = Color.FromArgb(0x80, 0x80, 0xFF), FullOpen = true })
        using (OnCommonDialog<NTColorDialogForm>(form =>
        {
            Snapshot(form, $"dialogs-color-{theme}");
            Click(form.CancelButton as Button ?? throw new InvalidOperationException());
        }))
        {
            color.ShowDialog(owner);
        }

        using (FontDialog font = new() { ShowColor = true, ShowApply = true })
        using (OnCommonDialog<NTFontDialogForm>(form =>
        {
            Snapshot(form, $"dialogs-font-{theme}");
            Click(form.CancelButton as Button ?? throw new InvalidOperationException());
        }))
        {
            font.ShowDialog(owner);
        }
    }

    // -----------------------------------------------------------------------------------------------------------------
    // FontDialog
    // -----------------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  The managed dialogs draw their text with GDI, as the native ones, whatever the application's default: with
    ///  GDI+ (applications that do not call SetCompatibleTextRenderingDefault(false)), the labels of the font dialog
    ///  were 21 pixels high, 18 pixels above their boxes and in front of them, and covered their top border.
    /// </summary>
    [Fact]
    public void FontDialog_LabelsDoNotOverlapTheirBoxes_InAGdiPlusApplication()
    {
        Control.UseCompatibleTextRenderingDefault = true;
        using Form owner = CreateOwner();
        List<string> overlaps = [];
        int labels = 0;
        using (FontDialog font = new() { ShowColor = true, ShowApply = true })
        using (OnCommonDialog<NTFontDialogForm>(form =>
        {
            void Check(Control parent)
            {
                foreach (Control a in parent.Controls)
                {
                    if (a is Label)
                    {
                        labels++;
                        Assert.False(((Label)a).UseCompatibleTextRendering);
                        overlaps.AddRange(parent.Controls.Cast<Control>()
                            .Where(b => b != a && a.Bounds.IntersectsWith(b.Bounds))
                            .Select(b => $"'{a.Text}' {a.Bounds} over {b.GetType().Name} {b.Bounds}"));
                    }

                    Check(a);
                }
            }

            Check(form);
            Snapshot(form, "dialogs-font-gdiplus-application");
            Click(form.CancelButton as Button ?? throw new InvalidOperationException());
        }))
        {
            font.ShowDialog(owner);
        }

        Assert.True(labels >= 5, $"{labels} labels");
        Assert.Empty(overlaps);

        // The application's own labels keep its default.
        using Label own = new() { Text = "GDI+", AutoSize = true };
        Assert.True(own.UseCompatibleTextRendering);
    }

    [Fact]
    public void FontDialog_ListsSelawik_AndReturnsTheChosenFont()
    {
        // A dialog left open by an earlier test would take the clicks of this one (on Windows CI a click landed on the
        // Quit button of a ThreadExceptionDialog, which ended the test host).
        Assert.Empty(Application.OpenForms.OfType<ThreadExceptionDialog>().Select(f => f.Text));
        QuitPressed = null;
        using Form owner = CreateOwner();
        using FontDialog dialog = new() { ShowColor = true };
        List<string> families = [];
        using (OnCommonDialog<NTFontDialogForm>(form =>
        {
            families = [.. form.NTFamilyList.Items.Cast<string>()];
            form.NTFamilyBox.Text = "Selawik";
            form.NTStyleBox.Text = "Bold Italic";
            form.NTSizeBox.Text = "14";
            form.NTUnderline!.Checked = true;
            form.NTColorBox!.SelectedIndex = 9;
            Click(form.NTOkButton);
        }))
        {
            Assert.Equal(DialogResult.OK, dialog.ShowDialog(owner));
        }

        Assert.Null(QuitPressed);
        Assert.Contains("Selawik", families);
        Assert.Equal("Selawik", dialog.Font.Name);
        Assert.Equal(14f, dialog.Font.SizeInPoints);
        Assert.Equal(FontStyle.Bold | FontStyle.Italic | FontStyle.Underline, dialog.Font.Style);
        Assert.Equal(Color.FromArgb(255, 0, 0), dialog.Color);
    }

    [Fact]
    public void FontDialog_SizeLimits_AndApply()
    {
        using Form owner = CreateOwner();
        using FontDialog dialog = new() { MinSize = 10, MaxSize = 20, ShowApply = true, Font = new Font("Selawik", 12f) };
        int applies = 0;
        float appliedSize = 0;
        dialog.Apply += (s, e) =>
        {
            applies++;
            appliedSize = dialog.Font.SizeInPoints;
        };

        string? message = null;
        string[] sizes = [];
        using (OnCommonDialog<NTFontDialogForm>(form =>
        {
            sizes = [.. form.NTSizeList.Items.Cast<string>()];
            form.NTSizeBox.Text = "16";
            Click(form.NTApplyButton!);
            using (OnMessageBox(box =>
            {
                message = box.NTText;
                WindowOf(box).KeyPress(Keys.Enter);
            }))
            {
                form.NTSizeBox.Text = "40";
                Click(form.NTOkButton);
            }

            Assert.True(form.Visible);
            Click(form.CancelButton as Button ?? throw new InvalidOperationException());
        }))
        {
            Assert.Equal(DialogResult.Cancel, dialog.ShowDialog(owner));
        }

        Assert.Equal(["10", "11", "12", "14", "16", "18", "20"], sizes);
        Assert.Equal(1, applies);
        Assert.Equal(16f, appliedSize);
        Assert.Contains("between 10 and 20", message);
    }

    /// <summary>The font dialog is a list dialog: it grows from its first size, and it cannot be made smaller than that.</summary>
    [Fact]
    public void FontDialog_ResizesItsLists_DownToItsFirstSize()
    {
        using Form owner = CreateOwner();
        using FontDialog dialog = new();
        using (OnCommonDialog<NTFontDialogForm>(form =>
        {
            Assert.Equal(FormBorderStyle.Sizable, form.FormBorderStyle);
            Assert.Equal(form.Size, form.MinimumSize);
            int familyWidth = form.NTFamilyList.Width;
            int styleLeft = form.NTStyleBox.Left;
            int okLeft = form.NTOkButton.Left;
            int okTop = form.NTOkButton.Top;
            int listHeight = form.NTFamilyList.Height;
            int effectsLeft = form.NTEffects!.Left;
            int effectsWidth = form.NTEffects.Width;
            int effectsTop = form.NTEffects.Top;
            int sampleLeft = form.NTSampleGroup.Left;
            int sampleWidth = form.NTSampleGroup.Width;
            int sampleTop = form.NTSampleGroup.Top;
            Size first = form.ClientSize;
            form.ClientSize = new Size(first.Width + 80, first.Height + 40);
            DoEvents();
            Assert.Equal(familyWidth + 80, form.NTFamilyList.Width);
            Assert.Equal(styleLeft + 80, form.NTStyleBox.Left);
            Assert.Equal(okLeft + 80, form.NTOkButton.Left);
            Assert.Equal(okTop + 40, form.NTOkButton.Top);
            Assert.Equal(listHeight + 40, form.NTFamilyList.Height);
            Assert.Equal(listHeight + 40, form.NTSizeList.Height);
            // The effects grow under the font column. The sample stays beside them, and moves down with the lists.
            Assert.Equal(effectsLeft, form.NTEffects.Left);
            Assert.Equal(effectsWidth + 80, form.NTEffects.Width);
            Assert.Equal(effectsTop + 40, form.NTEffects.Top);
            Assert.Equal(sampleLeft + 80, form.NTSampleGroup.Left);
            Assert.Equal(sampleWidth, form.NTSampleGroup.Width);
            Assert.Equal(sampleTop + 40, form.NTSampleGroup.Top);
            Assert.True(form.NTFamilyList.Bottom <= form.NTEffects.Top);
            Assert.True(form.NTEffects.Right <= form.NTSampleGroup.Left);
            // The buttons stay at the bottom right, under the sample and the script.
            Assert.True(form.NTSampleGroup.Bottom <= form.NTOkButton.Top);
            Assert.True(form.NTEffects.Bottom <= form.NTOkButton.Top);
            Assert.True(form.NTOkButton.Right < form.NTCancelButton.Left);
            AssertFontDialogInside(form);
            Snapshot(form, "dialogs-font-wide");

            form.Size = new Size(form.MinimumSize.Width - 40, form.MinimumSize.Height - 40);
            DoEvents();
            Assert.Equal(form.MinimumSize, form.Size);
            Assert.Equal(familyWidth, form.NTFamilyList.Width);
            Assert.Equal(styleLeft, form.NTStyleBox.Left);
            Assert.Equal(okLeft, form.NTOkButton.Left);
            Assert.Equal(listHeight, form.NTFamilyList.Height);
            Assert.Equal(effectsWidth, form.NTEffects.Width);
            Assert.Equal(sampleLeft, form.NTSampleGroup.Left);
            Click(form.CancelButton as Button ?? throw new InvalidOperationException());
        }))
        {
            Assert.Equal(DialogResult.Cancel, dialog.ShowDialog(owner));
        }
    }

    /// <summary>
    ///  Without effects the sample sits under the font column, so a wider dialog widens it there. With color, Apply
    ///  and Help, those stay clear of the lists.
    /// </summary>
    [Fact]
    public void FontDialog_Resize_KeepsTheSampleAndTheButtonsWithTheirColumns()
    {
        using Form owner = CreateOwner();
        using (FontDialog dialog = new() { ShowEffects = false })
        using (OnCommonDialog<NTFontDialogForm>(form =>
        {
            Assert.Null(form.NTEffects);
            int sampleLeft = form.NTSampleGroup.Left;
            int sampleWidth = form.NTSampleGroup.Width;
            int sampleTop = form.NTSampleGroup.Top;
            ComboBox script = form.Controls.OfType<ComboBox>().Single();
            int scriptLeft = script.Left;
            int scriptWidth = script.Width;
            Size first = form.ClientSize;
            form.ClientSize = new Size(first.Width + 80, first.Height + 40);
            DoEvents();
            Assert.Equal(sampleLeft, form.NTSampleGroup.Left);
            Assert.Equal(sampleWidth + 80, form.NTSampleGroup.Width);
            Assert.Equal(sampleTop + 40, form.NTSampleGroup.Top);
            Assert.Equal(scriptLeft, script.Left);
            Assert.Equal(scriptWidth + 80, script.Width);
            Assert.True(form.NTFamilyList.Bottom <= form.NTSampleGroup.Top);
            Assert.True(form.NTSampleGroup.Bottom <= form.NTOkButton.Top);
            Panel preview = form.NTSampleGroup.Controls.OfType<Panel>().Single();
            Assert.True(preview.Right <= form.NTSampleGroup.ClientSize.Width);
            AssertFontDialogInside(form);
            Snapshot(form, "dialogs-font-no-effects-wide");
            Click(form.CancelButton as Button ?? throw new InvalidOperationException());
        }))
        {
            Assert.Equal(DialogResult.Cancel, dialog.ShowDialog(owner));
        }

        using (FontDialog dialog = new() { ShowColor = true, ShowApply = true, ShowHelp = true })
        using (OnCommonDialog<NTFontDialogForm>(form =>
        {
            ComboBox color = form.NTColorBox!;
            int colorWidth = color.Width;
            int colorRightMargin = color.Parent!.ClientSize.Width - color.Right;
            int applyLeft = form.NTApplyButton!.Left;
            int helpLeft = form.NTHelpButton!.Left;
            int helpTop = form.NTHelpButton.Top;
            Size first = form.ClientSize;
            form.ClientSize = new Size(first.Width + 100, first.Height + 60);
            DoEvents();
            Assert.Equal(colorWidth + 100, color.Width);
            Assert.Equal(colorRightMargin, color.Parent!.ClientSize.Width - color.Right);
            Assert.Equal(applyLeft + 100, form.NTApplyButton.Left);
            Assert.Equal(helpLeft + 100, form.NTHelpButton.Left);
            Assert.Equal(helpTop + 60, form.NTHelpButton.Top);
            Assert.False(form.NTHelpButton.Bounds.IntersectsWith(form.NTEffects!.Bounds));
            Assert.False(form.NTApplyButton.Bounds.IntersectsWith(form.NTSampleGroup.Bounds));
            Assert.False(form.NTOkButton.Bounds.IntersectsWith(form.NTEffects.Bounds));
            // Left to right: OK, Cancel, Apply, Help.
            Assert.True(form.NTOkButton.Right < form.NTCancelButton.Left);
            Assert.True(form.NTCancelButton.Right < form.NTApplyButton.Left);
            Assert.True(form.NTApplyButton.Right < form.NTHelpButton.Left);
            AssertFontDialogInside(form);
            Snapshot(form, "dialogs-font-color-wide");
            Click(form.CancelButton as Button ?? throw new InvalidOperationException());
        }))
        {
            Assert.Equal(DialogResult.Cancel, dialog.ShowDialog(owner));
        }
    }

    private static void AssertFontDialogInside(NTFontDialogForm form)
    {
        foreach (Control control in form.Controls)
        {
            Assert.True(control.Left >= 0 && control.Top >= 0, control.Text);
            Assert.True(control.Right <= form.ClientSize.Width, $"{control.Text} right {control.Right}, client {form.ClientSize.Width}");
            Assert.True(control.Bottom <= form.ClientSize.Height, $"{control.Text} bottom {control.Bottom}, client {form.ClientSize.Height}");
        }
    }

    [Fact]
    public void Dialogs_OnAPhone_FitTheScreen()
    {
        IReadOnlyList<PlatformScreen> screens = Platform.Screens;
        Platform.Screens = [new PlatformScreen("PHONE", new Rectangle(0, 0, 400, 800), new Rectangle(0, 0, 400, 800), true)];
        try
        {
            using Form owner = CreateOwner();
            Rectangle screen = new(0, 0, 400, 800);

            // Task dialog: a card over a scrim.
            Rectangle card = Rectangle.Empty;
            using (OnTaskDialog((dialog, form) =>
            {
                Assert.True(form.NTCompact);
                card = form.NTCardBounds;
                Snapshot(form, "dialogs-taskdialog-phone");
                dialog.Close();
            }))
            {
                TaskDialog.ShowDialog(owner, CreateSnapshotPage());
            }

            Assert.Equal(16, card.X);
            Assert.Equal(400 - 32, card.Width);

            // Font and color dialogs, the exception dialog: inside the screen.
            using (FontDialog font = new() { ShowColor = true, ShowApply = true })
            using (OnCommonDialog<NTFontDialogForm>(form =>
            {
                Assert.Equal(FormBorderStyle.FixedDialog, form.FormBorderStyle);
                Assert.True(screen.Contains(form.Bounds), form.Bounds.ToString());
                Snapshot(form, "dialogs-font-phone");
                Click(form.CancelButton as Button ?? throw new InvalidOperationException());
            }))
            {
                font.ShowDialog(owner);
            }

            using (ColorDialog color = new() { FullOpen = true })
            using (OnCommonDialog<NTColorDialogForm>(form =>
            {
                Assert.True(form.Width <= 400, form.Bounds.ToString());
                Click(form.CancelButton as Button ?? throw new InvalidOperationException());
            }))
            {
                color.ShowDialog(owner);
            }

            using ThreadExceptionDialog exception = new(new InvalidOperationException("Something went wrong on the phone."));
            Assert.True(screen.Contains(exception.Bounds), exception.Bounds.ToString());
        }
        finally
        {
            Platform.Screens = screens;
        }
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Users of the dialogs
    // -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void DataGridView_DataErrorWithoutHandler_ShowsAMessageBox()
    {
        using Form owner = CreateOwner();
        DataGridView grid = new() { Bounds = new Rectangle(10, 10, 400, 200) };
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Number", ValueType = typeof(int) });
        grid.Rows.Add(1);
        owner.Controls.Add(grid);
        DoEvents();

        string? caption = null;
        MessageBoxIcon icon = MessageBoxIcon.None;
        using (OnMessageBox(box =>
        {
            caption = box.Text;
            icon = box.NTIconForTests;
            WindowOf(box).KeyPress(Keys.Enter);
        }))
        {
            grid.Focus();
            grid.CurrentCell = grid.Rows[0].Cells[0];
            grid.BeginEdit(true);
            grid.EditingControl!.Text = "not a number";
            grid.EndEdit();
        }

        Assert.Equal(SR.DataGridView_ErrorMessageCaption, caption);
        Assert.Equal(MessageBoxIcon.Error, icon);
    }

    [Fact]
    public void DropZone_BrowseWithoutHandler_ShowsAnOpenFileDialog()
    {
        using TempTree tree = new();
        using Form owner = CreateOwner();
        DropZone zone = new() { Bounds = new Rectangle(10, 10, 520, 300), Multiple = true, AllowedExtensions = [".txt", ".csv"], UploadMode = DropZoneUploadMode.Manual };
        owner.Controls.Add(zone);
        DoEvents();

        string[] listed = [];
        bool multiselect = false;
        using (OnCommonDialog<NTFileDialogForm>(form =>
        {
            form.NTNavigate(tree.Root);
            listed = form.NTListedNames;
            multiselect = form.NTList.MultiSelect;
            form.NTNameBox.Text = "\"notes.txt\" \"data.csv\"";
            Click(form.NTOkButton);
        }))
        {
            Rectangle browse = zone.GetBrowseBounds();
            Point p = zone.PointToScreen(new Point(browse.X + browse.Width / 2, browse.Y + browse.Height / 2));
            WindowOf(owner).Click(p.X - owner.Left, p.Y - owner.Top);
            DoEvents();
        }

        Assert.True(multiselect);
        Assert.Equal(["Folder A", "Folder B", "data.csv", "notes.txt"], listed);
        Assert.Equal(["notes.txt", "data.csv"], zone.Entries.Select(e => e.Name));
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Printing dialogs are not ported (System.Drawing.Printing is not part of System.Drawing.Managed).
    // -----------------------------------------------------------------------------------------------------------------
}
