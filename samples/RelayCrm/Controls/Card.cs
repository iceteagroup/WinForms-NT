// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace RelayCrm.Controls
{
	/// <summary>
	///  The card of relay.css (relay-card): a white surface with a 12 px radius and a light border. The Wisej app puts
	///  the GroupBoxes of the dashboard and the panels of the pages in cards; the legend of a group box is the title
	///  of the card (<see cref="Control.Text"/>, the relay-card-title font), and a "View all" link can sit at the right
	///  of the title (<see cref="LinkText"/>, <see cref="LinkClicked"/>).
	/// </summary>
	public class Card : Panel
	{
		private const int HeaderHeight = 40;
		private readonly LinkLabel link;

		public Card()
		{
			SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
				ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
			BackColor = Color.Transparent;
			Padding = new Padding(12, 4, 12, 12);
			this.link = new LinkLabel
			{
				Name = "linkViewAll",
				AutoSize = true,
				Visible = false,
				Anchor = AnchorStyles.Top | AnchorStyles.Right,
				BackColor = Color.Transparent,
			};
			this.link.Look = "link";
			this.link.LinkClicked += (s, e) => LinkClicked?.Invoke(this, EventArgs.Empty);
			Controls.Add(this.link);
		}

		/// <summary>The link at the right of the title ("View all"); null hides it.</summary>
		[DefaultValue(null)]
		public string LinkText
		{
			get => this.link.Visible ? this.link.Text : null;
			set
			{
				this.link.Text = value ?? "";
				this.link.Visible = !string.IsNullOrEmpty(value);
				PlaceLink();
			}
		}

		/// <summary>Occurs when the link of the header is clicked.</summary>
		public event EventHandler LinkClicked;

		/// <summary>The corner radius.</summary>
		[DefaultValue(12)]
		public int Radius { get; set; } = 12;

		private bool HasHeader => !string.IsNullOrEmpty(Text);

		public override Rectangle DisplayRectangle
		{
			get
			{
				Rectangle r = base.DisplayRectangle;
				if (HasHeader)
				{
					r.Y += HeaderHeight - 4;
					r.Height = Math.Max(0, r.Height - HeaderHeight + 4);
				}

				return r;
			}
		}

		protected override void OnTextChanged(EventArgs e)
		{
			base.OnTextChanged(e);
			PerformLayout();
			Invalidate();
		}

		protected override void OnLayout(LayoutEventArgs levent)
		{
			base.OnLayout(levent);
			PlaceLink();
		}

		private void PlaceLink()
		{
			if (this.link is null)
				return;

			this.link.Location = new Point(Width - this.link.Width - 16, (HeaderHeight - this.link.Height) / 2 + 2);
			this.link.BringToFront();
		}

		protected override void OnPaintBackground(PaintEventArgs e)
		{
			base.OnPaintBackground(e);
			Rc.FillRound(e.Graphics, new Rectangle(0, 0, Width, Height), Radius, Rc.Surface, Rc.Border);
		}

		protected override void OnPaint(PaintEventArgs e)
		{
			base.OnPaint(e);
			if (!HasHeader)
				return;

			int right = this.link.Visible ? this.link.Left - 8 : Width - 16;
			TextRenderer.DrawText(e.Graphics, Text, Rc.CardTitle, new Rectangle(16, 2, Math.Max(0, right - 16), HeaderHeight), Rc.Text,
				TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
		}
	}
}
