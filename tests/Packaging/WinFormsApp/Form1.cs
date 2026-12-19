namespace WinFormsApp;

public partial class Form1 : Form
{
    public Form1()
    {
        InitializeComponent();
    }

    // The checks of tests/Packaging/run.sh: what ApplicationConfiguration.Initialize() set, then (WINFORMS_NT_TEST_EXIT=1) close.
    private void Form1_Shown(object? sender, EventArgs e)
    {
        Console.WriteLine($"WFNT-SHOWN HighDpiMode={Application.HighDpiMode} Font={Font.Name}, {Font.SizeInPoints}pt, {Font.Style} Platform={Environment.OSVersion.Platform}");
        if (Environment.GetEnvironmentVariable("WINFORMS_NT_TEST_EXIT") == "1")
        {
            BeginInvoke(new Action(Close));
        }
    }

    private void button1_Click(object? sender, EventArgs e)
    {
        label1.Text = "Clicked";
        Console.WriteLine("WFNT-CLICK");
    }
}
