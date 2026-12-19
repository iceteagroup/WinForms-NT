// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace RelayCrm.Controls
{
	/// <summary>
	///  The CssClass and AppearanceKey of the Wisej app (relay.css: relay-page, relay-card, relay-header, relay-muted,
	///  relay-toolbar, relay-grid, relay-search; the mixin: relay-page-title, relay-card-title) as a style key per
	///  control: <c>control.Look = "muted"</c> sets the font and the colors of <see cref="Rc"/>, and
	///  <see cref="Restyle"/> sets them again after the theme changed.
	/// </summary>
	public static class Styles
	{
		private static readonly ConditionalWeakTable<Control, string> s_keys = new();

		extension(Control control)
		{
			/// <summary>The style key of the control (see <see cref="Apply"/>), or null.</summary>
			public string Look
			{
				get => s_keys.TryGetValue(control, out string key) ? key : null;
				set
				{
					s_keys.AddOrUpdate(control, value);
					Apply(control, value);
				}
			}
		}

		/// <summary>Applies the style of the theme to every control of a tree that has a style key.</summary>
		public static void Restyle(Control root)
		{
			if (s_keys.TryGetValue(root, out string key))
				Apply(root, key);

			foreach (Control child in root.Controls)
				Restyle(child);

			if (root.ContextMenuStrip is not null)
				Apply(root.ContextMenuStrip, "menu");
		}

		/// <summary>
		///  The styles: "page" (the grey page), "surface" (white panel), "title" (page title), "record-title" (the name of
		///  a contact or company), "card-title", "text", "strong", "muted", "caption" (small muted), "field" (a read-only
		///  value of a details form), "danger", "link", "grid", "toolbar", "menu", "tabs".
		/// </summary>
		public static void Apply(Control control, string key)
		{
			switch (key)
			{
				case "page":
					control.BackColor = Rc.Page;
					control.ForeColor = Rc.Text;
					return;

				case "surface":
					control.BackColor = Rc.Surface;
					control.ForeColor = Rc.Text;
					return;

				case "grid":
					if (control is DataGridView grid)
						RcGrid.Apply(grid);
					return;

				case "toolbar":
					if (control is ToolStrip strip)
						ApplyToolStrip(strip);
					return;

				case "menu":
					if (control is ToolStrip menu)
						ApplyToolStrip(menu);
					return;

				case "tabs":
					control.BackColor = Rc.Surface;
					control.ForeColor = Rc.Text;
					control.Font = Rc.Body;
					foreach (Control page in control.Controls)
					{
						page.BackColor = Rc.Surface;
						page.ForeColor = Rc.Text;
					}

					return;

				case "input":
					control.Font = Rc.Body;
					return;
			}

			(Font font, Color color) = key switch
			{
				"title" => (Rc.PageTitle, Rc.Text),
				"record-title" => (Rc.RecordTitle, Rc.Text),
				"card-title" => (Rc.CardTitle, Rc.Text),
				"text" => (Rc.Body, Rc.Text),
				"strong" => (Rc.BodyStrong, Rc.Text),
				"muted" => (Rc.Body, Rc.Muted),
				"caption" => (Rc.Small, Rc.Muted),
				"field" => (Rc.Body, Rc.Text),
				"danger" => (Rc.Body, ToneColors.Danger),
				"link" => (Rc.Body, Rc.Primary),
				_ => (null, Color.Empty)
			};

			if (font is null)
				return;

			control.Font = font;
			control.ForeColor = color;
			if (control is LinkLabel link)
			{
				link.LinkColor = link.ActiveLinkColor = Rc.Primary;
				link.VisitedLinkColor = Rc.Primary;
				link.DisabledLinkColor = Rc.Muted;
				link.LinkBehavior = LinkBehavior.HoverUnderline;
			}

			if (control is Label label)
				label.UseMnemonic = false;
		}

		// relay.css relay-toolbar: a white bar without a border, a line under it; the icons tinted with the text color.
		private static void ApplyToolStrip(ToolStrip strip)
		{
			strip.BackColor = Rc.Surface;
			strip.ForeColor = Rc.Text;
			strip.Font = Rc.Body;
			strip.GripStyle = ToolStripGripStyle.Hidden;
			if (strip is not ToolStripDropDown)
				strip.Padding = new Padding(12, 4, 12, 4);
			if (strip.Renderer is not RcToolRenderer)
				strip.Renderer = new RcToolRenderer();

			foreach (ToolStripItem item in strip.Items)
				ApplyItem(item);
		}

		private static void ApplyItem(ToolStripItem item)
		{
			item.ForeColor = Rc.Text;
			if (item is ToolStripControlHost)
				return;

			if (item.Tag is string icon && icon.Length > 0)
				item.Image = Glyphs.Image(icon, 16, Rc.TextSecondary);

			if (item is ToolStripDropDownItem dropDown && dropDown.HasDropDownItems)
			{
				dropDown.DropDown.BackColor = Rc.Surface;
				if (dropDown.DropDown.Renderer is not RcToolRenderer)
					dropDown.DropDown.Renderer = new RcToolRenderer();
				foreach (ToolStripItem child in dropDown.DropDownItems)
					ApplyItem(child);
			}
		}
	}
}
