// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace NorthwindDashboard.Controls
{
	/// <summary>
	///  The Wisej panel used by the dashboard: a plain panel styled by its <see cref="AppearanceKey"/> ("nw-sidebar",
	///  "nw-topbar", "nw-content", "nw-view") or a card ("nw-card": rounded surface with a border) with an optional
	///  header (<see cref="ShowHeader"/>, <see cref="HeaderSize"/>, the title in <see cref="Control.Text"/>, an
	///  optional <see cref="Subtitle"/>) and header tools (<see cref="Tools"/>, <see cref="ToolClick"/>).
	/// </summary>
	public class CardPanel : Panel
	{
		private string _appearanceKey;
		private bool _showHeader;
		private int _headerSize = 46;
		private string _subtitle;
		private ComponentTool _hotTool;
		private ToolTip _toolTip;

		public CardPanel()
		{
			SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
				ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
			Tools = new ComponentToolCollection(this);
		}

		/// <summary>The style of the panel (the Wisej appearance of the mixin).</summary>
		[DefaultValue(null)]
		public string AppearanceKey
		{
			get => _appearanceKey;
			set
			{
				_appearanceKey = value;
				BackColor = value switch
				{
					"nw-card" or "nw-view" => Color.Transparent,
					"nw-content" => Nw.Page,
					"nw-sidebar" or "nw-topbar" => Nw.Surface,
					_ => BackColor
				};
				if (value == "nw-card")
					ForeColor = Nw.Text;

				Invalidate();
			}
		}

		/// <summary>Whether the header (title and tools) is shown.</summary>
		[DefaultValue(false)]
		public bool ShowHeader
		{
			get => _showHeader;
			set
			{
				_showHeader = value;
				PerformLayout();
				Invalidate();
			}
		}

		/// <summary>The height of the header.</summary>
		[DefaultValue(46)]
		public int HeaderSize
		{
			get => _headerSize;
			set
			{
				_headerSize = value;
				PerformLayout();
				Invalidate();
			}
		}

		/// <summary>A second line under the title (caption style); makes the header taller.</summary>
		[DefaultValue(null)]
		public string Subtitle
		{
			get => _subtitle;
			set
			{
				_subtitle = value;
				PerformLayout();
				Invalidate();
			}
		}

		/// <summary>The header tools.</summary>
		public ComponentToolCollection Tools { get; }

		/// <summary>Occurs when a header tool is clicked.</summary>
		public event ToolClickEventHandler ToolClick;

		/// <summary>The corner radius of a card.</summary>
		[DefaultValue(12)]
		public int Radius { get; set; } = 12;

		private bool IsCard => _appearanceKey == "nw-card";

		private int HeaderHeight => _showHeader ? _headerSize + (string.IsNullOrEmpty(_subtitle) ? 0 : 18) : 0;

		public override Rectangle DisplayRectangle
		{
			get
			{
				Rectangle r = base.DisplayRectangle;
				int header = HeaderHeight;
				r.Y += header;
				r.Height = Math.Max(0, r.Height - header);
				if (IsCard)
				{
					// Keep children inside the 1 px border.
					r.Inflate(-1, 0);
					r.Height = Math.Max(0, r.Height - 1);
				}

				return r;
			}
		}

		// Wisej places the children of a panel with a header below the header: a Location set by the designer is
		// relative to the area under the header. Docked children use DisplayRectangle; the others are moved down by
		// the header height when application code sets their location (not when the layout engine moves them).
		private bool _inLayout;
		private bool _adjusting;

		protected override void OnControlAdded(ControlEventArgs e)
		{
			base.OnControlAdded(e);
			e.Control.LocationChanged += Child_LocationChanged;
		}

		protected override void OnControlRemoved(ControlEventArgs e)
		{
			e.Control.LocationChanged -= Child_LocationChanged;
			base.OnControlRemoved(e);
		}

		protected override void OnLayout(LayoutEventArgs e)
		{
			_inLayout = true;
			try
			{
				base.OnLayout(e);
			}
			finally
			{
				_inLayout = false;
			}
		}

		private void Child_LocationChanged(object sender, EventArgs e)
		{
			if (_inLayout || _adjusting || !_showHeader || sender is not Control child || child.Dock != DockStyle.None)
				return;

			_adjusting = true;
			try
			{
				child.Top += HeaderHeight;
			}
			finally
			{
				_adjusting = false;
			}
		}

		protected override void OnTextChanged(EventArgs e)
		{
			base.OnTextChanged(e);
			if (_showHeader)
				Invalidate();
		}

		protected override void OnPaintBackground(PaintEventArgs e)
		{
			base.OnPaintBackground(e);
			Graphics g = e.Graphics;
			Rectangle bounds = ClientRectangle;
			switch (_appearanceKey)
			{
				case "nw-card":
					Nw.FillRound(g, bounds, Radius, BackColor.A == 0 ? Nw.Surface : BackColor, Nw.Border);
					break;

				case "nw-sidebar":
					using (Pen pen = new(Nw.Border))
						g.DrawLine(pen, bounds.Right - 1, 0, bounds.Right - 1, bounds.Bottom);
					break;

				case "nw-topbar":
					using (Pen pen = new(Nw.Border))
						g.DrawLine(pen, 0, bounds.Bottom - 1, bounds.Right, bounds.Bottom - 1);
					break;
			}
		}

		protected override void OnPaint(PaintEventArgs e)
		{
			base.OnPaint(e);
			if (!_showHeader)
				return;

			Graphics g = e.Graphics;
			int left = 16;
			foreach (ComponentTool tool in Tools.Where(t => t.Visible && t.Position == LeftRightAlignment.Left))
			{
				tool.Bounds = new Rectangle(left - 4, (_headerSize + 4 - 28) / 2, 28, 28);
				PaintTool(g, tool);
				left += 28;
			}

			int right = Width - 42;
			foreach (ComponentTool tool in Tools.Where(t => t.Visible && t.Position == LeftRightAlignment.Right).Reverse())
			{
				tool.Bounds = new Rectangle(right - 28, (_headerSize + 4 - 28) / 2, 28, 28);
				PaintTool(g, tool);
				right -= 32;
			}

			Rectangle title = new(left, 4, right - left, _headerSize - 4);
			TextRenderer.DrawText(g, Text, Nw.CardTitle, title, Nw.Text,
				TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);

			if (!string.IsNullOrEmpty(_subtitle))
			{
				Rectangle sub = new(left, _headerSize - 4, Width - left - 16, 18);
				TextRenderer.DrawText(g, _subtitle, Nw.Caption, sub, Nw.Muted,
					TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
			}
		}

		private void PaintTool(Graphics g, ComponentTool tool)
		{
			if (tool == _hotTool)
				Nw.FillRound(g, tool.Bounds, 6, Nw.Hover, Color.Empty);

			SvgIcon icon = SvgIcon.FromResource(tool.ImageSource);
			icon?.Draw(g, tool.Bounds, 16, tool == _hotTool ? Nw.Text : Nw.Muted);
		}

		private ComponentTool ToolAt(Point point) =>
			_showHeader ? Tools.FirstOrDefault(t => t.Visible && t.Enabled && t.Bounds.Contains(point)) : null;

		protected override void OnMouseMove(MouseEventArgs e)
		{
			base.OnMouseMove(e);
			ComponentTool tool = ToolAt(e.Location);
			if (tool != _hotTool)
			{
				_hotTool = tool;
				Cursor = tool is null ? Cursors.Default : Cursors.Hand;
				if (tool is not null && !string.IsNullOrEmpty(tool.ToolTipText))
				{
					_toolTip ??= new ToolTip();
					_toolTip.SetToolTip(this, tool.ToolTipText);
				}
				else
				{
					_toolTip?.SetToolTip(this, null);
				}

				Invalidate(new Rectangle(0, 0, Width, HeaderHeight));
			}
		}

		protected override void OnMouseLeave(EventArgs e)
		{
			base.OnMouseLeave(e);
			if (_hotTool is not null)
			{
				_hotTool = null;
				Cursor = Cursors.Default;
				Invalidate(new Rectangle(0, 0, Width, HeaderHeight));
			}
		}

		protected override void OnMouseClick(MouseEventArgs e)
		{
			base.OnMouseClick(e);
			if (e.Button == MouseButtons.Left && ToolAt(e.Location) is ComponentTool tool)
				OnToolClick(new ToolClickEventArgs(tool));
		}

		protected virtual void OnToolClick(ToolClickEventArgs e) => ToolClick?.Invoke(this, e);

		protected override void Dispose(bool disposing)
		{
			if (disposing)
				_toolTip?.Dispose();

			base.Dispose(disposing);
		}

		/// <summary>The tools of a <see cref="CardPanel"/> header.</summary>
		public sealed class ComponentToolCollection : Collection<ComponentTool>
		{
			private readonly CardPanel _owner;

			internal ComponentToolCollection(CardPanel owner) => _owner = owner;

			public ComponentTool this[string name] => this.FirstOrDefault(t => t.Name == name);

			public void AddRange(ComponentTool[] tools)
			{
				foreach (ComponentTool tool in tools)
					Add(tool);
			}

			protected override void InsertItem(int index, ComponentTool item)
			{
				base.InsertItem(index, item);
				item.Owner = _owner;
				_owner.Invalidate();
			}

			protected override void RemoveItem(int index)
			{
				base.RemoveItem(index);
				_owner.Invalidate();
			}
		}
	}

	/// <summary>A header tool of a <see cref="CardPanel"/> (Wisej ComponentTool).</summary>
	public class ComponentTool
	{
		private bool _visible = true;

		public string Name { get; set; }

		/// <summary>The SVG icon ("Assets/Icons/name.svg").</summary>
		public string ImageSource { get; set; }

		public string ToolTipText { get; set; }

		public LeftRightAlignment Position { get; set; } = LeftRightAlignment.Right;

		public bool Enabled { get; set; } = true;

		public bool Visible
		{
			get => _visible;
			set
			{
				_visible = value;
				Owner?.Invalidate();
			}
		}

		public object Tag { get; set; }

		internal CardPanel Owner { get; set; }

		internal Rectangle Bounds { get; set; }
	}

	public class ToolClickEventArgs : EventArgs
	{
		public ToolClickEventArgs(ComponentTool tool) => Tool = tool;

		public ComponentTool Tool { get; }
	}

	public delegate void ToolClickEventHandler(object sender, ToolClickEventArgs e);
}
