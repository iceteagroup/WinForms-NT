// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace RelayCrm.Controls
{
	/// <summary>
	///  The search boxes of the lists (relay.css relay-search: a rounded TextBox with a watermark and a "x" tool that
	///  clears it, Wisej's TextBox.Tools): a borderless <see cref="TextBox"/> in a rounded frame with the search icon
	///  on the left and the clear button on the right, shown while there is text. <see cref="Control.Text"/> and
	///  <see cref="Control.TextChanged"/> are the ones of the inner text box.
	/// </summary>
	public class SearchBox : Control, IThemed
	{
		private readonly TextBox box;
		private readonly RcButton clear;

		public SearchBox()
		{
			SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
				ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
			BackColor = Color.Transparent;
			Size = new Size(280, 36);
			this.box = new TextBox { Name = "textBox", BorderStyle = BorderStyle.None, Font = Rc.Body };
			this.box.TextChanged += (s, e) =>
			{
				this.clear.Visible = this.box.TextLength > 0;
				OnTextChanged(e);
			};
			this.box.GotFocus += (s, e) => Invalidate();
			this.box.LostFocus += (s, e) => Invalidate();
			this.clear = new RcButton { Name = "buttonClearSearch", AppearanceKey = "icon", ImageSource = "x-lg", IconSize = 12, Display = ButtonDisplay.Icon, Text = "Clear the search", Visible = false, TabStop = false, ToolTipText = "Clear the search" };
			this.clear.Click += (s, e) =>
			{
				this.box.Text = "";
				this.box.Focus();
			};
			Controls.Add(this.box);
			Controls.Add(this.clear);
			ApplyTheme();
		}

		/// <summary>The inner text box.</summary>
		[Browsable(false)]
		public TextBox TextBox => this.box;

		public override string Text
		{
			get => this.box?.Text ?? "";
			set => this.box.Text = value;
		}

		/// <summary>The watermark (Wisej Watermark).</summary>
		[DefaultValue("")]
		public string PlaceholderText
		{
			get => this.box.PlaceholderText;
			set => this.box.PlaceholderText = value;
		}

		public void ApplyTheme()
		{
			this.box.BackColor = Rc.Surface;
			this.box.ForeColor = Rc.Text;
			Invalidate();
		}

		protected override void OnGotFocus(EventArgs e)
		{
			base.OnGotFocus(e);
			this.box.Focus();
		}

		protected override void OnLayout(LayoutEventArgs levent)
		{
			base.OnLayout(levent);
			if (this.box is null || this.clear is null)
				return;
			int h = this.box.PreferredHeight;
			this.clear.Bounds = new Rectangle(Width - 30, (Height - 24) / 2, 24, 24);
			this.box.Bounds = new Rectangle(34, (Height - h) / 2, Math.Max(10, Width - 34 - 34), h);
		}

		protected override void OnPaint(PaintEventArgs e)
		{
			bool focused = this.box?.Focused == true;
			Rc.FillRound(e.Graphics, ClientRectangle, 8, Rc.Surface, focused ? Rc.Get("NavActiveBorder") : Rc.BorderStrong);
			SvgIcon.FromResource("search").Draw(e.Graphics, new RectangleF(12, (Height - 14) / 2f, 14, 14), Rc.Muted);
		}

		protected override void OnMouseDown(MouseEventArgs e)
		{
			base.OnMouseDown(e);
			this.box.Focus();
		}
	}
}
