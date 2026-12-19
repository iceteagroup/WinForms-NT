// The headless platform is one per process: run the UI tests one at a time.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Company.ClassLibrary1;

public class UITests
{
    [Fact]
    public void ClickUpdatesTheLabel()
    {
        using var app = HeadlessApp.Start();          // a 1280 x 800 screen, reduced motion, English texts

        // A form of the app under test goes here (new MainForm()); this one is built in place.
        var form = new Form { Text = "Under test", ClientSize = new Size(320, 120) };
        var button = new Button { Name = "okButton", Text = "OK", Location = new Point(16, 16), AutoSize = true };
        var status = new Label { Name = "status", Text = "Waiting", Location = new Point(16, 64), AutoSize = true };
        button.Click += (_, _) => status.Text = "Clicked";
        form.Controls.AddRange([button, status]);

        app.Show(form);
        app.Click("okButton");                        // mouse down and up at the middle of the control

        Assert.Equal("Clicked", app.Find<Label>("status").Text);
        app.Screenshot(form, Path.Combine(AppContext.BaseDirectory, "ui-test.png"));
    }
}
