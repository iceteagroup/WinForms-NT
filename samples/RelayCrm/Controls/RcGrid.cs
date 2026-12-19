// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms;

namespace RelayCrm.Controls
{
	/// <summary>
	///  The grid look of the Relay mixin ("table-header-cell", "table-cell", the table-row colors) and relay.css
	///  (relay-grid): white surface without a border, muted 12 px semibold headers with a line under them, 10 px cell
	///  padding, 44 px rows, light row lines and an indigo-tinted selection. As NwGrid of the Northwind sample.
	/// </summary>
	public static class RcGrid
	{
		public static void Apply(DataGridView grid)
		{
			grid.EnableHeadersVisualStyles = false;
			grid.BorderStyle = BorderStyle.None;
			grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
			grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
			grid.Font = Rc.Body;
			grid.AllowUserToAddRows = false;
			grid.AllowUserToResizeRows = false;
			grid.RowHeadersVisible = false;
			grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
			grid.ColumnHeadersHeight = 40;
			grid.RowTemplate.Height = 44;
			foreach (DataGridViewRow row in grid.Rows)
				row.Height = 44;

			grid.BackgroundColor = Rc.Surface;
			grid.GridColor = Rc.RowLine;

			DataGridViewCellStyle header = grid.ColumnHeadersDefaultCellStyle;
			header.Font = Rc.GridHeader;
			header.Padding = new Padding(10, 0, 10, 0);
			header.ForeColor = Rc.Muted;
			header.BackColor = Rc.Surface;
			header.SelectionBackColor = Rc.Surface;
			header.SelectionForeColor = Rc.Muted;
			header.WrapMode = DataGridViewTriState.False;

			DataGridViewCellStyle cell = grid.DefaultCellStyle;
			cell.Font = Rc.Body;
			cell.Padding = new Padding(10, 0, 10, 0);
			cell.ForeColor = Rc.Text;
			cell.BackColor = Rc.Surface;
			cell.SelectionBackColor = Rc.Get("RowSelected");
			cell.SelectionForeColor = Rc.Text;
			cell.FormatProvider = RelayCrm.Fmt.Culture;
		}
	}
}
