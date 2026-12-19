// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// Represents a read-only column that shows an avatar (image or initials) followed by a name and a second line.
/// </summary>
/// <example>
/// <code>
/// grid.Columns.Add(new DataGridViewAvatarColumn { DataPropertyName = "Customer", SubTextMember = "City" });
/// </code>
/// </example>
[ToolboxItem(true), DesignTimeVisible(false)]
public class DataGridViewAvatarColumn : DataGridViewColumn, IGridVisualColumn
{
    private string imageMember = "";
    private string textMember = "";
    private string subTextMember = "";
    private int size = 32;
    private AvatarShape shape = AvatarShape.Circle;
    private bool autoColor = true;

    /// <summary>Initializes a new avatar column.</summary>
    public DataGridViewAvatarColumn() : base(new DataGridViewAvatarCell())
    {
        ReadOnly = true;
    }

    /// <summary>Occurs when an avatar is clicked (or Enter/Space on the cell).</summary>
    [Category("Action"), Description("Occurs when an avatar is clicked.")]
    public event EventHandler<DataGridViewVisualCellEventArgs> AvatarClick;

    /// <summary>Raises <see cref="AvatarClick"/>.</summary>
    protected virtual void OnAvatarClick(DataGridViewVisualCellEventArgs e) => AvatarClick?.Invoke(this, e);

    /// <summary>Gets or sets the template used to create new cells.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override DataGridViewCell CellTemplate
    {
        get => base.CellTemplate;
        set
        {
            if (value is not DataGridViewAvatarCell)
                throw new InvalidCastException("A DataGridViewAvatarCell template is required.");

            base.CellTemplate = value;
        }
    }

    /// <summary>Gets or sets the property path of the bound item with the image (an Image, a file path or a data URI).</summary>
    [DefaultValue(""), Category("Data"), Description("Property path of the bound item with the avatar image.")]
    public string ImageMember
    {
        get => imageMember;
        set
        {
            value ??= "";
            if (imageMember == value)
                return;

            imageMember = value;
            GridVisualData.Changed(this);
        }
    }

    /// <summary>Gets or sets the property path of the name; empty uses the cell text.</summary>
    [DefaultValue(""), Category("Data"), Description("Property path of the name; empty uses the cell text.")]
    public string TextMember
    {
        get => textMember;
        set
        {
            value ??= "";
            if (textMember == value)
                return;

            textMember = value;
            GridVisualData.Changed(this);
        }
    }

    /// <summary>Gets or sets the property path of the second line.</summary>
    [DefaultValue(""), Category("Data"), Description("Property path of the second line.")]
    public string SubTextMember
    {
        get => subTextMember;
        set
        {
            value ??= "";
            if (subTextMember == value)
                return;

            subTextMember = value;
            GridVisualData.Changed(this);
        }
    }

    /// <summary>Gets or sets the avatar size in pixels (12 to 128).</summary>
    [DefaultValue(32), Category("Appearance"), Description("Avatar size in pixels (12 to 128).")]
    public int Size
    {
        get => size;
        set
        {
            if (value < 12 || value > 128)
                throw new ArgumentOutOfRangeException(nameof(value));

            if (size == value)
                return;

            size = value;
            GridVisualData.Changed(this);
        }
    }

    /// <summary>Gets or sets the avatar shape.</summary>
    [DefaultValue(AvatarShape.Circle), Category("Appearance"), Description("Avatar shape.")]
    public AvatarShape Shape
    {
        get => shape;
        set
        {
            GridVisualData.ValidateEnum(value);
            if (shape == value)
                return;

            shape = value;
            GridVisualData.Changed(this);
        }
    }

    /// <summary>Gets or sets whether initials avatars get a color derived from the name.</summary>
    [DefaultValue(true), Category("Appearance"), Description("Whether initials avatars get a color derived from the name.")]
    public bool AutoColor
    {
        get => autoColor;
        set
        {
            if (autoColor == value)
                return;

            autoColor = value;
            GridVisualData.Changed(this);
        }
    }

    /// <inheritdoc/>
    public override object Clone()
    {
        var clone = (DataGridViewAvatarColumn)base.Clone();
        clone.ImageMember = ImageMember;
        clone.TextMember = TextMember;
        clone.SubTextMember = SubTextMember;
        clone.Size = Size;
        clone.Shape = Shape;
        clone.AutoColor = AutoColor;
        return clone;
    }

    /// <summary>The initials and the color index (0-4) of a name, as the web renderer's portrait().</summary>
    internal static (string Initials, int Color) Portrait(string text)
    {
        text = (text ?? "").Trim();
        string[] parts = text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        int hash = 0;
        foreach (char ch in text)
            hash = unchecked((hash << 5) - hash + ch);

        string initials = parts.Length == 0 ? "?"
            : (First(parts[0]) + (parts.Length > 1 ? First(parts[^1]) : "")).ToUpper(Globalization.CultureInfo.CurrentCulture);
        return (initials, (int)((uint)hash % 5));

        static string First(string word) => char.IsSurrogatePair(word, 0) ? word[..2] : word[..1];
    }

    private Rectangle AvatarBounds(GridVisualContext c)
    {
        int s = Math.Min(Size, Math.Max(1, c.Bounds.Height));
        return GridVisualPaint.Mirror(c, new Rectangle(c.Bounds.X, c.Bounds.Y + (c.Bounds.Height - s) / 2, s, s));
    }

    private string NameOf(GridVisualContext c) => TextMember.Length == 0 ? c.Text : GridVisualData.Text(c.Member(TextMember));

    void IGridVisualColumn.Paint(GridVisualContext c)
    {
        Graphics g = c.Graphics;
        string name = NameOf(c);
        Rectangle face = AvatarBounds(c);
        (string initials, int color) = Portrait(name);
        (Color back, Color fore) = GridVisualPaint.Avatar(AutoColor ? color : 0);
        float radius = Shape switch { AvatarShape.Square => 0, AvatarShape.Rounded => 7, _ => face.Width / 2f };

        object source = c.Member(ImageMember);
        Image image = source as Image ?? VisualPaint.ResolveImage(source as string);
        if (image is not null)
        {
            GraphicsState state = g.Save();
            using (GraphicsPath clip = VisualPaint.RoundRect(face, radius))
                g.SetClip(clip, CombineMode.Intersect);

            VisualPaint.DrawImage(g, image, face, cover: true);
            g.Restore(state);
        }
        else
        {
            VisualPaint.FillRound(g, c.Enabled ? back : VisualPaint.Alpha(back, 0.5), face, radius);
            Font font = VisualPaint.Resize(c.Font, Math.Max(8, Math.Min(VisualPaint.Pixels(c.Font), face.Height * 0.42f)));
            GridVisualPaint.Text(g, initials, font, face, c.Enabled ? fore : VisualPaint.Alpha(fore, 0.5), false, center: true);
        }

        Rectangle text = c.RightToLeft
            ? Rectangle.FromLTRB(c.Bounds.X, c.Bounds.Y, face.X - 8, c.Bounds.Bottom)
            : Rectangle.FromLTRB(face.Right + 8, c.Bounds.Y, c.Bounds.Right, c.Bounds.Bottom);
        GridVisualPaint.Stack(c, text, name, GridVisualData.Text(c.Member(SubTextMember)), c.Font, GridVisualPaint.DetailFont, GridVisualPaint.Neutral);
    }

    string IGridVisualColumn.HitTest(GridVisualContext c, Point point) => AvatarBounds(c).Contains(point) ? "avatar" : null;

    bool IGridVisualColumn.Activate(DataGridViewVisualCell cell, int rowIndex, string role)
    {
        if (role is "avatar" or "default")
        {
            OnAvatarClick(new DataGridViewVisualCellEventArgs(cell, rowIndex));
            return true;
        }

        return false;
    }
}

/// <summary>The cell of a <see cref="DataGridViewAvatarColumn"/>.</summary>
public class DataGridViewAvatarCell : DataGridViewVisualCell
{
}
