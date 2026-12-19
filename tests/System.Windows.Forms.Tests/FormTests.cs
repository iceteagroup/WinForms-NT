// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

public class FormTests : HeadlessTest
{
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
}
