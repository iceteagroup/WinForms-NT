// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Drawing;
using System.Windows.Forms;

namespace RelayCrm.Controls
{
	/// <summary>
	///  Factories for the controls the views and dialogs share, with the look of the Wisej app: labels with a style key
	///  (<see cref="Styles"/>), toolbars (the Wisej ToolBar of the pages is a <see cref="ToolStrip"/> here, its button
	///  icons in the Tag), the grids of the lists, empty states and the read-only fields of the details tabs. Every
	///  control gets a name, which is how an agent (MCP) finds it.
	/// </summary>
	public static class Ui
	{
		public static Label Label(string name, string text, string look = "text", DockStyle dock = DockStyle.None)
		{
			Label label = new() { Name = name, Text = text, AutoSize = dock == DockStyle.None, Dock = dock, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft };
			label.Look = look;
			return label;
		}

		public static LinkLabel Link(string name, string text, EventHandler click)
		{
			LinkLabel link = new() { Name = name, Text = text, AutoSize = true, BackColor = Color.Transparent };
			link.Look = "link";
			link.LinkClicked += (s, e) => click(s, e);
			return link;
		}

		public static RcButton Button(string name, string text, string icon = null, string key = "secondary", EventHandler click = null)
		{
			RcButton button = new() { Name = name, Text = text, ImageSource = icon, AppearanceKey = key, Height = 36, TextAlign = ContentAlignment.MiddleCenter };
			using (Graphics g = button.CreateGraphics())
				button.Width = Math.Max(icon is null ? 88 : 0, TextRenderer.MeasureText(g, text ?? "", key == "primary" ? Rc.BodyStrong : Rc.Body).Width + (icon is null ? 28 : 52));
			if (click is not null)
				button.Click += click;
			return button;
		}

		/// <summary>Sizes a button of <see cref="Button(string, string, string, string, EventHandler)"/> to its text again.</summary>
		public static void FitButton(RcButton button)
		{
			using Graphics g = button.CreateGraphics();
			button.Width = Math.Max(88, TextRenderer.MeasureText(g, button.Text ?? "", button.AppearanceKey == "primary" ? Rc.BodyStrong : Rc.Body).Width + (button.ImageSource is null ? 28 : 52));
		}

		/// <summary>A page toolbar (relay-toolbar): docked at the top, the icons of the buttons in their Tag.</summary>
		public static ToolStrip ToolBar(string name, params ToolStripItem[] items)
		{
			ToolStrip strip = new() { Name = name, Dock = DockStyle.Top, AutoSize = false, Height = 44, CanOverflow = true, RenderMode = ToolStripRenderMode.System, ImageScalingSize = new Size(16, 16) };
			strip.Items.AddRange(items);
			strip.Look = "toolbar";
			return strip;
		}

		public static ToolStripButton ToolButton(string name, string text, string icon, EventHandler click = null)
		{
			ToolStripButton button = new(text) { Name = name, Tag = icon, DisplayStyle = icon is null ? ToolStripItemDisplayStyle.Text : ToolStripItemDisplayStyle.ImageAndText, Margin = new Padding(0, 1, 2, 2) };
			if (click is not null)
				button.Click += click;
			return button;
		}

		/// <summary>A toolbar toggle button (Wisej ToolBarButton with Style = ToggleButton): <see cref="ToolStripButton.Checked"/> is Pushed.</summary>
		public static ToolStripButton ToggleButton(string name, string text, string icon, EventHandler click = null)
		{
			ToolStripButton button = ToolButton(name, text, icon, click);
			button.CheckOnClick = false;
			return button;
		}

		public static ToolStripDropDownButton DropDownButton(string name, string text, string icon)
			=> new(text) { Name = name, Tag = icon, DisplayStyle = ToolStripItemDisplayStyle.ImageAndText, Margin = new Padding(0, 1, 2, 2) };

		public static ToolStripSeparator Separator() => new();

		public static ToolStripLabel ToolLabel(string name, string text, bool right = false)
			=> new(text) { Name = name, Alignment = right ? ToolStripItemAlignment.Right : ToolStripItemAlignment.Left, ForeColor = Rc.Muted };

		/// <summary>A control hosted in a toolbar (Wisej ToolBarControl).</summary>
		public static ToolStripControlHost Host(Control control, int width)
		{
			control.Width = width;
			return new ToolStripControlHost(control) { Name = control.Name + "Host", AutoSize = false, Width = width, Margin = new Padding(2, 4, 6, 4) };
		}

		/// <summary>A read-only list grid (relay-grid): full-row selection, one row at a time, the columns given by the view.</summary>
		public static DataGridView Grid(string name, params DataGridViewColumn[] columns)
		{
			DataGridView grid = new()
			{
				Name = name,
				Dock = DockStyle.Fill,
				AutoGenerateColumns = false,
				ReadOnly = true,
				MultiSelect = false,
				SelectionMode = DataGridViewSelectionMode.FullRowSelect,
				AllowUserToDeleteRows = false,
				AllowUserToOrderColumns = true,
			};
			grid.Columns.AddRange(columns);
			grid.Look = "grid";
			return grid;
		}

		public static DataGridViewTextBoxColumn Column(string name, string header, string property, int width = 120, string format = null, bool fill = false, bool right = false)
		{
			DataGridViewTextBoxColumn column = new() { Name = name, HeaderText = header, DataPropertyName = property, Width = width, SortMode = DataGridViewColumnSortMode.Automatic };
			if (fill)
			{
				column.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
				column.MinimumWidth = width;
			}

			if (format is not null)
				column.DefaultCellStyle.Format = format;
			if (right)
				column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
			return column;
		}

		public static T Column<T>(T column, string name, string header, string property, int width = 120, bool fill = false) where T : DataGridViewColumn
		{
			column.Name = name;
			column.HeaderText = header;
			column.DataPropertyName = property;
			column.Width = width;
			column.SortMode = DataGridViewColumnSortMode.Automatic;
			if (fill)
			{
				column.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
				column.MinimumWidth = width;
			}

			return column;
		}

		/// <summary>An empty state (Wisej EmptyState) laid over a list: hidden until the list is empty.</summary>
		public static EmptyState Empty(string name, string icon, string title, string description = null)
		{
			EmptyState empty = new()
			{
				Name = name,
				Icon = Glyphs.Uri(icon, 40, Rc.Subtle),
				Title = title,
				Description = description ?? "",
				Dock = DockStyle.Fill,
				Visible = false,
				Compact = true,
			};
			return empty;
		}

		/// <summary>A read-only value of a details tab (the read-only TextBoxes of the Wisej app's Overview tabs).</summary>
		public static TextBox Field(string name)
		{
			TextBox box = new() { Name = name, ReadOnly = true, BorderStyle = BorderStyle.FixedSingle, Dock = DockStyle.Fill, TabStop = true };
			box.Look = "input";
			return box;
		}

		/// <summary>A two-column details form (caption above value), as the Overview tabs of the contact and company pages.</summary>
		public static TableLayoutPanel FieldGrid(string name, int columns, params (string Caption, Control Field)[] fields)
		{
			int rows = (fields.Length + columns - 1) / columns;
			TableLayoutPanel table = new() { Name = name, Dock = DockStyle.Top, ColumnCount = columns, RowCount = rows * 2, AutoSize = true, Padding = new Padding(16, 8, 16, 8), BackColor = Color.Transparent };
			for (int c = 0; c < columns; c++)
				table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / columns));
			for (int r = 0; r < rows; r++)
			{
				table.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
				table.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
			}

			for (int i = 0; i < fields.Length; i++)
			{
				int column = i % columns, row = i / columns * 2;
				Label caption = Label("labelCap" + fields[i].Field.Name, fields[i].Caption, "caption", DockStyle.Fill);
				caption.TextAlign = ContentAlignment.BottomLeft;
				caption.Margin = new Padding(0, 0, 16, 2);
				fields[i].Field.Margin = new Padding(0, 0, 16, 8);
				table.Controls.Add(caption, column, row);
				table.Controls.Add(fields[i].Field, column, row + 1);
			}

			return table;
		}

		/// <summary>A panel with the page color and padding (relay-page), the container of a view's cards.</summary>
		public static Panel Page(string name)
		{
			Panel panel = new() { Name = name, Dock = DockStyle.Fill, Padding = new Padding(20, 12, 20, 20) };
			panel.Look = "page";
			return panel;
		}

		/// <summary>
		///  The list pages of the Wisej app are a white card (relay-card) with a 16 px margin on the grey page: the view
		///  gets the page look and the margin, the card holds the controls, docked in the order given (the first one at
		///  the top of the z-order, Fill controls first).
		/// </summary>
		public static Card ListCard(Control view, params Control[] controls)
		{
			view.Look = "page";
			view.Padding = new Padding(16);
			Card card = new() { Name = "card", Dock = DockStyle.Fill, Padding = new Padding(4, 4, 4, 10) };
			card.Controls.AddRange(controls);
			view.Controls.Add(card);
			return card;
		}

		/// <summary>The filter bar of a list under its toolbar: search box, quick filters, the advanced filter text, Clear filters.</summary>
		public static Panel FilterBar(string name, params Control[] controls)
		{
			Panel panel = new() { Name = name, Dock = DockStyle.Top, Height = 56, Padding = new Padding(12, 10, 12, 10), BackColor = Color.Transparent };
			panel.Controls.AddRange(controls);
			return panel;
		}

		/// <summary>A context menu (Wisej ContextMenu): the icons of the items in their Tag, "-" items are separators.</summary>
		public static ContextMenuStrip Menu(string name, params ToolStripItem[] items)
		{
			ContextMenuStrip menu = new() { Name = name, ShowImageMargin = true };
			menu.Items.AddRange(items);
			menu.Look = "menu";
			return menu;
		}

		public static ToolStripMenuItem MenuItem(string name, string text, EventHandler click, string icon = null, bool bold = false)
		{
			ToolStripMenuItem item = new(text) { Name = name, Tag = icon };
			if (bold)
				item.Font = Rc.BodyStrong;
			if (click is not null)
				item.Click += click;
			return item;
		}

		/// <summary>Gives the form the look of the dialogs of the Wisej app (white, the body font).</summary>
		public static void Dialog(Form form, string text, Size clientSize)
		{
			form.Text = text;
			form.ClientSize = clientSize;
			form.FormBorderStyle = FormBorderStyle.FixedDialog;
			form.MaximizeBox = form.MinimizeBox = false;
			form.ShowInTaskbar = false;
			form.StartPosition = FormStartPosition.CenterParent;
			form.Font = Rc.Body;
			form.Look = "surface";
		}

		/// <summary>The button bar at the bottom of a dialog: the buttons right-aligned, the primary one last.</summary>
		public static FlowLayoutPanel ButtonBar(string name, params Control[] buttons)
		{
			FlowLayoutPanel bar = new() { Name = name, Dock = DockStyle.Bottom, Height = 60, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(16, 12, 16, 12), BackColor = Color.Transparent };
			for (int i = buttons.Length - 1; i >= 0; i--)
			{
				buttons[i].Margin = new Padding(8, 0, 0, 0);
				bar.Controls.Add(buttons[i]);
			}

			return bar;
		}
	}
}
