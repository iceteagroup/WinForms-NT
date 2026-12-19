using System;
using System.Drawing;
using System.Windows.Forms;

namespace NTHello;

/// <summary>
///  One form with a label that shows the first argument of the application, and a Main that returns 0 whatever
///  happened: a failed script step must still make the exit code 3.
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var form = new Form { Name = "helloForm", Text = "NT Hello", ClientSize = new Size(320, 120) };
        form.Controls.Add(new Label { Name = "helloLabel", Text = "Hello from WinForms-NT", Location = new Point(12, 12), AutoSize = true });
        form.Controls.Add(new Label { Name = "argsLabel", Text = args.Length > 0 ? args[0] : "(no arguments)", Location = new Point(12, 40), AutoSize = true });
        form.Controls.Add(new Button { Name = "okButton", Text = "OK", Location = new Point(12, 72) });
        Application.Run(form);
        return 0;
    }
}
