// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  Represents the container for multiple-document interface (MDI) child forms.
///  This class cannot be inherited.
/// </summary>
/// <remarks>
///  <para>
///   Don't create an <see cref="MdiClient"/> control. A form creates and uses the <see cref="MdiClient"/> when you set
///   the <see cref="Form.IsMdiContainer"/> property to <see langword="true"/>.
///  </para>
/// </remarks>
[ToolboxItem(false)]
[DesignTimeVisible(false)]
public sealed partial class MdiClient : Control
{
    // Kept in add order, not ZOrder. Need to return the correct array of items.
    private readonly List<Form> _children = [];

    /// <summary>
    ///  Creates a new MdiClient.
    /// </summary>
    public MdiClient() : base()
    {
        SetStyle(ControlStyles.Selectable, false);
        BackColor = SystemColors.AppWorkspace;
        Dock = DockStyle.Fill;
    }

    /// <summary>
    ///  Gets or sets the background image displayed in the <see cref="MdiClient" /> control.
    /// </summary>
    /// <value>The image to display in the background of the control.</value>
    [Localizable(true)]
    public override Image? BackgroundImage
    {
        get
        {
            Image? result = base.BackgroundImage;
            if (result is null && ParentInternal is not null)
            {
                result = ParentInternal.BackgroundImage;
            }

            return result;
        }
        set => base.BackgroundImage = value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override ImageLayout BackgroundImageLayout
    {
        get
        {
            Image? backgroundImage = BackgroundImage;
            if (backgroundImage is not null && ParentInternal is not null)
            {
                ImageLayout imageLayout = base.BackgroundImageLayout;
                if (imageLayout != ParentInternal.BackgroundImageLayout)
                {
                    // if the Layout is set on the parent use that.
                    return ParentInternal.BackgroundImageLayout;
                }
            }

            return base.BackgroundImageLayout;
        }
        set => base.BackgroundImageLayout = value;
    }

    /// <summary>
    ///  The list of MDI children contained. This list will be sorted by the order in which the children were
    ///  added to the form, not the current ZOrder.
    /// </summary>
    public Form[] MdiChildren
    {
        get
        {
            return [.. _children];
        }
    }

    protected override Control.ControlCollection CreateControlsInstance()
    {
        return new ControlCollection(this);
    }

    /// <summary>
    ///  Arranges the multiple-document interface (MDI) child forms within the MDI parent form.
    /// </summary>
    /// <param name="value">One of the enumeration values that defines the layout of MDI child forms.</param>
    /// <remarks>
    ///  <para>
    ///   WinForms-NT: does nothing while the MDI children are shown as tabs (<see cref="Form.MdiDisplayMode"/>).
    ///  </para>
    /// </remarks>
    public void LayoutMdi(MdiLayout value)
    {
        if (_ntTabs)
        {
            return;
        }

        Form[] children = [.. _children.Where(c => c.Visible)];
        Rectangle area = ClientRectangle;
        if (children.Length == 0 || area.IsEmpty)
        {
            return;
        }

        switch (value)
        {
            case MdiLayout.Cascade:
                {
                    // Each child is offset by the caption height, as Windows cascades.
                    int step = SystemInformation.CaptionHeight + SystemInformation.FrameBorderSize.Height;
                    Size size = new(area.Width * 3 / 4, area.Height * 3 / 4);
                    for (int i = 0; i < children.Length; i++)
                    {
                        Form child = children[children.Length - 1 - i];
                        child.WindowState = FormWindowState.Normal;
                        int offset = i * step % Math.Max(step, area.Height - size.Height);
                        child.SetBounds(offset, offset, size.Width, size.Height);
                        child.BringToFront();
                    }

                    break;
                }

            case MdiLayout.TileHorizontal:
            case MdiLayout.TileVertical:
                {
                    bool vertical = value == MdiLayout.TileVertical;
                    for (int i = 0; i < children.Length; i++)
                    {
                        Form child = children[i];
                        child.WindowState = FormWindowState.Normal;
                        if (vertical)
                        {
                            int w = area.Width / children.Length;
                            child.SetBounds(i * w, 0, i == children.Length - 1 ? area.Width - i * w : w, area.Height);
                        }
                        else
                        {
                            int h = area.Height / children.Length;
                            child.SetBounds(0, i * h, area.Width, i == children.Length - 1 ? area.Height - i * h : h);
                        }
                    }

                    break;
                }

            case MdiLayout.ArrangeIcons:
                // The minimized children, also those the user moved, in the slots from the bottom left (wrapping upward).
                NTArrangeMinimized(all: true);
                break;
        }
    }

    /// <summary>The sunken client edge of the MDI client window (WS_EX_CLIENTEDGE).</summary>
    /// <summary>
    ///  As upstream: the MDI client of a mirrored form is mirrored (WS_EX_LAYOUTRTL), so the MDI children are placed
    ///  from its right edge.
    /// </summary>
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            if (RightToLeft == RightToLeft.Yes && ParentInternal is not null && ParentInternal.IsMirrored)
            {
                cp.ExStyle |= WS_EX_LAYOUTRTL | WS_EX_NOINHERITLAYOUT;
                cp.ExStyle &= ~(WS_EX_RTLREADING | WS_EX_RIGHT | WS_EX_LEFTSCROLLBAR);
            }

            return cp;
        }
    }

    internal override Padding NTNonClientPadding => NTBorders.GetPadding(BorderStyle.Fixed3D);

    internal override void NTPaintNonClient(Graphics g) => NTBorders.Paint(g, new Rectangle(Point.Empty, Size), BorderStyle.Fixed3D);

    /// <summary>
    ///  Scales the entire control and any child controls.
    /// </summary>
    /// <param name="dx">The scaling factor for the x-axis</param>
    /// <param name="dy">The scaling factor for the y-axis.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    protected override void ScaleCore(float dx, float dy)
    {
        // Don't scale child forms.

        SuspendLayout();
        try
        {
            Rectangle bounds = Bounds;
            int sx = (int)Math.Round(bounds.X * dx);
            int sy = (int)Math.Round(bounds.Y * dy);
            int sw = (int)Math.Round((bounds.X + bounds.Width) * dx - sx);
            int sh = (int)Math.Round((bounds.Y + bounds.Height) * dy - sy);
            SetBounds(sx, sy, sw, sh, BoundsSpecified.All);
        }
        finally
        {
            ResumeLayout();
        }
    }

    /// <summary>
    ///  Scales this form's location, size, padding, and margin. The <see cref="MdiClient" /> overrides
    ///  <see cref="ScaleControl(SizeF,BoundsSpecified)" /> to enforce a minimum and maximum size.
    /// </summary>
    /// <param name="factor">The factor by which the height and width of the control will be scaled.</param>
    /// <param name="specified">The bounds of the control to use when defining its size and position.</param>
    protected override void ScaleControl(SizeF factor, BoundsSpecified specified)
    {
        // never scale X and Y of an MDI client form
        specified &= ~BoundsSpecified.Location;
        base.ScaleControl(factor, specified);
    }

    internal override bool ShouldSerializeBackColor() => BackColor != SystemColors.AppWorkspace;

    private static bool ShouldSerializeLocation() => false;

    internal override bool ShouldSerializeSize() => false;

}
