
Form form = new() { Text = "Hello, WinForms-NT", ClientSize = new Size(320, 120) };
Button button = new() { Text = "Click me", Location = new Point(110, 40), AutoSize = true };
button.Click += (_, _) => MessageBox.Show("Hello from " + Environment.OSVersion.Platform);
form.Controls.Add(button);
// tests/Packaging/run.sh: report and close once shown.
form.Shown += (_, _) =>
{
    Console.WriteLine("WFNT-SHOWN PackageReference");
    if (Environment.GetEnvironmentVariable("WINFORMS_NT_TEST_EXIT") == "1")
    {
        form.BeginInvoke(new Action(form.Close));
    }
};
Application.Run(form);
