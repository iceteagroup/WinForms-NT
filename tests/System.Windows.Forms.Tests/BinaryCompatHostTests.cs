// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

/// <summary>
///  What compiled applications run by winforms-nt needed from WinForms-NT (docs/BINARY-COMPAT.md): the executable
///  path a host can set, and the MDI activation of documents opened before the container is shown.
/// </summary>
public class BinaryCompatHostTests : HeadlessTest
{
    [Fact]
    public void ExecutablePath_IsWhatTheHostSays()
    {
        string processPath = Application.ExecutablePath;
        try
        {
            AppContext.SetData("System.Windows.Forms.ExecutablePath", "/opt/app/App.exe");
            Assert.Equal("/opt/app/App.exe", Application.ExecutablePath);
        }
        finally
        {
            AppContext.SetData("System.Windows.Forms.ExecutablePath", null);
        }

        Assert.Equal(processPath, Application.ExecutablePath);
    }

    [Fact]
    public void MdiChildShownBeforeTheContainer_IsAnnouncedWhenTheContainerShows()
    {
        using Form parent = new() { IsMdiContainer = true, ClientSize = new Size(500, 300), StartPosition = FormStartPosition.Manual };
        List<string?> active = [];
        parent.MdiChildActivate += (_, _) => active.Add(parent.ActiveMdiChild?.Text);

        // An editor that opens its documents before Application.Run: the child is not visible yet, so the handlers
        // see no active child at this point.
        Form child = new() { MdiParent = parent, Text = "document" };
        child.Show();
        Assert.DoesNotContain("document", active);

        parent.Show();
        DoEvents();
        Assert.Same(child, parent.ActiveMdiChild);
        Assert.Equal("document", active[^1]);

        // Shown again later (hidden and shown): no further announcement of the same child.
        int count = active.Count;
        parent.Hide();
        parent.Show();
        DoEvents();
        Assert.Equal(count, active.Count);
    }
}
