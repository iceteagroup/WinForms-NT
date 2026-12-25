// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// Represents a read-only column of row command buttons; the actions after <see cref="Overflow"/> are in a "…" menu.
/// </summary>
/// <example>
/// <code>
/// var actions = new DataGridViewActionsColumn();
/// actions.Actions.Add(new CardAction { Name = "view", Text = "View", Icon = "Images/eye.png" });
/// actions.ActionClick += (s, e) => Open(e.DataBoundItem, e.Action.Name);
/// </code>
/// </example>
/// <remarks>
/// An action can run a command instead of, or after, <see cref="ActionClick"/>: <see cref="CardAction.Command"/>, or
/// <see cref="CardAction.CommandMember"/> for a command of the row. <see cref="CardAction.EnabledMember"/> and
/// <see cref="CardAction.VisibleMember"/> disable and hide the action in some rows.
/// </remarks>
[ToolboxItem(true), DesignTimeVisible(false)]
public class DataGridViewActionsColumn : DataGridViewColumn, IGridVisualColumn
{
    private const int ButtonHeight = 28, Gap = 5, IconSize = 14;

    private string moreActionsText;
    private int overflow = 3;
    private bool showOnHover;
    private bool iconOnly = true;
    private ContextMenuStrip menu;

    /// <summary>Initializes a new actions column.</summary>
    public DataGridViewActionsColumn() : base(new DataGridViewActionsCell())
    {
        ReadOnly = true;
        NTCommands = new DataGridViewColumnCommands(this);
        Actions.Changed += SettingsChanged;
    }

    /// <summary>Occurs when an action button or overflow menu item is clicked (or Enter/Space: the first enabled action).</summary>
    [Category("Action"), Description("Occurs when an action is clicked.")]
    public event EventHandler<DataGridViewVisualCellEventArgs> ActionClick;

    /// <summary>Raises <see cref="ActionClick"/>.</summary>
    protected virtual void OnActionClick(DataGridViewVisualCellEventArgs e) => ActionClick?.Invoke(this, e);

    /// <summary>Gets or sets the template used to create new cells.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override DataGridViewCell CellTemplate
    {
        get => base.CellTemplate;
        set
        {
            if (value is not DataGridViewActionsCell)
                throw new InvalidCastException("A DataGridViewActionsCell template is required.");

            base.CellTemplate = value;
        }
    }

    /// <summary>Gets or sets how many actions are buttons; the others are in the "…" menu (0: all are buttons).</summary>
    [DefaultValue(3), Category("Appearance"), Description("How many actions are shown as buttons.")]
    public int Overflow
    {
        get => overflow;
        set
        {
            if (value < 0)
                throw new ArgumentOutOfRangeException(nameof(value));

            if (overflow == value)
                return;

            overflow = value;
            GridVisualData.Changed(this);
        }
    }

    /// <summary>Gets or sets whether the buttons appear only on the row under the mouse or the current row.</summary>
    [DefaultValue(false), Category("Appearance"), Description("Whether the buttons appear only on hover.")]
    public bool ShowOnHover
    {
        get => showOnHover;
        set
        {
            if (showOnHover == value)
                return;

            showOnHover = value;
            GridVisualData.Changed(this);
        }
    }

    /// <summary>Gets or sets whether actions with an icon show only the icon.</summary>
    [DefaultValue(true), Category("Appearance"), Description("Whether actions with an icon show only the icon.")]
    public bool IconOnly
    {
        get => iconOnly;
        set
        {
            if (iconOnly == value)
                return;

            iconOnly = value;
            GridVisualData.Changed(this);
        }
    }

    /// <summary>Gets the actions.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    public CardActionCollection Actions { get; } = new CardActionCollection();

    /// <summary>Gets or sets the tooltip/accessible text of the overflow button.</summary>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Text of the overflow button.")]
    public string MoreActionsText
    {
        get => moreActionsText;
        set
        {
            if (moreActionsText == value)
                return;

            moreActionsText = value;
            GridVisualData.Changed(this);
        }
    }

    /// <inheritdoc/>
    public override object Clone()
    {
        var clone = (DataGridViewActionsColumn)base.Clone();
        clone.Overflow = Overflow;
        clone.ShowOnHover = ShowOnHover;
        clone.IconOnly = IconOnly;
        foreach (var item in Actions)
            clone.Actions.Add(new CardAction { Name = item.Name, Text = item.Text, Icon = item.Icon, Enabled = item.Enabled, Primary = item.Primary, Commands = item.Commands?.Clone() });

        clone.MoreActionsText = MoreActionsText;
        return clone;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Actions.Changed -= SettingsChanged;
            menu?.Dispose();
            menu = null;
        }

        base.Dispose(disposing);
    }

    private void SettingsChanged(object sender, EventArgs e) => NTCommands.OnSettingsChanged();

    /// <summary>The actions of a row: without those its <see cref="CardAction.VisibleMember"/> hides.</summary>
    internal List<CardAction> RowActions(int rowIndex) => [.. Actions.Where(a => NTCommands.IsVisible(a.Commands, rowIndex))];

    /// <summary>Whether the user can run an action of a row.</summary>
    internal bool IsActionEnabled(CardAction action, int rowIndex) => action.Enabled && NTCommands.IsEnabled(action.Commands, rowIndex);

    // The event, then the command of the action.
    private void Click(DataGridViewVisualCell cell, int rowIndex, CardAction action)
    {
        Action execute = NTCommands.Prepare(action.Commands, rowIndex);
        OnActionClick(new DataGridViewVisualCellEventArgs(cell, rowIndex, action));
        execute?.Invoke();
    }

    // The buttons of a cell: (role, action or null for the overflow button, bounds).
    private List<(string Role, CardAction Action, Rectangle Bounds)> Layout(GridVisualContext c)
    {
        List<(string, CardAction, Rectangle)> result = [];
        List<CardAction> actions = RowActions(c.RowIndex);
        List<CardAction> visible = Overflow > 0 ? actions.Take(Overflow).ToList() : actions;
        bool more = visible.Count < actions.Count;
        Font font = c.Font;
        int x = c.Bounds.X;
        int y = c.Bounds.Y + (c.Bounds.Height - ButtonHeight) / 2;
        foreach (CardAction action in visible)
        {
            bool hasIcon = VisualPaint.ResolveImage(action.Icon) is not null;
            int width = IconOnly && hasIcon ? ButtonHeight
                : 12 + (hasIcon ? IconSize + 4 : 0) + GridVisualPaint.Measure(action.Text, font).Width;
            result.Add((action.Key, action, GridVisualPaint.Mirror(c, new Rectangle(x, y, width, ButtonHeight))));
            x += width + Gap;
        }

        if (more)
            result.Add(("overflow", null, GridVisualPaint.Mirror(c, new Rectangle(x, y, ButtonHeight, ButtonHeight))));

        return result;
    }

    private bool IsShown(GridVisualContext c)
    {
        if (!ShowOnHover || c.Cell.DataGridView is not DataGridView grid)
            return true;

        return DataGridViewVisualCell.HotRow(grid) == c.RowIndex || grid.CurrentCellAddress.Y == c.RowIndex;
    }

    void IGridVisualColumn.Paint(GridVisualContext c)
    {
        if (!IsShown(c))
            return;

        Graphics g = c.Graphics;
        Color primary = GridVisualPaint.Primary;
        foreach ((string role, CardAction action, Rectangle bounds) in Layout(c))
        {
            bool enabled = c.Enabled && (action is null || IsActionEnabled(action, c.RowIndex));
            bool isPrimary = action?.Primary == true;
            Color back = isPrimary ? primary : GridVisualPaint.ActionBack;
            Color fore = isPrimary ? Color.White : primary;
            if (!enabled)
            {
                back = VisualPaint.Alpha(back, 0.45);
                fore = VisualPaint.Alpha(fore, 0.45);
            }

            VisualPaint.FillRound(g, back, bounds, 5);
            VisualPaint.StrokeRound(g, isPrimary ? back : VisualPaint.Alpha(GridVisualPaint.Border, enabled ? 1 : 0.45), new RectangleF(bounds.X + 0.5f, bounds.Y + 0.5f, bounds.Width - 1, bounds.Height - 1), 4.5f);

            if (action is null)
            {
                GridVisualPaint.Text(g, "…", c.Font, bounds, fore, false, center: true);
                continue;
            }

            Image icon = VisualPaint.ResolveImage(action.Icon);
            bool showText = !IconOnly || icon is null;
            int content = (icon is not null ? IconSize : 0) + (showText ? (icon is not null ? 4 : 0) + GridVisualPaint.Measure(action.Text, c.Font).Width : 0);
            int x = bounds.X + (bounds.Width - content) / 2;
            if (icon is not null)
            {
                VisualPaint.DrawImage(g, icon, new RectangleF(x, bounds.Y + (bounds.Height - IconSize) / 2f, IconSize, IconSize));
                x += IconSize + 4;
            }

            if (showText)
                GridVisualPaint.Text(g, action.Text, c.Font, new Rectangle(x, bounds.Y, bounds.Right - x, bounds.Height), fore, false);
        }
    }

    string IGridVisualColumn.HitTest(GridVisualContext c, Point point)
    {
        if (!IsShown(c))
            return null;

        foreach ((string role, CardAction action, Rectangle bounds) in Layout(c))
        {
            if (bounds.Contains(point))
                return action is null || IsActionEnabled(action, c.RowIndex) ? role : null;
        }

        return null;
    }

    bool IGridVisualColumn.Activate(DataGridViewVisualCell cell, int rowIndex, string role)
    {
        List<CardAction> actions = RowActions(rowIndex);
        if (role == "overflow")
        {
            if (Overflow > 0 && actions.Count > Overflow)
            {
                ShowOverflow(cell, rowIndex);
                return true;
            }

            return false;
        }

        CardAction command = role == "default" ? actions.FirstOrDefault(a => IsActionEnabled(a, rowIndex)) : actions.FirstOrDefault(a => a.Key == role);
        if (command is not null && IsActionEnabled(command, rowIndex))
        {
            Click(cell, rowIndex, command);
            return true;
        }

        return false;
    }

    private void ShowOverflow(DataGridViewVisualCell cell, int rowIndex)
    {
        menu?.Dispose();
        DataGridView grid = cell.DataGridView;
        ContextMenuStrip popup = menu = new ContextMenuStrip();
        object item = GridVisualData.Item(cell, rowIndex);
        foreach (CardAction action in RowActions(rowIndex).Skip(Overflow == 0 ? int.MaxValue : Overflow))
        {
            ToolStripMenuItem entry = new(action.Text) { Enabled = IsActionEnabled(action, rowIndex), Image = VisualPaint.ResolveImage(action.Icon) };
            entry.Click += (s, e) =>
            {
                // The row may have moved since the menu opened: find it again by its bound item.
                int row = rowIndex;
                if (item is not null)
                {
                    for (int i = 0; i < grid.RowCount; i++)
                    {
                        if (ReferenceEquals(GridVisualData.Item(cell, i), item))
                        {
                            row = i;
                            break;
                        }
                    }
                }

                if (DataGridView == grid && grid.Enabled && row < grid.RowCount && Actions.Contains(action) && IsActionEnabled(action, row))
                    Click(cell, row, action);
            };
            popup.Items.Add(entry);
        }

        if (popup.Items.Count > 0)
            popup.Show(grid, grid.PointToClient(Control.MousePosition));
    }
}

/// <summary>The cell of a <see cref="DataGridViewActionsColumn"/>.</summary>
public class DataGridViewActionsCell : DataGridViewVisualCell
{
}
