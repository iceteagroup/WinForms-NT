// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using AllControls;

namespace System.Windows.Forms.Tests;

/// <summary>The AllControls sample: every tab is created, its dynamic actions run, nothing throws (small data sets).</summary>
public class AllControlsSampleTests : HeadlessTest
{
    private static MainForm CreateForm()
    {
        MainForm form = new(new DemoContext { DataScale = 0.02, Live = false })
        {
            StartPosition = FormStartPosition.Manual,
            Location = new Point(0, 0),
        };
        form.Show();
        DoEvents();
        return form;
    }

    [Fact]
    public void Opens_WithOnlyTheFirstPageCreated()
    {
        using MainForm form = CreateForm();
        Assert.Equal(MainForm.Tabs.Length, form.TabControl.TabCount);
        Assert.Single(form.CreatedPages);
        Assert.Equal(0, form.TabControl.SelectedIndex);
        Assert.StartsWith("Tab 1/", form.Controls.OfType<StatusStrip>().Single().Items["TabStatus"]!.Text, StringComparison.Ordinal);
        Assert.Contains("Clicks: 0", form.StatusCounts, StringComparison.Ordinal);

        // A page is created on the first selection of its tab only.
        form.TabControl.SelectedIndex = 4;
        DoEvents();
        Assert.Equal(2, form.CreatedPages.Count);
        Assert.Contains("Orders: 200 of 200", form.StatusCounts, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryTab_RunsItsSmokeActions_WithoutFailures()
    {
        // As under Application.Run: BackgroundWorker events come back on the UI thread (xUnit installs its own context).
        SynchronizationContext? previous = SynchronizationContext.Current;
        using WindowsFormsSynchronizationContext context = new();
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            RunEveryTab();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    private static void RunEveryTab()
    {
        using MainForm form = CreateForm();
        List<string> log = [];
        Smoke smoke = AllControls.Program.RunSmoke(form, log.Add);
        Assert.True(smoke.Failures.Count == 0, string.Join(Environment.NewLine, smoke.Failures));
        Assert.Equal(MainForm.Tabs.Length, form.CreatedPages.Count);
        Assert.True(smoke.Steps > MainForm.Tabs.Length * 3, $"{smoke.Steps} steps");
        Assert.Null(QuitPressed);
        for (int i = 0; i < MainForm.Tabs.Length; i++)
        {
            form.TabControl.SelectedIndex = i;
            DoEvents();
            Assert.False(string.IsNullOrEmpty(form.StatusCounts), MainForm.Tabs[i].Title + ": the status strip shows the counts of the page");
            Snapshot(form, "AllControls-" + MainForm.Tabs[i].Slug);
        }
    }
}
