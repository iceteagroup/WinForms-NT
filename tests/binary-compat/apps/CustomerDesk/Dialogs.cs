using System.Reflection;
using CustomerDesk.Properties;

namespace CustomerDesk;

/// <summary>A modal "About" box built in code: picture, labels, a link and an accept button.</summary>
public sealed class AboutForm : Form
{
    public AboutForm()
    {
        Name = "AboutForm";
        Text = "About CustomerDesk";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(380, 190);
        Icon = Resources.AppIcon;

        var picture = new PictureBox { Image = Resources.Logo, SizeMode = PictureBoxSizeMode.Zoom, Bounds = new Rectangle(16, 16, 72, 72) };
        var title = new Label { Name = "titleLabel", Text = Application.ProductName, Font = new Font(Font.FontFamily, 14f, FontStyle.Bold), AutoSize = true, Location = new Point(104, 14) };
        Assembly assembly = typeof(AboutForm).Assembly;
        var version = new Label
        {
            Name = "versionLabel",
            Text = $"Version {assembly.GetName().Version}\n{assembly.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company}\n"
                + $"Windows Forms: {typeof(Form).Assembly.GetName().Name} {typeof(Form).Assembly.GetName().Version}\n"
                + $"Drawing: {typeof(Bitmap).Assembly.GetName().Name}",
            AutoSize = true,
            Location = new Point(106, 48),
        };
        var ok = new Button { Name = "okButton", Text = "OK", DialogResult = DialogResult.OK, Bounds = new Rectangle(284, 150, 80, 27) };
        Controls.AddRange(new Control[] { picture, title, version, ok });
        AcceptButton = ok;
        CancelButton = ok;
    }
}

/// <summary>The settings in a PropertyGrid (type converters and editors of Size, Color and Font).</summary>
public sealed class PreferencesForm : Form
{
    public PreferencesForm()
    {
        Name = "PreferencesForm";
        Text = "Preferences";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(420, 380);
        MinimizeBox = false;

        var grid = new PropertyGrid { Name = "settingsGrid", Dock = DockStyle.Fill, SelectedObject = Settings.Default, ToolbarVisible = false };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 40, Padding = new Padding(6) };
        var cancel = new Button { Name = "cancelButton", Text = "Cancel", DialogResult = DialogResult.Cancel };
        var ok = new Button { Name = "okButton", Text = "OK", DialogResult = DialogResult.OK };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        Controls.Add(grid);
        Controls.Add(buttons);
        AcceptButton = ok;
        CancelButton = cancel;
    }
}
