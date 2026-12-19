// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace RelayCrm.Controls
{
	/// <summary>
	///  The Wisej AlertBox of Notify: a short message in the top-right corner of the active window that closes by itself
	///  after a few seconds, or when clicked. As the AlertBox of the Northwind dashboard sample, with the four kinds of
	///  Notify (information, success, warning, error).
	/// </summary>
	public sealed class Toast : Control
	{
		private readonly MessageBoxIcon icon;
		private readonly Timer timer;

		private Toast(string message, MessageBoxIcon icon, int delay)
		{
			SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
				ControlStyles.SupportsTransparentBackColor, true);
			SetStyle(ControlStyles.Selectable, false);
			BackColor = Color.Transparent;
			Text = message;
			Name = "toast";
			AccessibleRole = AccessibleRole.Alert;
			AccessibleName = message;
			this.icon = icon;
			Cursor = Cursors.Hand;
			this.timer = new Timer { Interval = delay };
			this.timer.Tick += (s, e) => Close();
		}

		/// <summary>The messages shown last (tests and the MCP log), newest last.</summary>
		public static IReadOnlyList<string> History => history;

		private static readonly List<string> history = new List<string>();

		/// <summary>
		///  Shows a message over the active window. <paramref name="icon"/>: Information, Warning, Error, or None for a
		///  success (green check).
		/// </summary>
		public static void Show(string message, MessageBoxIcon icon, int delay)
		{
			history.Add(message);
			if (history.Count > 50)
				history.RemoveAt(0);

			// the window the dialogs belong to: "Contact created." outlives the dialog that saved it (the Wisej AlertBox
			// belongs to the page, not to a window).
			Form form = Form.ActiveForm ?? Application.OpenForms.Cast<Form>().LastOrDefault(f => f.Visible);
			if (form is { Modal: true } && MainForm.Instance is { Visible: true } main)
				form = main;
			if (form is null)
			{
				// no window yet (the start, the sign-in) or a headless run: the message goes to the standard error.
				Console.Error.WriteLine("Relay CRM: " + message);
				return;
			}

			// Stack below the messages already shown.
			int top = 16 + form.Controls.OfType<Toast>().Sum(a => a.Height + 8);
			Toast toast = new(message, icon, delay);
			Size text = TextRenderer.MeasureText(message, Rc.Body, new Size(300, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
			toast.Size = new Size(360, Math.Max(52, text.Height + 32));
			toast.Location = new Point(Math.Max(8, form.ClientSize.Width - toast.Width - 16), top);
			toast.Anchor = AnchorStyles.Top | AnchorStyles.Right;
			form.Controls.Add(toast);
			toast.BringToFront();
			toast.timer.Start();
		}

		private void Close()
		{
			this.timer.Stop();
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
			Rc.FillRound(g, new Rectangle(0, 0, Width - 1, Height - 1), 10, Rc.Surface, Rc.BorderStrong);
			(string glyph, Color accent) = this.icon switch
			{
				MessageBoxIcon.Warning => ("exclamation-triangle", ToneColors.Warning),
				MessageBoxIcon.Error => ("x-circle", ToneColors.Danger),
				MessageBoxIcon.None => ("check-circle", ToneColors.Success),
				_ => ("info-circle", Rc.Primary)
			};

			SvgIcon.FromResource(glyph).Draw(g, new RectangleF(16, 16, 18, 18), accent);
			TextRenderer.DrawText(g, Text, Rc.Body, new Rectangle(44, 16, Width - 60, Height - 24), Rc.Text,
				TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.Left | TextFormatFlags.Top);
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
				this.timer.Dispose();

			base.Dispose(disposing);
		}
	}
}
