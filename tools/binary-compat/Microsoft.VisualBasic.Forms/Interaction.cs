using System;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.VisualBasic.CompilerServices;

namespace Microsoft.VisualBasic;

/// <summary>
///  MsgBox, InputBox and Shell of Visual Basic. Microsoft.VisualBasic.Core (the .NET runtime) implements
///  Interaction.MsgBox and Interaction.InputBox by looking up this type by name in Microsoft.VisualBasic.Forms and
///  invoking its methods by reflection: the names and the parameters are that contract.
/// </summary>
internal static class _Interaction
{
    private static IWin32Window? Owner() => HostServices.VBHost?.GetParentWindow() ?? Form.ActiveForm;

    private static string Title(object? title)
    {
        if (title is not null)
        {
            return Convert.ToString(title, System.Globalization.CultureInfo.CurrentCulture) ?? "";
        }

        return HostServices.VBHost?.GetWindowTitle() ?? Assembly.GetEntryAssembly()?.GetName().Name ?? "";
    }

    public static MsgBoxResult MsgBox(object Prompt, MsgBoxStyle Buttons, object Title)
    {
        string text = Convert.ToString(Prompt, System.Globalization.CultureInfo.CurrentCulture) ?? "";
        int style = (int)Buttons;

        // MsgBoxStyle has the values of the MessageBox flags of Windows: buttons, icon, default button.
        var buttons = (MessageBoxButtons)(style & 0xF);
        var icon = (MessageBoxIcon)(style & 0xF0);
        var defaultButton = (MessageBoxDefaultButton)(style & 0xF00);
        MessageBoxOptions options = 0;
        if ((style & (int)MsgBoxStyle.MsgBoxRight) != 0)
        {
            options |= MessageBoxOptions.RightAlign;
        }

        if ((style & (int)MsgBoxStyle.MsgBoxRtlReading) != 0)
        {
            options |= MessageBoxOptions.RtlReading;
        }

        if (!Enum.IsDefined(buttons) || !Enum.IsDefined(icon) || !Enum.IsDefined(defaultButton))
        {
            throw new ArgumentException("The MsgBoxStyle value is not valid.", nameof(Buttons));
        }

        return (MsgBoxResult)MessageBox.Show(Owner(), text, _Interaction.Title(Title), buttons, icon, defaultButton, options);
    }

    public static string InputBox(string Prompt, string Title, string DefaultResponse, int XPos, int YPos)
    {
        using var dialog = new Form
        {
            Text = _Interaction.Title(string.IsNullOrEmpty(Title) ? null : Title),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            ClientSize = new Size(370, 130),
            StartPosition = XPos < 0 || YPos < 0 ? FormStartPosition.CenterScreen : FormStartPosition.Manual,
            Name = "VBInputBox",
        };
        if (XPos >= 0 && YPos >= 0)
        {
            dialog.Location = new Point(XPos, YPos);
        }

        var label = new Label { Text = Prompt, Bounds = new Rectangle(12, 10, 260, 70), Name = "Label" };
        var ok = new Button { Text = "OK", Bounds = new Rectangle(283, 10, 75, 25), DialogResult = DialogResult.OK, Name = "OKButton" };
        var cancel = new Button { Text = "Cancel", Bounds = new Rectangle(283, 41, 75, 25), DialogResult = DialogResult.Cancel, Name = "MyCancelButton" };
        var box = new TextBox { Text = DefaultResponse ?? "", Bounds = new Rectangle(12, 94, 346, 23), Name = "TextBox" };
        dialog.Controls.AddRange([box, label, ok, cancel]);
        dialog.AcceptButton = ok;
        dialog.CancelButton = cancel;
        return dialog.ShowDialog(Owner()) == DialogResult.OK ? box.Text : "";
    }

    public static int Shell(string PathName, AppWinStyle Style, bool Wait, int Timeout)
    {
        ArgumentNullException.ThrowIfNull(PathName);
        string command = PathName.Trim();
        string arguments = "";
        if (command.StartsWith('"'))
        {
            int end = command.IndexOf('"', 1);
            if (end > 0)
            {
                arguments = command[(end + 1)..].Trim();
                command = command[1..end];
            }
        }
        else
        {
            int space = command.IndexOf(' ');
            if (space > 0)
            {
                arguments = command[(space + 1)..].Trim();
                command = command[..space];
            }
        }

        using Process process = Process.Start(new ProcessStartInfo(command, arguments)
        {
            UseShellExecute = false,
            WindowStyle = Style switch
            {
                AppWinStyle.Hide => ProcessWindowStyle.Hidden,
                AppWinStyle.MinimizedFocus or AppWinStyle.MinimizedNoFocus => ProcessWindowStyle.Minimized,
                AppWinStyle.MaximizedFocus => ProcessWindowStyle.Maximized,
                _ => ProcessWindowStyle.Normal,
            },
        }) ?? throw new System.IO.FileNotFoundException($"The file '{command}' could not be started.");
        int id = process.Id;
        if (Wait)
        {
            if (Timeout < 0 ? WaitForever(process) : process.WaitForExit(Timeout))
            {
                return 0;
            }
        }

        return id;
    }

    private static bool WaitForever(Process process)
    {
        process.WaitForExit();
        return true;
    }

    public static void AppActivateByProcessId(int ProcessId)
        => throw new PlatformNotSupportedException("AppActivate activates the window of another process: it needs Windows.");

    public static void AppActivateByTitle(string Title)
        => throw new PlatformNotSupportedException("AppActivate activates the window of another process: it needs Windows.");
}
