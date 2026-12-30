// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace AnimatedDialog;

/// <summary>The window behind the dialog.</summary>
public sealed class MainForm : Form
{
    public MainForm()
    {
        Text = "Animated dialog";
        Font = new("Inter", 10f);
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new(760, 520);

        Label hint = new()
        {
            Text = $"The password is \"{SignInDialog.RightPassword}\". Try a wrong one first.",
            Bounds = new(0, 262, 760, 24),
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            TextAlign = ContentAlignment.MiddleCenter,
        };
        Button open = new() { Text = "Sign in…", Bounds = new(315, 212, 130, 34), Anchor = AnchorStyles.None };
        Controls.AddRange([open, hint]);

        open.Click += (_, _) =>
        {
            // Not ShowDialog: a modal dialog closes at once, without its closing animation.
            open.Enabled = false;
            SignInDialog dialog = new() { StartPosition = FormStartPosition.CenterParent };
            dialog.FormClosed += (_, _) => open.Enabled = true;
            dialog.Show(this);
        };
    }
}
