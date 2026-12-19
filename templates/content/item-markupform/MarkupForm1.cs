using System.Drawing;
using System.Windows.Forms;
using System.Windows.Forms.Markup;
using static System.Windows.Forms.Markup.GridSize;

namespace Company.Namespace;

/// <summary>
///  A form written in fluent markup. Build() runs again after a code change under hot reload (dotnet watch).
/// </summary>
public class MarkupForm1 : Form, IMarkupView
{
    public MarkupForm1()
    {
        this.Text("MarkupForm1")
            .ClientSize(new Size(640, 400))
            .StartPosition(FormStartPosition.CenterParent)
            .Padding(16);
        Build();
    }

    public void Build()
    {
        this.Children(
            new TableLayoutPanel()
                .DockFill()
                .Columns(Auto, Star)
                .Rows(Auto, Auto, Star)
                .Children(
                    new Label().Text("Name").AutoSize(true).CenterVertical().Cell(0, 0),
                    new TextBox().Name("nameBox").FillHorizontal().Cell(0, 1),
                    new Button().Text("OK").AutoSize(true).Cell(1, 1).OnClick(_ => Close())));
    }
}
