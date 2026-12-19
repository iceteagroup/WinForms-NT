// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Testing;

namespace System.Windows.Forms.Tests;

/// <summary>The public headless test API: what an application's own UI tests use.</summary>
public sealed class HeadlessAppTests
{
    private sealed class GreetForm : Form
    {
        public GreetForm()
        {
            Name = "greet";
            ClientSize = new Size(300, 140);
            var name = new TextBox { Name = "nameBox", Location = new Point(10, 10), Width = 200 };
            var status = new Label { Name = "status", Location = new Point(10, 80), AutoSize = true };
            var ok = new Button { Name = "okButton", Text = "OK", Location = new Point(10, 40) };
            ok.Click += (_, _) => status.Text = "Hello, " + name.Text;
            var fail = new Button { Name = "failButton", Text = "Fail", Location = new Point(100, 40) };
            fail.Click += (_, _) => throw new InvalidOperationException("handler failed");
            AcceptButton = ok;
            Controls.AddRange([name, ok, fail, status]);
        }
    }

    [Fact]
    public void TypesClicksFindsAndTakesScreenshots()
    {
        using HeadlessApp app = HeadlessApp.Start();
        GreetForm form = app.Show(new GreetForm());
        app.Type("nameBox", "Linus");
        Assert.Equal("Linus", app.Find<TextBox>("nameBox").Text);
        app.Click("okButton");
        Assert.Equal("Hello, Linus", app.Find<Label>("status").Text);

        // Enter presses the accept button.
        app.Find<Label>("status").Text = "";
        app.Press("Enter");
        Assert.Equal("Hello, Linus", app.Find<Label>("status").Text);

        Assert.Same(form, app.Find<Form>("greet"));
        Assert.Throws<InvalidOperationException>(() => app.Find("missing"));
        using Bitmap shot = app.Screenshot(form);
        Assert.True(shot.Width >= 300 && shot.Height >= 140);
    }

    [Fact]
    public void HandlerExceptionsFailTheCallThatRanThem()
    {
        using HeadlessApp app = HeadlessApp.Start();
        app.Show(new GreetForm());
        InvalidOperationException e = Assert.Throws<InvalidOperationException>(() => app.Click("failButton"));
        Assert.Equal("handler failed", e.Message);
        Assert.Throws<InvalidOperationException>(() => HeadlessApp.Start());
    }

    [Fact]
    public void WaitUntilRunsTimers()
    {
        using HeadlessApp app = HeadlessApp.Start();
        app.Show(new GreetForm());
        bool ticked = false;
        using var timer = new Timer { Interval = 20 };
        timer.Tick += (_, _) => ticked = true;
        timer.Start();
        app.WaitUntil(() => ticked);
        Assert.True(ticked);
        Assert.Throws<TimeoutException>(() => app.WaitUntil(() => false, TimeSpan.FromMilliseconds(50)));
    }
}
