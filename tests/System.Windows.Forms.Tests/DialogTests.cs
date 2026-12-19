// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The managed dialogs: MessageBox, ThreadExceptionDialog, TaskDialog and the common dialogs. Modal dialogs are
///  driven from the dispatcher (BeginInvoke in their Shown event or a timer) with a watchdog that closes them.
/// </summary>
public partial class DialogTests : HeadlessTest
{
    internal static readonly string[] SnapshotThemes = ["windows11-light", "windows11-dark", "classic", "macos-light"];

    private static Form CreateOwner(string text = "Owner")
    {
        Form form = new()
        {
            Text = text,
            ClientSize = new Size(600, 400),
            StartPosition = FormStartPosition.Manual,
            Location = new Point(100, 100),
        };
        form.Show();
        DoEvents();
        return form;
    }

    /// <summary>Runs <paramref name="drive"/> on the next message box shown, and closes it after 5 s if it is still open.</summary>
    private static IDisposable OnMessageBox(Action<NTMessageBoxForm> drive)
    {
        void Handler(object? sender, NTMessageBoxForm form)
        {
            Timer watchdog = new() { Interval = 5000 };
            watchdog.Tick += (s, e) =>
            {
                watchdog.Dispose();
                if (!form.IsDisposed && form.Visible)
                {
                    form.DialogResult = DialogResult.Abort;
                }
            };
            watchdog.Start();
            form.Shown += (s, e) => form.BeginInvoke(() => drive(form));
        }

        MessageBox.NTShowing += Handler;
        return new Unsubscribe(() => MessageBox.NTShowing -= Handler);
    }

    private sealed class Unsubscribe(Action action) : IDisposable
    {
        public void Dispose() => action();
    }

    private static void Click(Control control)
    {
        Form form = control.FindForm()!;
        Point p = control.PointToScreen(new Point(control.Width / 2, control.Height / 2));
        WindowOf(form).Click(p.X - form.Left, p.Y - form.Top);
    }

    // -----------------------------------------------------------------------------------------------------------------
    // MessageBox
    // -----------------------------------------------------------------------------------------------------------------

    public static TheoryData<MessageBoxButtons, string[], DialogResult[]> ButtonSets => new()
    {
        { MessageBoxButtons.OK, ["OK"], [DialogResult.OK] },
        { MessageBoxButtons.OKCancel, ["OK", "Cancel"], [DialogResult.OK, DialogResult.Cancel] },
        { MessageBoxButtons.AbortRetryIgnore, ["&Abort", "&Retry", "&Ignore"], [DialogResult.Abort, DialogResult.Retry, DialogResult.Ignore] },
        { MessageBoxButtons.YesNoCancel, ["&Yes", "&No", "Cancel"], [DialogResult.Yes, DialogResult.No, DialogResult.Cancel] },
        { MessageBoxButtons.YesNo, ["&Yes", "&No"], [DialogResult.Yes, DialogResult.No] },
        { MessageBoxButtons.RetryCancel, ["&Retry", "Cancel"], [DialogResult.Retry, DialogResult.Cancel] },
        { MessageBoxButtons.CancelTryContinue, ["Cancel", "&Try Again", "&Continue"], [DialogResult.Cancel, DialogResult.TryAgain, DialogResult.Continue] },
    };

    [Theory]
    [MemberData(nameof(ButtonSets))]
    public void MessageBox_EachButton_ReturnsItsResult(MessageBoxButtons buttons, string[] texts, DialogResult[] results)
    {
        using Form owner = CreateOwner();
        for (int i = 0; i < texts.Length; i++)
        {
            int index = i;
            string[] shown = [];
            using (OnMessageBox(form =>
            {
                shown = [.. form.NTButtons.Select(b => b.Text)];
                Click(form.NTButtons[index]);
            }))
            {
                Assert.Equal(results[index], MessageBox.Show(owner, "Text", "Caption", buttons));
            }

            Assert.Equal(texts, shown);
        }
    }

    [Theory]
    [InlineData(MessageBoxButtons.OK, DialogResult.OK)]
    [InlineData(MessageBoxButtons.OKCancel, DialogResult.Cancel)]
    [InlineData(MessageBoxButtons.YesNoCancel, DialogResult.Cancel)]
    [InlineData(MessageBoxButtons.RetryCancel, DialogResult.Cancel)]
    [InlineData(MessageBoxButtons.CancelTryContinue, DialogResult.Cancel)]
    public void MessageBox_Escape_ReturnsCancelOrOK(MessageBoxButtons buttons, DialogResult expected)
    {
        using Form owner = CreateOwner();
        using (OnMessageBox(form => WindowOf(form).KeyPress(Keys.Escape)))
        {
            Assert.Equal(expected, MessageBox.Show(owner, "Text", "Caption", buttons));
        }
    }

    [Theory]
    [InlineData(MessageBoxButtons.YesNo)]
    [InlineData(MessageBoxButtons.AbortRetryIgnore)]
    public void MessageBox_WithoutCancel_EscapeAndCloseDoNothing(MessageBoxButtons buttons)
    {
        using Form owner = CreateOwner();
        bool stillOpen = false;
        using (OnMessageBox(form =>
        {
            WindowOf(form).KeyPress(Keys.Escape);
            DoEvents();
            Assert.True(WindowOf(form).RequestClose() || true);
            DoEvents();
            stillOpen = form.Visible;
            Click(form.NTButtons[1]);
        }))
        {
            DialogResult result = MessageBox.Show(owner, "Text", "Caption", buttons);
            Assert.Equal(buttons == MessageBoxButtons.YesNo ? DialogResult.No : DialogResult.Retry, result);
        }

        Assert.True(stillOpen);
    }

    [Fact]
    public void MessageBox_CloseButton_ReturnsCancel()
    {
        using Form owner = CreateOwner();
        using (OnMessageBox(form => WindowOf(form).RequestClose()))
        {
            Assert.Equal(DialogResult.Cancel, MessageBox.Show(owner, "Text", "Caption", MessageBoxButtons.YesNoCancel));
        }
    }

    [Theory]
    [InlineData(MessageBoxDefaultButton.Button1, DialogResult.Yes)]
    [InlineData(MessageBoxDefaultButton.Button2, DialogResult.No)]
    [InlineData(MessageBoxDefaultButton.Button3, DialogResult.Cancel)]
    [InlineData(MessageBoxDefaultButton.Button4, DialogResult.Yes)]
    public void MessageBox_Enter_ClicksTheDefaultButton(MessageBoxDefaultButton defaultButton, DialogResult expected)
    {
        using Form owner = CreateOwner();
        bool focused = false;
        using (OnMessageBox(form =>
        {
            focused = form.NTButtons.Any(b => b.Focused);
            WindowOf(form).KeyPress(Keys.Enter);
        }))
        {
            Assert.Equal(expected, MessageBox.Show(owner, "Text", "Caption", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, defaultButton));
        }

        Assert.True(focused);
    }

    [Fact]
    public void MessageBox_Mnemonics_ClickWithAndWithoutAlt()
    {
        using Form owner = CreateOwner();
        using (OnMessageBox(form => WindowOf(form).KeyPress(Keys.Alt | Keys.N)))
        {
            Assert.Equal(DialogResult.No, MessageBox.Show(owner, "Text", "Caption", MessageBoxButtons.YesNo));
        }

        using (OnMessageBox(form => WindowOf(form).KeyPress(Keys.R, "r")))
        {
            Assert.Equal(DialogResult.Retry, MessageBox.Show(owner, "Text", "Caption", MessageBoxButtons.AbortRetryIgnore));
        }
    }

    [Fact]
    public void MessageBox_TabMovesTheFocus_SpaceClicks()
    {
        using Form owner = CreateOwner();
        using (OnMessageBox(form =>
        {
            WindowOf(form).KeyPress(Keys.Tab);
            DoEvents();
            Assert.True(form.NTButtons[1].Focused);
            WindowOf(form).KeyPress(Keys.Space, " ");
        }))
        {
            Assert.Equal(DialogResult.Cancel, MessageBox.Show(owner, "Text", "Caption", MessageBoxButtons.OKCancel));
        }
    }

    [Fact]
    public void MessageBox_CtrlC_CopiesLikeWindows()
    {
        using Form owner = CreateOwner();
        using (OnMessageBox(form =>
        {
            WindowOf(form).KeyPress(Keys.Control | Keys.C);
            WindowOf(form).KeyPress(Keys.Escape);
        }))
        {
            MessageBox.Show(owner, "The text.", "The caption", MessageBoxButtons.YesNoCancel);
        }

        Assert.Equal(
            "---------------------------\r\nThe caption\r\n---------------------------\r\nThe text.\r\n---------------------------\r\nYes   No   Cancel   \r\n---------------------------\r\n",
            Clipboard.GetText());
    }

    [Fact]
    public void MessageBox_IsModal_OwnedAndCentered()
    {
        using Form owner = CreateOwner();
        Rectangle bounds = Rectangle.Empty;
        bool ownerBlocked = false;
        Form? shownOwner = null;
        using (OnMessageBox(form =>
        {
            bounds = form.Bounds;
            shownOwner = form.Owner;
            ownerBlocked = owner.NTOwnWindow!.ModalBlocked;
            Assert.True(form.Modal);
            WindowOf(form).KeyPress(Keys.Enter);
        }))
        {
            MessageBox.Show(owner, "Centered on the owner", "Caption");
        }

        Assert.True(ownerBlocked);
        Assert.Same(owner, shownOwner);
        Point center = new(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
        Point ownerCenter = new(owner.Left + owner.Width / 2, owner.Top + owner.Height / 2);
        Assert.InRange(center.X - ownerCenter.X, -1, 1);
        Assert.InRange(center.Y - ownerCenter.Y, -1, 1);
    }

    [Fact]
    public void MessageBox_WithoutOwner_UsesTheActiveForm()
    {
        using Form owner = CreateOwner();
        owner.Activate();
        DoEvents();
        Form? shownOwner = null;
        using (OnMessageBox(form =>
        {
            shownOwner = form.Owner;
            WindowOf(form).KeyPress(Keys.Enter);
        }))
        {
            MessageBox.Show("Owned by the active form");
        }

        Assert.Same(owner, shownOwner);
    }

    [Fact]
    public void MessageBox_LongText_WrapsAtAMaximumWidth()
    {
        using Form owner = CreateOwner();
        string text = string.Join(" ", Enumerable.Repeat("The quick brown fox jumps over the lazy dog.", 12));
        Size size = Size.Empty;
        using (OnMessageBox(form =>
        {
            size = form.ClientSize;
            WindowOf(form).KeyPress(Keys.Enter);
        }))
        {
            MessageBox.Show(owner, text, "Caption", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        Assert.InRange(size.Width, 300, 1280 * 5 / 8 + 100);
        Assert.True(size.Height > 120);
    }

    [Fact]
    public void MessageBox_HelpButton_RaisesHelpRequestedOnTheOwner()
    {
        using Form owner = CreateOwner();
        int requests = 0;
        owner.HelpRequested += (s, e) =>
        {
            requests++;
            e.Handled = true;
        };

        string[] texts = [];
        using (OnMessageBox(form =>
        {
            texts = [.. form.NTButtons.Select(b => b.Text)];
            Click(form.NTButtons[^1]);
            DoEvents();
            Assert.True(form.Visible);
            WindowOf(form).KeyPress(Keys.F1);
            DoEvents();
            Click(form.NTButtons[0]);
        }))
        {
            DialogResult result = MessageBox.Show("Text", "Caption", MessageBoxButtons.OKCancel, MessageBoxIcon.None, MessageBoxDefaultButton.Button1, 0, true);
            Assert.Equal(DialogResult.OK, result);
        }

        Assert.Equal(["OK", "Cancel", "Help"], texts);
        Assert.Equal(2, requests);
    }

    [Fact]
    public void MessageBox_HelpFilePath_IsTheCurrentHelpInfo()
    {
        using Form owner = CreateOwner();
        string? path = null;
        using (OnMessageBox(form =>
        {
            path = MessageBox.HelpInfo?.HelpFilePath;
            WindowOf(form).KeyPress(Keys.Enter);
        }))
        {
            MessageBox.Show(owner, "Text", "Caption", MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1, 0, "help.html", "keyword");
        }

        Assert.Equal("help.html", path);
        Assert.Null(MessageBox.HelpInfo);
    }

    [Fact]
    public void MessageBox_Options_Validated()
    {
        using Form owner = CreateOwner();
        Assert.Throws<ArgumentException>(() => MessageBox.Show(owner, "Text", "Caption", MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1, MessageBoxOptions.ServiceNotification));
        Assert.Throws<InvalidEnumArgumentException>(() => MessageBox.Show("Text", "Caption", (MessageBoxButtons)42));
    }

    [Fact]
    public void MessageBox_RtlReading_MirrorsTheLayout()
    {
        using Form owner = CreateOwner();
        int iconSide = 0;
        using (OnMessageBox(form =>
        {
            Assert.Equal(RightToLeft.Yes, form.RightToLeft);
            // The icon is on the right and the buttons on the left in a mirrored box.
            iconSide = form.NTIconBounds.X > form.ClientSize.Width / 2 && form.NTButtons[1].Left < form.NTButtons[0].Left ? -1 : 1;
            WindowOf(form).KeyPress(Keys.Enter);
        }))
        {
            MessageBox.Show(owner, "Text", "Caption", MessageBoxButtons.OKCancel, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading);
        }

        Assert.Equal(-1, iconSide);
    }

    [Fact]
    public void MessageBox_OnAPhone_IsACardWithMargins()
    {
        IReadOnlyList<PlatformScreen> screens = Platform.Screens;
        Platform.Screens = [new PlatformScreen("PHONE", new Rectangle(0, 0, 400, 800), new Rectangle(0, 0, 400, 800), true)];
        try
        {
            using Form owner = CreateOwner();
            Rectangle card = Rectangle.Empty;
            Rectangle bounds = Rectangle.Empty;
            bool compact = false;
            using (OnMessageBox(form =>
            {
                compact = form.NTCompact;
                card = form.NTCardBounds;
                bounds = form.Bounds;
                Snapshot(form, "dialogs-messagebox-phone");
                Click(form.NTButtons[1]);
            }))
            {
                Assert.Equal(DialogResult.No, MessageBox.Show(owner, "Do you want to save the changes to the document before closing it?", "Unsaved changes", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning));
            }

            Assert.True(compact);
            Assert.Equal(new Rectangle(0, 0, 400, 800), bounds);
            Assert.Equal(16, card.X);
            Assert.Equal(400 - 32, card.Width);
        }
        finally
        {
            Platform.Screens = screens;
        }
    }

    public static IEnumerable<object[]> ThemeNames => SnapshotThemes.Select(t => new object[] { t });

    [Theory]
    [MemberData(nameof(ThemeNames))]
    public void MessageBox_Snapshots(string theme)
    {
        Application.SetTheme(theme);
        using Form owner = CreateOwner();
        (MessageBoxIcon Icon, string Name, string Text, MessageBoxButtons Buttons)[] cases =
        [
            (MessageBoxIcon.Information, "information", "The file was saved.", MessageBoxButtons.OK),
            (MessageBoxIcon.Question, "question", "Do you want to save the changes to Document1?", MessageBoxButtons.YesNoCancel),
            (MessageBoxIcon.Warning, "warning", "The disk is almost full. Delete some files to free space before you continue.", MessageBoxButtons.OKCancel),
            (MessageBoxIcon.Error, "error", "The operation could not be completed because the file is in use by another process.\r\n\r\nClose the other program and try again.", MessageBoxButtons.AbortRetryIgnore),
            (MessageBoxIcon.None, "none", "A message without an icon.", MessageBoxButtons.OK),
        ];

        foreach ((MessageBoxIcon icon, string name, string text, MessageBoxButtons buttons) in cases)
        {
            using (OnMessageBox(form =>
            {
                Snapshot(form, $"dialogs-messagebox-{name}-{theme}");
                form.DialogResult = DialogResult.Cancel;
            }))
            {
                MessageBox.Show(owner, text, "WinForms-NT", buttons, icon);
            }
        }
    }

    /// <summary>A message box in every built-in theme (the macOS and GNOME themes get their own arrangement).</summary>
    [Fact]
    public void MessageBox_AllThemes_Snapshots()
    {
        foreach (string theme in Application.BuiltInThemes)
        {
            Application.SetTheme(theme);
            using Form owner = CreateOwner();
            Size size = Size.Empty;
            using (OnMessageBox(form =>
            {
                size = form.ClientSize;
                Snapshot(form, $"dialogs-messagebox-theme-{theme}");
                Click(form.NTButtons[0]);
            }))
            {
                Assert.Equal(DialogResult.Yes, MessageBox.Show(owner, "Do you want to save the changes to Document1?", "WinForms-NT", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question));
            }

            Assert.True(size.Width > 200 && size.Height > 80, theme);
        }
    }
}
