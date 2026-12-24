// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

public class FormTests : HeadlessTest
{
    /// <summary>
    ///  An MDI child gives the focus back to the control that had it, also in a split container or a user control
    ///  (dotnet/winforms#2799): it went to the first control.
    /// </summary>
    [Fact]
    public void MdiChild_ActivatedAgain_FocusesTheSameControlInAContainer()
    {
        using Form main = new() { IsMdiContainer = true, Size = new Size(900, 600) };
        Form first = new() { MdiParent = main };
        TextBox top = new();
        SplitContainer split = new() { Top = 30, Size = new Size(300, 100) };
        TextBox left = new();
        Button right = new();
        split.Panel1.Controls.Add(left);
        split.Panel2.Controls.Add(right);
        first.Controls.Add(top);
        first.Controls.Add(split);
        Form second = new() { MdiParent = main };
        TextBox other = new();
        second.Controls.Add(other);
        main.Show();
        first.Show();
        second.Show();
        DoEvents();

        foreach (Control control in new Control[] { left, right, top })
        {
            first.Activate();
            control.Focus();
            Assert.True(control.Focused);

            int enters = 0;
            int leaves = 0;
            EventHandler onEnter = (_, _) => enters++;
            EventHandler onLeave = (_, _) => leaves++;
            control.Enter += onEnter;
            control.Leave += onLeave;
            second.Activate();
            DoEvents();
            Assert.True(other.Focused);
            Assert.Equal(1, leaves);
            Assert.Same(control == top ? top : split, first.ActiveControl);

            first.Activate();
            DoEvents();
            Assert.True(control.Focused, $"{first.ActiveControl} got the focus");
            Assert.Equal((1, 1), (enters, leaves));
            control.Enter -= onEnter;
            control.Leave -= onLeave;
        }
    }

    /// <summary>
    ///  The control that had the focus in a container of an MDI child was hidden or disabled while another child was
    ///  active: the first control gets the focus.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void MdiChild_ActivatedAgain_FocusesTheFirstControlWhenTheLastOneIsUnavailable(bool userControl, bool hide)
    {
        using Form main = new() { IsMdiContainer = true, Size = new Size(900, 600) };
        Form first = new() { MdiParent = main };
        TextBox top = new();
        TextBox inner = new();
        SplitContainer split = new() { Dock = DockStyle.Fill };
        split.Panel1.Controls.Add(inner);
        UserControl user = new() { Top = 30, Size = new Size(300, 100) };
        user.Controls.Add(userControl ? inner : split);
        first.Controls.Add(top);
        first.Controls.Add(user);
        Form second = new() { MdiParent = main };
        TextBox other = new();
        second.Controls.Add(other);
        main.Show();
        first.Show();
        second.Show();
        first.Activate();
        inner.Focus();
        second.Activate();
        DoEvents();
        Assert.True(other.Focused);

        if (hide)
        {
            inner.Visible = false;
        }
        else
        {
            inner.Enabled = false;
        }

        first.Activate();
        DoEvents();

        Assert.True(top.Focused, $"{first.ActiveControl} got the focus");
        Assert.Same(top, first.ActiveControl);

        // It can get the focus again when it is back.
        inner.Visible = inner.Enabled = true;
        inner.Focus();
        second.Activate();
        first.Activate();
        DoEvents();
        Assert.True(inner.Focused);
    }

    [Fact]
    public void Show_CreatesPlatformWindow_AndPresents()
    {
        using Form form = new() { Text = "Hello WinForms-NT", ClientSize = new Size(300, 200), StartPosition = FormStartPosition.Manual, Location = new Point(10, 10) };
        form.Show();
        DoEvents();

        Assert.True(form.IsHandleCreated);
        Assert.True(form.Visible);
        Assert.Equal(new Size(300, 200), form.ClientSize);
        Assert.True(WindowOf(form).Visible);
        Assert.True(WindowOf(form).PresentCount > 0);
        Assert.Equal(form.Bounds, WindowOf(form).Bounds);
        Snapshot(form, "Form_Basic");
    }

    [Fact]
    public void SizableForm_HasWindows10NonClientMetrics()
    {
        // Windows 10 (the default metrics of the themes, e.g. react-light): a 300x300 sizable form has a 284x261 client
        // area. The windows11 themes have a 32 pixel title bar (284x260, see NonClientMetricsTests).
        Application.SetTheme("react-light");
        using Form form = new() { Size = new Size(300, 300) };
        form.Show();
        Assert.Equal(new Size(284, 261), form.ClientSize);
    }

    [Fact]
    public void Events_LoadShownActivated_AreRaised()
    {
        List<string> events = [];
        using Form form = new();
        form.Load += (s, e) => events.Add("Load");
        form.Shown += (s, e) => events.Add("Shown");
        form.Activated += (s, e) => events.Add("Activated");
        form.Show();
        DoEvents();

        Assert.Equal("Load", events[0]);
        Assert.Contains("Activated", events);
        Assert.Contains("Shown", events);
    }

    [Fact]
    public void Close_RaisesClosingAndClosed_AndDisposes()
    {
        List<string> events = [];
        Form form = new();
        form.FormClosing += (s, e) => events.Add("FormClosing");
        form.FormClosed += (s, e) => events.Add("FormClosed");
        form.Show();
        form.Close();

        Assert.Equal(["FormClosing", "FormClosed"], events);
        Assert.True(form.IsDisposed);
        Assert.DoesNotContain(form, Application.OpenForms.Cast<Form>());
    }

    [Fact]
    public void Close_CanBeCancelled()
    {
        using Form form = new();
        form.FormClosing += (s, e) => e.Cancel = true;
        form.Show();
        form.Close();

        Assert.False(form.IsDisposed);
        Assert.True(form.Visible);
    }

    [Fact]
    public void PlatformCloseRequest_ClosesForm()
    {
        Form form = new();
        form.Show();
        Assert.True(WindowOf(form).RequestClose());
        Assert.True(form.IsDisposed);
    }

    [Fact]
    public void RecreateHandle_KeepsTheFormInOpenForms()
    {
        using Form form = new() { Text = "Recreated", ClientSize = new Size(200, 100) };
        form.Show();
        DoEvents();
        Assert.Contains(form, Application.OpenForms.Cast<Form>());

        // ShowInTaskbar and RightToLeft recreate the handle: the form stays open.
        form.ShowInTaskbar = false;
        Assert.Contains(form, Application.OpenForms.Cast<Form>());
        form.RightToLeft = RightToLeft.Yes;
        Assert.Contains(form, Application.OpenForms.Cast<Form>());
        Assert.True(form.Visible);

        form.Close();
        Assert.DoesNotContain(form, Application.OpenForms.Cast<Form>());
    }

    /// <summary>
    ///  The window of the form is shown or hidden by a native call that WinForms-NT did not make
    ///  (IPlatformWindowSink.OnVisibilityChanged): the form follows it, without showing or hiding the window again.
    /// </summary>
    [Fact]
    public void WindowShownOrHiddenFromOutside_UpdatesVisible()
    {
        using Form form = new() { Size = new Size(300, 200) };
        form.Show();
        form.Hide();
        List<bool> changes = [];
        int paints = 0;
        form.VisibleChanged += (_, _) => changes.Add(form.Visible);
        form.Paint += (_, _) => paints++;
        System.Windows.Forms.Platform.IPlatformWindow window = form.NTOwnWindow!.Window;
        System.Windows.Forms.Platform.IPlatformWindowSink sink = form.NTOwnWindow;

        window.Show(activate: false);
        sink.OnVisibilityChanged(true);
        sink.OnVisibilityChanged(true);
        Assert.True(form.Visible);
        Assert.True(paints > 0);
        Assert.Equal([true], changes);

        // Out of date: the window is still visible.
        sink.OnVisibilityChanged(false);
        Assert.True(form.Visible);

        window.Hide();
        sink.OnVisibilityChanged(false);
        Assert.False(form.Visible);
        Assert.Equal([true, false], changes);
    }

    /// <summary>
    ///  A font change scales the controls of a maximized form, not the form (dotnet/winforms#12481): it became larger
    ///  than the screen, with the controls at its right and bottom sides out of sight.
    /// </summary>
    [Fact]
    public void Maximized_FontChange_KeepsTheSizeAndTheAnchors()
    {
        using Form form = new() { ClientSize = new Size(500, 300), AutoScaleMode = AutoScaleMode.Font, AutoScaleDimensions = new SizeF(7, 15) };
        Button button = new() { Bounds = new Rectangle(400, 250, 75, 23), Anchor = AnchorStyles.Right | AnchorStyles.Bottom };
        form.Controls.Add(button);
        form.Show();
        Size normal = form.Size;
        form.WindowState = FormWindowState.Maximized;
        DoEvents();
        Rectangle maximized = form.Bounds;

        form.Font = new Font(form.Font.FontFamily, 14f);
        DoEvents();

        Assert.Equal(maximized, form.Bounds);
        Assert.True(button.Width > 75);
        Assert.InRange(form.ClientSize.Width - button.Right, 25, 50);
        Assert.InRange(form.ClientSize.Height - button.Bottom, 27, 54);

        form.WindowState = FormWindowState.Normal;
        DoEvents();
        Assert.Equal(normal, form.Size);
        Assert.InRange(form.ClientSize.Width - button.Right, 25, 50);
    }

    /// <summary>RestoreBounds of a maximized or minimized form are its normal bounds, not the ones it has in that state.</summary>
    [Theory]
    [InlineData(FormWindowState.Maximized)]
    [InlineData(FormWindowState.Minimized)]
    public void RestoreBounds_AreTheNormalBounds(FormWindowState state)
    {
        Rectangle normal = new(120, 90, 500, 300);
        using Form form = new() { StartPosition = FormStartPosition.Manual, Bounds = normal };
        form.Show();
        DoEvents();
        Assert.Equal(normal, form.RestoreBounds);

        form.WindowState = state;
        DoEvents();
        Assert.Equal(normal, form.RestoreBounds);
        form.Font = new Font(form.Font.FontFamily, 14f);
        DoEvents();
        Assert.Equal(normal, form.RestoreBounds);

        form.WindowState = FormWindowState.Normal;
        DoEvents();
        Assert.Equal(form.Bounds, form.RestoreBounds);
        form.Location = new Point(60, 50);
        DoEvents();
        Assert.Equal(form.Bounds, form.RestoreBounds);
    }

    [Theory]
    [InlineData(FormWindowState.Maximized)]
    [InlineData(FormWindowState.Minimized)]
    public void RestoreBounds_OfAnMdiChild_AreTheNormalBounds(FormWindowState state)
    {
        using Form main = new() { IsMdiContainer = true, Size = new Size(900, 600) };
        Rectangle normal = new(30, 20, 300, 200);
        Form child = new() { MdiParent = main, StartPosition = FormStartPosition.Manual, Bounds = normal };
        main.Show();
        child.Show();
        DoEvents();

        child.WindowState = state;
        DoEvents();
        Assert.NotEqual(normal, child.Bounds);
        Assert.Equal(normal, child.RestoreBounds);
        main.Size = new Size(1000, 700);
        DoEvents();
        Assert.Equal(normal, child.RestoreBounds);

        child.WindowState = FormWindowState.Normal;
        DoEvents();
        Assert.Equal(normal, child.Bounds);
        Assert.Equal(normal, child.RestoreBounds);
    }
}
