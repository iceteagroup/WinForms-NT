// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  Used by the <see cref="DataRepeater"/> control to display data at run time: the item template
///  (<see cref="DataRepeater.ItemTemplate"/>) and its clones, one per displayed record.
/// </summary>
/// <remarks>
///  The item header (a strip the user clicks to select the item) and the line that separates the items are drawn
///  around the client area: child controls are placed in the area beside the header.
/// </remarks>
[ToolboxItem(false)]
[DesignTimeVisible(false)]
[Docking(DockingBehavior.Never)]
[Description("The item template of a DataRepeater, and the items cloned from it.")]
public class DataRepeaterItem : Panel
{
    private int _itemIndex = -1;
    private bool _rightToLeftLayout;
    private Color _selectionBack;
    private Color _selectionFore;
    private List<DataRepeater.DataRepeaterBindingBase> _dataRepeaterBindings;
    private List<Action> _cleanups;
    private bool _hooked;

    /// <summary>
    ///  Initializes a new instance of the <see cref="DataRepeaterItem"/> object.
    /// </summary>
    public DataRepeaterItem()
    {
        base.TabStop = true;
        SetStyle(ControlStyles.Selectable, true);
    }

    /// <summary>
    ///  Initializes the item template of <paramref name="repeater"/>.
    /// </summary>
    internal DataRepeaterItem(DataRepeater repeater) : this()
    {
        TemplateParent = repeater;
    }

    #region Hidden members

    /// <summary>This event is not relevant for this class.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler DockChanged
    {
        add { }
        remove { }
    }

    /// <summary>This event is not relevant for this class.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler LocationChanged
    {
        add => base.LocationChanged += value;
        remove => base.LocationChanged -= value;
    }

    /// <summary>This property is not relevant for this class.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override string Text
    {
        get => base.Text;
        set => base.Text = value;
    }

    /// <summary>This property is not relevant for this class: the border of the items is <see cref="DataRepeater.ItemBorderStyle"/>.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new BorderStyle BorderStyle
    {
        get => BorderStyle.None;
        set { }
    }

    /// <summary>The <see cref="DataRepeater"/> shows and hides its items.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new bool Visible
    {
        get => base.Visible;
        set => base.Visible = value;
    }

    /// <summary>The <see cref="DataRepeater"/> sets the tab stop of its items.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new bool TabStop
    {
        get => base.TabStop;
        set => base.TabStop = value;
    }

    /// <summary>The <see cref="DataRepeater"/> orders its items.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new int TabIndex
    {
        get => base.TabIndex;
        set => base.TabIndex = value;
    }

    /// <summary>The <see cref="DataRepeater"/> names its items ("item" followed by the index).</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new string Name
    {
        get => base.Name;
        set => base.Name = value;
    }

    /// <summary>The <see cref="DataRepeater"/> places its items.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new Point Location
    {
        get => base.Location;
        set => base.Location = value;
    }

    /// <summary>This property is not relevant for this class.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override DockStyle Dock
    {
        get => base.Dock;
        set { }
    }

    /// <summary>This property is not relevant for this class.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override AnchorStyles Anchor
    {
        get => base.Anchor;
        set { }
    }

    /// <summary>The items follow the <see cref="Control.RightToLeft"/> of their <see cref="DataRepeater"/>.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override RightToLeft RightToLeft
    {
        get => base.RightToLeft;
        set { }
    }

    /// <summary>The items follow the <see cref="DataRepeater.RightToLeftLayout"/> of their <see cref="DataRepeater"/>.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public virtual bool RightToLeftLayout
    {
        get => _rightToLeftLayout;
        set
        {
            if (_rightToLeftLayout != value)
            {
                _rightToLeftLayout = value;
                UpdateFrame();
            }
        }
    }

    #endregion

    /// <summary>The <see cref="DataRepeater"/> this item is displayed in, or null (the template while the application runs).</summary>
    private DataRepeater ParentDataRepeater => Parent as DataRepeater;

    /// <summary>The <see cref="DataRepeater"/> this item is the template of (also set while an item is cloned), or null.</summary>
    internal DataRepeater TemplateParent { get; set; }

    /// <summary>The <see cref="DataRepeater"/> that gives this item its header and border.</summary>
    internal DataRepeater Owner => ParentDataRepeater ?? TemplateParent;

    /// <summary>Whether this is the item template of its <see cref="DataRepeater"/>.</summary>
    internal bool IsTemplate => TemplateParent is { } repeater && repeater.ItemTemplate == this;

    /// <summary>
    ///  Returns a value that determines whether the data for a <see cref="DataRepeaterItem"/> in a
    ///  <see cref="DataRepeater"/> control has been changed by the user.
    /// </summary>
    /// <returns>true if the data has been changed; otherwise, false.</returns>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Modified { get; internal set; }

    /// <summary>
    ///  Returns a value that determines whether a <see cref="DataRepeaterItem"/> is the currently selected item in a
    ///  <see cref="DataRepeater"/> control.
    /// </summary>
    /// <returns>true if the <see cref="DataRepeaterItem"/> is the currently selected item; otherwise, false.</returns>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsCurrent => _itemIndex > -1 && ParentDataRepeater?.CurrentItemIndex == _itemIndex;

    /// <summary>
    ///  Returns the index of a <see cref="DataRepeaterItem"/> in a <see cref="DataRepeater"/> control.
    /// </summary>
    /// <returns>The index of the record the item displays, or -1 (the template, an item that displays no record).</returns>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int ItemIndex
    {
        get => _itemIndex;
        internal set
        {
            _itemIndex = value;
            base.Name = value > -1 ? "item" + value : "item";
        }
    }

    /// <summary>The row of the data source this item displays (a data-bound repeater), or null.</summary>
    internal object Record { get; set; }

    /// <summary>
    ///  What is undone when the item is disposed: the values the extender providers of the form (ToolTip,
    ///  ErrorProvider...) hold for the controls of the item.
    /// </summary>
    internal List<Action> Cleanups => _cleanups ??= [];

    /// <summary>The bindings of the controls of this item (see <see cref="DataRepeater.DataRepeaterBindingBase"/>).</summary>
    internal List<DataRepeater.DataRepeaterBindingBase> DataRepeaterBindings => _dataRepeaterBindings ??= [];

    #region Header and border

    /// <summary>The header and the line that separates the items: the area around the client area.</summary>
    internal override Padding NTBorderPadding
    {
        get
        {
            DataRepeater repeater = Owner;
            if (repeater is null)
            {
                return Padding.Empty;
            }

            Padding padding = Padding.Empty;
            bool horizontal = repeater.IsHorizontal;
            int header = repeater.ItemHeaderVisible ? repeater.ItemHeaderSize : 0;
            int line = DataRepeater.ItemBorderWidth(repeater.ItemBorderStyle);

            if (horizontal)
            {
                padding.Top = header;
                padding.Right = line;
            }
            else
            {
                if (HeaderOnRight(repeater))
                {
                    padding.Right = header;
                }
                else
                {
                    padding.Left = header;
                }

                padding.Bottom = line;
            }

            return padding;
        }
    }

    private bool HeaderOnRight(DataRepeater repeater) => !repeater.IsHorizontal && repeater.RightToLeft == RightToLeft.Yes;

    /// <summary>The header, in the coordinates of the item (0,0 = top-left of the bounds); empty when it is hidden.</summary>
    internal Rectangle HeaderRectangle
    {
        get
        {
            DataRepeater repeater = Owner;
            if (repeater is null || !repeater.ItemHeaderVisible || repeater.ItemHeaderSize <= 0)
            {
                return Rectangle.Empty;
            }

            int size = repeater.ItemHeaderSize;
            int line = DataRepeater.ItemBorderWidth(repeater.ItemBorderStyle);
            if (repeater.IsHorizontal)
            {
                return new Rectangle(0, 0, Math.Max(0, Width - line), Math.Min(size, Height));
            }

            int height = Math.Max(0, Height - line);
            return HeaderOnRight(repeater)
                ? new Rectangle(Math.Max(0, Width - size), 0, Math.Min(size, Width), height)
                : new Rectangle(0, 0, Math.Min(size, Width), height);
        }
    }

    internal override void NTPaintBorder(Graphics g)
    {
        DataRepeater repeater = Owner;
        if (repeater is null)
        {
            return;
        }

        bool current = IsCurrent;
        Rectangle header = HeaderRectangle;
        if (!header.IsEmpty)
        {
            using (SolidBrush back = new(current ? DataRepeater.HeaderSelectedBackColor : DataRepeater.HeaderBackColor))
            {
                g.FillRectangle(back, header);
            }

            Color glyph = current ? DataRepeater.HeaderSelectedForeColor : DataRepeater.HeaderForeColor;
            ArrowDirection direction = repeater.IsHorizontal ? ArrowDirection.Down : HeaderOnRight(repeater) ? ArrowDirection.Left : ArrowDirection.Right;
            Rectangle glyphBounds = repeater.IsHorizontal
                ? new Rectangle(header.X + (header.Width - header.Height) / 2, header.Y, header.Height, header.Height)
                : new Rectangle(header.X, header.Y + (header.Height - header.Width) / 2, header.Width, header.Width);
            glyphBounds.Intersect(header);
            if (glyphBounds.Width >= 7 && glyphBounds.Height >= 7)
            {
                NTClassic.DrawArrow(g, glyphBounds, direction, glyph);
            }

            // The item itself has the focus (not one of its controls): the keyboard moves between the items.
            if (Focused && ShowFocusCues && header.Width > 6 && header.Height > 6)
            {
                ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(header, -2, -2), glyph, Color.Transparent);
            }
        }

        int line = DataRepeater.ItemBorderWidth(repeater.ItemBorderStyle);
        if (line > 0)
        {
            Rectangle separator = repeater.IsHorizontal
                ? new Rectangle(Width - line, 0, line, Height)
                : new Rectangle(0, Height - line, Width, line);
            using SolidBrush dark = new(DataRepeater.ItemBorderColor);
            if (line == 1)
            {
                g.FillRectangle(dark, separator);
            }
            else
            {
                // Fixed3D: an etched line.
                using SolidBrush light = new(NTTheme.Get(KnownColor.ControlLightLight));
                if (repeater.IsHorizontal)
                {
                    g.FillRectangle(dark, separator.X, separator.Y, 1, separator.Height);
                    g.FillRectangle(light, separator.X + 1, separator.Y, 1, separator.Height);
                }
                else
                {
                    g.FillRectangle(dark, separator.X, separator.Y, separator.Width, 1);
                    g.FillRectangle(light, separator.X, separator.Y + 1, separator.Width, 1);
                }
            }
        }
    }

    /// <summary>The header, border or orientation changed: the client area and the frame are computed again.</summary>
    internal void UpdateFrame()
    {
        NTUpdateNonClient();
        NTInvalidateNonClient();
    }

    internal override void NTOnNonClientMouseDown(Point windowLocation, MouseButtons button, int clicks)
    {
        // The header and the separator are around the scroll bars of the panel (which the base class handles).
        Padding frame = NTBorderPadding;
        Rectangle inner = new(frame.Left, frame.Top, Width - frame.Horizontal, Height - frame.Vertical);
        if (button == MouseButtons.Left && !inner.Contains(windowLocation))
        {
            SelectFromUser(focusItem: true);
            return;
        }

        base.NTOnNonClientMouseDown(windowLocation, button, clicks);
    }

    // A click on the header or on the background of the item: the item becomes the current one. A click on the header
    // gives the focus to the item itself (the keyboard then moves between the items); a click on the background does
    // when the focus is not already on one of the controls of the item.
    private void SelectFromUser(bool focusItem)
    {
        if (_itemIndex < 0 || ParentDataRepeater is not { } repeater)
        {
            return;
        }

        if (CanFocus && (focusItem ? !Focused : !ContainsFocus))
        {
            Focus();
            if (!ContainsFocus)
            {
                // The control that has the focus did not let it go (its value is not valid): nothing changes.
                return;
            }
        }

        repeater.SelectItemFromUser(this);
    }

    /// <summary>
    ///  A click on a control of the item makes the item current, also when the control does not take the focus (a
    ///  label, a picture): the controls of the item, and those added to them later, are watched.
    /// </summary>
    internal void HookDescendants()
    {
        if (_hooked)
        {
            return;
        }

        _hooked = true;
        foreach (Control child in Controls)
        {
            HookDescendant(child);
        }
    }

    private void HookDescendant(Control control)
    {
        control.MouseDown += Descendant_MouseDown;
        control.ControlAdded += Descendant_ControlAdded;
        foreach (Control child in control.Controls)
        {
            HookDescendant(child);
        }
    }

    private void Descendant_ControlAdded(object sender, ControlEventArgs e)
    {
        if (e.Control is { } control)
        {
            control.MouseDown -= Descendant_MouseDown;
            control.ControlAdded -= Descendant_ControlAdded;
            HookDescendant(control);
        }
    }

    private void Descendant_MouseDown(object sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || sender is not Control control || !Contains(control) || ParentDataRepeater is not { } repeater)
        {
            return;
        }

        if (ContainsFocus)
        {
            repeater.SelectItemFromUser(this);
        }
        else if (!control.CanSelect)
        {
            // A control that takes the focus brings it to the item itself (or was refused it).
            SelectFromUser(focusItem: false);
        }
    }

    /// <inheritdoc/>
    protected override void OnControlAdded(ControlEventArgs e)
    {
        base.OnControlAdded(e);
        if (_hooked)
        {
            Descendant_ControlAdded(this, e);
        }
    }

    /// <summary>The colors of the current item (<see cref="DataRepeater.ItemSelectedBackColor"/>); empty for the others.</summary>
    internal void SetSelectionColors(Color back, Color fore)
    {
        bool backChanged = _selectionBack != back;
        bool foreChanged = _selectionFore != fore;
        _selectionBack = back;
        _selectionFore = fore;

        if (backChanged)
        {
            OnBackColorChanged(EventArgs.Empty);
        }

        if (foreChanged)
        {
            OnForeColorChanged(EventArgs.Empty);
        }
    }

    /// <summary>The colors of the template, when they change after the item was cloned.</summary>
    internal void SetTemplateColors(Color back, Color fore)
    {
        base.BackColor = back;
        base.ForeColor = fore;
    }

    /// <inheritdoc/>
    public override Color BackColor
    {
        get => _selectionBack.IsEmpty ? base.BackColor : _selectionBack;
        set => base.BackColor = value;
    }

    /// <inheritdoc/>
    public override Color ForeColor
    {
        get => _selectionFore.IsEmpty ? base.ForeColor : _selectionFore;
        set => base.ForeColor = value;
    }

    #endregion

    #region Methods

    /// <inheritdoc/>
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            SelectFromUser(focusItem: false);
        }

        base.OnMouseDown(e);
    }

    /// <inheritdoc/>
    protected internal override void OnEnter(EventArgs e)
    {
        if (_itemIndex > -1 && ParentDataRepeater is { } repeater)
        {
            repeater.SelectItemFromUser(this);
        }

        base.OnEnter(e);
    }

    /// <inheritdoc/>
    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        NTInvalidateNonClient();
    }

    /// <inheritdoc/>
    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        NTInvalidateNonClient();
    }

    /// <inheritdoc/>
    protected override void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified)
    {
        // The size of the template is the size of the items: the designer resizes the template, and writes its size.
        if ((specified & BoundsSpecified.Size) != 0 && TemplateParent is { UpdatingItems: false } repeater && repeater.ItemTemplate == this)
        {
            Size size = new((specified & BoundsSpecified.Width) != 0 ? width : Width, (specified & BoundsSpecified.Height) != 0 ? height : Height);
            if (size != Size)
            {
                repeater.OnTemplateSizeSet(size);
            }

            // The repeater sized the template itself (the display size, with its own width or height).
            x = (specified & BoundsSpecified.X) != 0 ? x : Left;
            y = (specified & BoundsSpecified.Y) != 0 ? y : Top;
            base.SetBoundsCore(x, y, Width, Height, specified & BoundsSpecified.Location);
            return;
        }

        base.SetBoundsCore(x, y, width, height, specified);
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing && _dataRepeaterBindings is { } bindings)
        {
            _dataRepeaterBindings = null;
            foreach (DataRepeater.DataRepeaterBindingBase binding in bindings)
            {
                binding.Dispose();
            }
        }

        if (disposing && _cleanups is { } cleanups)
        {
            _cleanups = null;
            foreach (Action cleanup in cleanups)
            {
                try
                {
                    cleanup();
                }
                catch (Exception ex) when (!ex.IsCriticalException())
                {
                }
            }
        }

        Record = null;

        base.Dispose(disposing);
    }

    #endregion
}
