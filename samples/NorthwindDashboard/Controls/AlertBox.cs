// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace NorthwindDashboard.Controls
{
	/// <summary>
	///  The Wisej AlertBox: a short notification in the top-right corner of the main window that closes by itself
	///  after a few seconds (or when clicked).
	/// </summary>
	public sealed class AlertBox : Control
	{
		private readonly MessageBoxIcon _icon;
		private readonly Timer _timer = new() { Interval = 4000 };

		private AlertBox(string message, MessageBoxIcon icon)
		{
			SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
				ControlStyles.SupportsTransparentBackColor, true);
			BackColor = Color.Transparent;
			Text = message;
			_icon = icon;
			Cursor = Cursors.Hand;
			_timer.Tick += (s, e) => Close();
		}

		/// <summary>Shows a notification in the active window.</summary>
		public static void Show(string message, MessageBoxIcon icon = MessageBoxIcon.Information, bool allowHtml = true)
		{
			Form form = Form.ActiveForm ?? Application.OpenForms.Cast<Form>().FirstOrDefault();
			if (form is null)
				return;

			// Stack below the alerts already shown.
			int top = 16 + form.Controls.OfType<AlertBox>().Sum(a => a.Height + 8);
			AlertBox alert = new(message, icon);
			using (Graphics g = form.CreateGraphics())
			{
				Size text = TextRenderer.MeasureText(g, message, Nw.Body, new Size(320, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
				alert.Size = new Size(372, Math.Max(52, text.Height + 32));
			}

			alert.Location = new Point(form.ClientSize.Width - alert.Width - 16, top);
			alert.Anchor = AnchorStyles.Top | AnchorStyles.Right;
			form.Controls.Add(alert);
			alert.BringToFront();
			alert._timer.Start();
		}

		private void Close()
		{
			_timer.Stop();
			Parent?.Controls.Remove(this);
			Dispose();
		}

		protected override void OnClick(EventArgs e)
		{
			base.OnClick(e);
			Close();
		}

		protected override void OnPaint(PaintEventArgs e)
		{
			Graphics g = e.Graphics;
			Rectangle r = new(0, 0, Width - 1, Height - 1);
			Nw.FillRound(g, r, 10, Nw.Surface, Nw.BorderStrong);
			Color accent = _icon switch
			{
				MessageBoxIcon.Warning => Color.FromArgb(0xF4, 0x9A, 0x26),
				MessageBoxIcon.Error => Color.FromArgb(0xEF, 0x44, 0x54),
				_ => Nw.Primary
			};

			SvgIcon icon = SvgIcon.FromResource(_icon == MessageBoxIcon.Warning || _icon == MessageBoxIcon.Error ? "alert" : "ship");
			icon.Draw(g, new RectangleF(14, 16, 20, 20), accent);
			TextRenderer.DrawText(g, Text, Nw.Body, new Rectangle(44, 16, Width - 60, Height - 24), Nw.Text,
				TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.Left | TextFormatFlags.Top);
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
				_timer.Dispose();

			base.Dispose(disposing);
		}
	}
}
