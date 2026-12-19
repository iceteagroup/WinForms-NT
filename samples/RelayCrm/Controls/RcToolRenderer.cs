// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms;

namespace RelayCrm.Controls
{
	/// <summary>
	///  The toolbars of the pages (relay.css relay-toolbar): a white bar with a light line under it, rounded buttons that
	///  take the hover color, toggle buttons that are pushed (Wisej ToolBarButton.Pushed) in the soft accent color with
	///  the accent text, and light separators. The theme's renderer draws the rest (drop-down arrows, menus).
	/// </summary>
	public sealed class RcToolRenderer : ToolStripSystemRenderer
	{
		protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
		{
			using SolidBrush brush = new(Rc.Surface);
			e.Graphics.FillRectangle(brush, e.AffectedBounds);
		}

		// the menus: the image column in the color of the menu (the professional colors are those of Windows XP).
		protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
		{
			using SolidBrush brush = new(Rc.Surface);
			e.Graphics.FillRectangle(brush, e.AffectedBounds);
		}

		protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
		{
			if (!e.Item.Selected || !e.Item.Enabled)
				return;

			Rc.FillRound(e.Graphics, new Rectangle(4, 1, e.Item.Width - 8, e.Item.Height - 2), 6, Rc.PrimarySoft, Color.Empty);
		}

		protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
		{
			if (e.ToolStrip is ToolStripDropDown)
			{
				using Pen border = new(Rc.Border);
				e.Graphics.DrawRectangle(border, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
				return;
			}

			using Pen pen = new(Rc.RowLine);
			e.Graphics.DrawLine(pen, 0, e.ToolStrip.Height - 1, e.ToolStrip.Width, e.ToolStrip.Height - 1);
		}

		protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
		{
			if (e.ToolStrip is ToolStripDropDown)
			{
				base.OnRenderButtonBackground(e);
				return;
			}

			bool on = e.Item is ToolStripButton { Checked: true };
			Fill(e.Graphics, e.Item, on);
		}

		protected override void OnRenderDropDownButtonBackground(ToolStripItemRenderEventArgs e)
		{
			if (e.ToolStrip is ToolStripDropDown)
			{
				base.OnRenderDropDownButtonBackground(e);
				return;
			}

			Fill(e.Graphics, e.Item, false);
		}

		protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
		{
			if (e.Item.Enabled)
				e.TextColor = e.Item is ToolStripButton { Checked: true } ? Rc.Primary : e.Item is ToolStripLabel ? e.Item.ForeColor : Rc.Text;
			else
				e.TextColor = Rc.Subtle;
			base.OnRenderItemText(e);
		}

		protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
		{
			using Pen pen = new(Rc.Border);
			if (e.ToolStrip is ToolStripDropDown)
			{
				int y = e.Item.Height / 2;
				e.Graphics.DrawLine(pen, 4, y, e.Item.Width - 4, y);
				return;
			}

			int x = e.Item.Width / 2;
			e.Graphics.DrawLine(pen, x, 6, x, e.Item.Height - 6);
		}

		private static void Fill(Graphics g, ToolStripItem item, bool on)
		{
			if (!item.Enabled)
				return;

			Color back = on ? Rc.PrimarySoft : item.Pressed || item.Selected ? Rc.Hover : Color.Empty;
			if (back.IsEmpty)
				return;

			Rc.FillRound(g, new Rectangle(0, 0, item.Width, item.Height), 6, back, Color.Empty);
		}
	}
}
