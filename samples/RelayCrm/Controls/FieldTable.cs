// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms;

namespace RelayCrm.Controls
{
	/// <summary>
	///  The "caption: field" rows of the edit dialogs of the Wisej app (a Label at x = 12 and its input at a fixed x),
	///  as a two-column table: the captions in the muted text color on the left, the inputs on the right with the width
	///  of the Wisej designer (or the whole column), and an optional hint or warning line under an input.
	/// </summary>
	public class FieldTable : TableLayoutPanel
	{
		public FieldTable(string name, int captionWidth = 120)
		{
			Name = name;
			Dock = DockStyle.Fill;
			ColumnCount = 2;
			ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, captionWidth));
			ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
			Padding = new Padding(20, 16, 20, 0);
			BackColor = Color.Transparent;
		}

		/// <summary>Adds a row: the caption ("&amp;Name:"), the input with its width (0: the whole column) and height.</summary>
		public Label Add(string caption, Control input, int width = 0, int height = 40)
		{
			int row = RowCount;
			RowCount = row + 1;
			RowStyles.Add(new RowStyle(SizeType.Absolute, height));
			Label label = Ui.Label("label" + input.Name.Replace("textBox", "").Replace("comboBox", "").Replace("combo", "").Replace("numeric", "").Replace("dateTimePicker", ""), caption, "muted");
			label.AutoSize = false;
			label.Dock = DockStyle.Fill;
			label.UseMnemonic = true;
			label.TextAlign = height > 40 ? ContentAlignment.TopLeft : ContentAlignment.MiddleLeft;
			label.Padding = height > 40 ? new Padding(0, 9, 0, 0) : Padding.Empty;
			label.Margin = new Padding(0);
			Controls.Add(label, 0, row);
			Add(input, width, row, height);
			return label;
		}

		/// <summary>Adds a row without a caption (a hint, a warning, a check box).</summary>
		public void AddLine(Control control, int height = 24)
		{
			int row = RowCount;
			RowCount = row + 1;
			RowStyles.Add(new RowStyle(SizeType.Absolute, height));
			control.Margin = new Padding(0, 0, 0, 4);
			if (control is Label)
				control.Dock = DockStyle.Fill;
			Controls.Add(control, 1, row);
		}

		private void Add(Control input, int width, int row, int height)
		{
			input.Font = Rc.Body;
			if (width > 0)
			{
				input.Width = width;
				input.Anchor = height > 40 ? AnchorStyles.Left | AnchorStyles.Top : AnchorStyles.Left;
			}
			else
			{
				input.Anchor = height > 40 ? AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top | AnchorStyles.Bottom : AnchorStyles.Left | AnchorStyles.Right;
			}

			if (height > 40)
				input.Height = height - 8;
			input.Margin = new Padding(0, height > 40 ? 4 : 0, 0, height > 40 ? 4 : 0);
			Controls.Add(input, 1, row);
		}

		/// <summary>The height the rows take, with the padding (to size the dialog).</summary>
		public int RowsHeight
		{
			get
			{
				float h = Padding.Vertical;
				foreach (RowStyle style in RowStyles)
					h += style.Height;
				return (int)h;
			}
		}
	}
}
