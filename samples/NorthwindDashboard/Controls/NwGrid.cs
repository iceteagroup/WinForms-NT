// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms;

namespace NorthwindDashboard.Controls
{
	/// <summary>
	///  The grid look of the Northwind mixin ("table-header-cell", "table-cell", table-row colors): white surface,
	///  muted 11 px semibold headers, 10 px cell padding, light row lines and an indigo-tinted selection.
	/// </summary>
	public static class NwGrid
	{
		/// <summary>Styles every DataGridView of a control tree.</summary>
		public static void ApplyAll(Control root)
		{
			if (root is DataGridView grid)
				Apply(grid);

			foreach (Control child in root.Controls)
				ApplyAll(child);
		}

		public static void Apply(DataGridView grid)
		{
			grid.EnableHeadersVisualStyles = false;
			ApplyColors(grid);
			grid.BorderStyle = BorderStyle.None;
			grid.Font = Nw.Body;
			grid.AllowUserToAddRows = false;
			grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;

			DataGridViewCellStyle header = grid.ColumnHeadersDefaultCellStyle;
			header.Font = Nw.GridHeader;
			header.Padding = new Padding(10, 0, 10, 0);

			DataGridViewCellStyle cell = grid.DefaultCellStyle;
			cell.Font = Nw.Body;
			cell.Padding = new Padding(10, 0, 10, 0);

			foreach (DataGridViewColumn column in grid.Columns)
				column.HeaderText = column.HeaderText?.ToUpperInvariant();
		}

		/// <summary>The colors of the shell palette (applied again after a theme switch, Nw.PaletteChanged).</summary>
		public static void ApplyColors(DataGridView grid)
		{
			grid.BackgroundColor = Nw.Surface;
			grid.GridColor = Nw.RowLine;

			DataGridViewCellStyle header = grid.ColumnHeadersDefaultCellStyle;
			header.ForeColor = Nw.Muted;
			header.BackColor = Nw.Surface;
			header.SelectionBackColor = Nw.Surface;
			header.SelectionForeColor = Nw.Muted;

			DataGridViewCellStyle cell = grid.DefaultCellStyle;
			cell.ForeColor = Nw.Text;
			cell.BackColor = Nw.Surface;
			cell.SelectionBackColor = Nw.Get("RowSelected");
			cell.SelectionForeColor = Nw.Text;
		}

		/// <summary>Scrolls a row into view (the Wisej DataGridView.ScrollRowIntoView).</summary>
		public static void ScrollRowIntoView(this DataGridView grid, int rowIndex)
		{
			if (rowIndex < 0 || rowIndex >= grid.RowCount)
				return;

			int first = grid.FirstDisplayedScrollingRowIndex;
			int displayed = grid.DisplayedRowCount(false);
			if (first < 0 || rowIndex < first || rowIndex >= first + displayed)
				grid.FirstDisplayedScrollingRowIndex = rowIndex;
		}
	}
}
