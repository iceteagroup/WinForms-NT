// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace RelayCrm.Controls
{
	/// <summary>
	///  The NavigationBar of the Wisej NavigationBar extension (Wisej.Web.Ext.NavigationBar), which WinForms-NT does not
	///  have: the logo and the title of the application at the top (a click is <see cref="TitleClick"/>), then one item
	///  per page with its icon, its text and an optional badge (<see cref="RcButton.InfoText"/>, the overdue tasks),
	///  the selected item in the accent color (<see cref="SelectedItem"/>, <see cref="SelectedItemChanged"/>). The
	///  items are <see cref="RcButton"/> controls named after their page ("navDashboard"...), so an agent finds and
	///  clicks them by name.
	/// </summary>
	public class NavigationBar : Panel
	{
		private const int TitleHeight = 64;
		private readonly List<RcButton> items = new List<RcButton>();
		private readonly Label title;
		private RcButton selected;

		public NavigationBar()
		{
			SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
			Width = 220;
			Padding = new Padding(10, TitleHeight + 8, 10, 10);
			this.title = new Label
			{
				Name = "labelBrand",
				AutoSize = false,
				Bounds = new Rectangle(56, 12, 150, 40),
				TextAlign = ContentAlignment.MiddleLeft,
				Cursor = Cursors.Hand,
				BackColor = Color.Transparent,
				AccessibleRole = AccessibleRole.Link,
			};
			this.title.Click += (s, e) => TitleClick?.Invoke(this, EventArgs.Empty);
			Controls.Add(this.title);
			ApplyColors();
		}

		/// <summary>Occurs when the logo or the title is clicked.</summary>
		public event EventHandler TitleClick;

		/// <summary>Occurs when another item is selected.</summary>
		public event EventHandler SelectedItemChanged;

		/// <summary>The items, top to bottom.</summary>
		public IReadOnlyList<RcButton> Items => this.items;

		/// <summary>The title next to the logo ("Relay CRM").</summary>
		public override string Text
		{
			get => base.Text;
			set
			{
				base.Text = value;
				if (this.title is not null)
					this.title.Text = value;
			}
		}

		/// <summary>The selected item, or null.</summary>
		[Browsable(false)]
		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public RcButton SelectedItem
		{
			get => this.selected;
			set
			{
				if (this.selected == value)
					return;

				this.selected = value;
				foreach (RcButton item in this.items)
					item.AppearanceKey = item == value ? "nav-active" : "nav";

				SelectedItemChanged?.Invoke(this, EventArgs.Empty);
			}
		}

		/// <summary>Adds an item: its text, its icon (a Bootstrap icon name), its name and its tag (the page).</summary>
		public RcButton AddItem(string name, string text, string icon, object tag)
		{
			RcButton item = new()
			{
				Name = name,
				Text = text,
				ImageSource = icon,
				IconSize = 18,
				Tag = tag,
				AppearanceKey = "nav",
				TextAlign = ContentAlignment.MiddleLeft,
				Height = 42,
				Width = Width - Padding.Horizontal,
				Location = new Point(Padding.Left, Padding.Top + this.items.Count * 46),
				Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
				TabStop = true,
			};
			item.Click += (s, e) => SelectedItem = (RcButton)s;
			this.items.Add(item);
			Controls.Add(item);
			return item;
		}

		/// <summary>The colors of the theme again (after a theme change).</summary>
		public void ApplyColors()
		{
			BackColor = Rc.Surface;
			this.title.Font = Rc.Brand;
			this.title.ForeColor = Rc.Text;
			Invalidate(true);
		}

		protected override void OnPaintBackground(PaintEventArgs e)
		{
			base.OnPaintBackground(e);
			Graphics g = e.Graphics;
			using (Pen pen = new(Rc.Border))
				g.DrawLine(pen, Width - 1, 0, Width - 1, Height);

			// The logo of the Wisej app (Assets/Icons/relay-logo.svg): a rounded indigo square with an "R".
			Rectangle logo = new(16, 17, 30, 30);
			Rc.FillRound(g, logo, 8, Color.FromArgb(0x4F, 0x46, 0xE5), Color.Empty);
			TextRenderer.DrawText(g, "R", Rc.Font(15, 700), logo, Color.White,
				TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
		}

		protected override void OnMouseClick(MouseEventArgs e)
		{
			base.OnMouseClick(e);
			if (e.Y < TitleHeight)
				TitleClick?.Invoke(this, EventArgs.Empty);
		}

		/// <summary>
		///  The icon rail of a narrow window (Northwind's Tablet profile): 64 pixels wide, the items without their
		///  text (a tooltip names them, a dot shows a badge), no title.
		/// </summary>
		[DefaultValue(false)]
		public bool Compact
		{
			get => this.compact;
			set
			{
				if (this.compact == value)
					return;

				this.compact = value;
				Width = value ? 64 : 220;
				this.title.Visible = !value;
				foreach (RcButton item in this.items)
				{
					item.Display = value ? ButtonDisplay.Icon : ButtonDisplay.Both;
					item.ToolTipText = value ? item.Text : null;
				}
			}
		}

		private bool compact;

		/// <summary>The item with a tag, or null.</summary>
		public RcButton Find(object tag) => this.items.FirstOrDefault(i => Equals(i.Tag, tag));
	}
}
