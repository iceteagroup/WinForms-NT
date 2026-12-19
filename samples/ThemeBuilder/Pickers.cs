// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace ThemeBuilder;

/// <summary>Color swatches: the color over a checkerboard (translucent colors), with a thin border.</summary>
internal static class Swatches
{
    internal static void Paint(Graphics g, Rectangle bounds, Color color)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        if (color.A < 255)
        {
            using HatchBrush checker = new(HatchStyle.LargeCheckerBoard, Color.FromArgb(204, 204, 204), Color.White);
            g.FillRectangle(checker, bounds);
        }

        using (SolidBrush brush = new(color))
        {
            g.FillRectangle(brush, bounds);
        }

        using Pen border = new(Color.FromArgb(110, 128, 128, 128));
        g.DrawRectangle(border, bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1);
    }
}

/// <summary>A button showing a color; clicking it picks another one.</summary>
internal sealed class SwatchButton : Button
{
    private Color _color = Color.White;

    internal SwatchButton()
    {
        Size = new Size(44, 23);
        Margin = new Padding(0, 2, 6, 2);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color Color
    {
        get => _color;
        set
        {
            _color = value;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        base.OnPaint(pevent);
        Rectangle inner = Rectangle.Inflate(ClientRectangle, -5, -5);
        Swatches.Paint(pevent.Graphics, inner, _color);
    }
}

/// <summary>The dialogs of the editors.</summary>
internal static class Pickers
{
    private static int[]? s_customColors;

    internal static Color? PickColor(IWin32Window owner, Color color)
    {
        using ColorDialog dialog = new() { Color = Color.FromArgb(255, color), FullOpen = true, AnyColor = true };
        if (s_customColors is not null)
        {
            dialog.CustomColors = s_customColors;
        }

        if (dialog.ShowDialog(owner) != DialogResult.OK)
        {
            return null;
        }

        s_customColors = dialog.CustomColors;

        // The dialog has no alpha: keep the opacity of the color it replaces.
        return Color.FromArgb(color.A, dialog.Color);
    }

    /// <summary>Picks a font; the value is a theme font ("Family, 9pt[, style=Bold]").</summary>
    internal static string? PickFont(IWin32Window owner, string current)
    {
        Font font;
        try
        {
            font = string.IsNullOrWhiteSpace(current) ? new Font("Segoe UI", 9f) : (Font?)new FontConverter().ConvertFromInvariantString(current) ?? new Font("Segoe UI", 9f);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or FormatException)
        {
            font = new Font("Segoe UI", 9f);
        }

        using (font)
        {
            using FontDialog dialog = new() { Font = font, ShowEffects = false };
            return dialog.ShowDialog(owner) == DialogResult.OK ? new FontConverter().ConvertToInvariantString(dialog.Font) : null;
        }
    }

    /// <summary>A small dialog with one line of text (and suggestions), or <see langword="null"/> when cancelled.</summary>
    internal static string? EditText(IWin32Window owner, string title, string value, string[]? suggestions = null, string? prompt = null)
    {
        using Form form = new()
        {
            Text = title,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(420, 120),
            Padding = new Padding(12),
        };
        Label label = new() { Text = prompt ?? title, AutoSize = true, Location = new Point(12, 12) };
        ComboBox box = new() { Location = new Point(12, 36), Width = 396, Text = value, DropDownStyle = ComboBoxStyle.DropDown };
        if (suggestions is not null)
        {
            box.Items.AddRange(suggestions);
        }

        Button ok = new() { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(252, 80), Width = 75 };
        Button cancel = new() { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(333, 80), Width = 75 };
        form.Controls.AddRange([label, box, ok, cancel]);
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        return form.ShowDialog(owner) == DialogResult.OK ? box.Text : null;
    }
}
