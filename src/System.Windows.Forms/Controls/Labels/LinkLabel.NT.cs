// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Input;

namespace System.Windows.Forms;

// What the window procedure of LinkLabel did with WM_SETCURSOR, and the differences of painting into the surface
// of the top-level window (the Graphics has the translation and the clip of the control).
public partial class LinkLabel
{
    private static readonly Matrix NTIdentity = new();

    private CommandListener? _commands;

    /// <summary>
    ///  Gets or sets the command that a click on a link runs, after <see cref="LinkClicked"/>. Its parameter is
    ///  <see cref="CommandParameter"/>, or the <see cref="Link.LinkData"/> of the link when that is
    ///  <see langword="null"/>. The links for which <see cref="ICommand.CanExecute(object?)"/> returns
    ///  <see langword="false"/> are disabled.
    /// </summary>
    [Bindable(true)]
    [Browsable(false)]
    [DefaultValue(null)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRCategory(nameof(SR.CatData))]
    [SRDescription(nameof(SR.CommandComponentCommandDescr))]
    public ICommand? Command
    {
        get => field;
        set
        {
            if (ReferenceEquals(field, value))
            {
                return;
            }

            _commands?.Release();
            field = value;
            if (value is not null)
            {
                (_commands ??= new CommandListener(Invalidate)).Listen(value);
            }

            Invalidate();
        }
    }

    /// <summary>
    ///  Gets or sets the parameter of <see cref="Command"/>; <see langword="null"/> passes the
    ///  <see cref="Link.LinkData"/> of the clicked link.
    /// </summary>
    [Bindable(true)]
    [DefaultValue(null)]
    [SRCategory(nameof(SR.CatData))]
    [SRDescription(nameof(SR.CommandComponentCommandParameterDescr))]
    [TypeConverter(typeof(StringConverter))]
    public object? CommandParameter
    {
        get => field;
        set
        {
            if (!Equals(field, value))
            {
                field = value;
                Invalidate();
            }
        }
    }

    /// <summary>Whether the user can click a link: it is enabled, and so is the command for it.</summary>
    private bool NTIsLinkEnabled(Link link)
        => link.Enabled && (Command is not { } command || command.CanExecute(CommandParameter ?? link.LinkData));

    private void NTExecuteCommand(LinkLabelLinkClickedEventArgs e)
    {
        // LinkClicked is raised for every mouse button; a command runs as that of a button does.
        if (e.Link is { Enabled: true } link && e.Button == MouseButtons.Left)
        {
            CommandListener.Execute(Command, CommandParameter ?? link.LinkData);
        }
    }

    /// <summary>The clip of the paint (the window): link clips are set inside it.</summary>
    private Region? _ntPaintClip;

    /// <summary>
    ///  <c>Graphics.Clip = region</c> on Windows: the window clip of the device context still applies. WinForms-NT
    ///  paints into the surface of the top-level window, so the clip of the paint is kept.
    /// </summary>
    private void NTSetClip(Graphics g, Region region)
    {
        if (_ntPaintClip is { } paintClip)
        {
            g.Clip = paintClip;
            g.IntersectClip(region);
        }
        else
        {
            g.Clip = region;
        }
    }

    /// <summary>WM_SETCURSOR: the hand cursor over a link (<see cref="OverrideCursor"/>).</summary>
    internal override Cursor NTCurrentCursor => OverrideCursor ?? Cursor;

    /// <summary>Shows the current cursor at once when the mouse is over the label or the label has the capture.</summary>
    private void NTApplyCursor()
    {
        if (NTTopLevel is { } window && (Capture || ClientRectangle.Contains(PointToClient(MousePosition))))
        {
            window.SetCursor(Application.UseWaitCursor || UseWaitCursor ? Cursors.WaitCursor : NTCurrentCursor);
        }
    }
}
