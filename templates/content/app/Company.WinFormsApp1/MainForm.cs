namespace Company.WinFormsApp1;

#if (markup)
/// <summary>
///  The main form, written in fluent markup: the layout, the bindings and the event handlers in one expression.
///  Build() runs again after a code change under hot reload (dotnet watch).
/// </summary>
public class MainForm : Form, IMarkupView
{
    private int _clicks;

    public MainForm()
    {
        this.Text("Company.WinFormsApp1")
            .ClientSize(new Size(640, 400))
            .StartPosition(FormStartPosition.CenterScreen)
            .Padding(16);
        Build();
    }

    public void Build()
    {
        Label status = new Label().Text("Not clicked yet").AutoSize(true).Margin(12, 8, 0, 0);
        this.Children(
            new TableLayoutPanel()
                .DockFill()
                .Columns(Auto, Star)
                .Rows(Auto, Auto, Star)
                .Children(
                    new Label().Text("Hello, WinForms NT").AutoSize(true).Font(size: 18, bold: true).Cell(0, 0).ColumnSpan(2),
                    new Button().Text("Click me").AutoSize(true).Margin(0, 16, 0, 0).Cell(1, 0)
                        .OnClick(_ => status.Text = $"Clicked {++_clicks} time{(_clicks == 1 ? "" : "s")}"),
                    status.Cell(1, 1).CenterVertical()));
    }
}
#else
public partial class MainForm : Form
{
    private int _clicks;

    public MainForm()
    {
        InitializeComponent();
    }

    private void clickButton_Click(object sender, EventArgs e)
    {
        _clicks++;
        statusLabel.Text = $"Clicked {_clicks} time{(_clicks == 1 ? "" : "s")}";
    }
}
#endif
