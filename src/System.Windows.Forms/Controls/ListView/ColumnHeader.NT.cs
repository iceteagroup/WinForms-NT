// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;

namespace System.Windows.Forms;

public partial class ColumnHeader
{
    private SortOrder _sortGlyphDirection;

    /// <summary>
    ///  Gets or sets the sort glyph shown in the column header (HDF_SORTUP / HDF_SORTDOWN of the native header).
    ///  WinForms-NT extension: Windows Forms has no API for it; the name follows
    ///  <see cref="DataGridViewColumnHeaderCell.SortGlyphDirection"/>.
    /// </summary>
    [DefaultValue(SortOrder.None)]
    [SRCategory(nameof(SR.CatAppearance))]
    public SortOrder SortGlyphDirection
    {
        get => _sortGlyphDirection;
        set
        {
            SourceGenerated.EnumValidator.Validate(value);
            if (_sortGlyphDirection != value)
            {
                _sortGlyphDirection = value;
                ListView?.NTOnColumnsChanged();
            }
        }
    }
}
