// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace NorthwindDashboard.Controls
{
	/// <summary>
	///  The Wisej buttons of the dashboard, drawn by their <see cref="AppearanceKey"/>: "nw-nav" / "nw-nav-active"
	///  (sidebar navigation), "nw-button", "nw-button-primary", "nw-icon-button" and "nw-search". The icon is an SVG
	///  (<see cref="ImageSource"/>) tinted with the text color, as Wisej does.
	/// </summary>
	public class StyledButton : Button
	{
		private string _appearanceKey = "nw-button";
		private string _imageSource;
		private string _toolTipText;
		private ToolTip _toolTip;
		private bool _hot;
		private bool _pressed;

		public StyledButton()
		{
			SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
				ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
			BackColor = Color.Transparent;
			Cursor = Cursors.Hand;
		}

		[DefaultValue("nw-button")]
		public string AppearanceKey
		{
			get => _appearanceKey;
			set
			{
				_appearanceKey = value;
				Invalidate();
			}
		}

		/// <summary>The SVG icon ("Assets/Icons/name.svg").</summary>
		[DefaultValue(null)]
		public string ImageSource
		{
			get => _imageSource;
			set
			{
				_imageSource = value;
				Invalidate();
			}
		}

		/// <summary>The icon size in pixels.</summary>
		[DefaultValue(16)]
		public int IconSize { get; set; } = 16;

		/// <summary>The tooltip of the button (Wisej ToolTipText).</summary>
		[DefaultValue(null)]
		public string ToolTipText
		{
			get => _toolTipText;
			set
			{
				_toolTipText = value;
				if (!string.IsNullOrEmpty(value))
				{
					_toolTip ??= new ToolTip();
					_toolTip.SetToolTip(this, value);
				}
				else
				{
					_toolTip?.SetToolTip(this, null);
				}
			}
		}

		/// <summary>What the button shows (the Wisej Button.Display): an icon-only button keeps its text for tooltips and accessibility.</summary>
		[DefaultValue(ButtonDisplay.Both)]
		public ButtonDisplay Display
		{
			get => _display;
			set
			{
				_display = value;
				Invalidate();
			}
		}

		private ButtonDisplay _display;

		/// <summary>Text drawn right-aligned after the text (the search box shortcut).</summary>
		[DefaultValue(null)]
		public string ShortcutText { get; set; }

		protected override void OnMouseEnter(EventArgs e)
		{
			base.OnMouseEnter(e);
			_hot = true;
			Invalidate();
		}

		protected override void OnMouseLeave(EventArgs e)
		{
			base.OnMouseLeave(e);
			_hot = _pressed = false;
			Invalidate();
		}

		protected override void OnMouseDown(MouseEventArgs e)
		{
			base.OnMouseDown(e);
			_pressed = e.Button == MouseButtons.Left;
			Invalidate();
		}

		protected override void OnMouseUp(MouseEventArgs e)
		{
			base.OnMouseUp(e);
			_pressed = false;
			Invalidate();
		}

		protected override void OnPaint(PaintEventArgs e)
		{
			Graphics g = e.Graphics;
			Rectangle bounds = ClientRectangle;

			Color back, border = Color.Empty, text;
			Font font = Nw.Body;
			int padding = 12;
			bool center = false;
			switch (_appearanceKey)
			{
				case "nw-nav":
					back = _hot ? Nw.Hover : Color.Empty;
					text = _hot ? Nw.Text : Nw.TextSecondary;
					break;

				case "nw-nav-active":
					back = Nw.PrimarySoft;
					border = Nw.Get("NavActiveBorder");
					text = Nw.Primary;
					font = Nw.BodyStrong;
					break;

				case "nw-button-primary":
					back = _hot || _pressed ? Nw.PrimaryHover : Nw.Primary;
					border = back;
					text = Color.White;
					font = Nw.BodyStrong;
					padding = 14;
					center = true;
					break;

				case "nw-icon-button":
					back = _hot ? Nw.Hover : Focused ? Nw.PrimarySoft : Color.Empty;
					text = _hot ? Nw.Text : Nw.TextSecondary;
					padding = 0;
					center = true;
					break;

				case "nw-search":
					back = _hot ? Nw.Surface : Nw.Page;
					border = _hot ? Nw.BorderStrong : Nw.Border;
					text = Nw.Muted;
					padding = 10;
					break;

				default: // nw-button
					back = _hot || _pressed ? Nw.Hover : Nw.Surface;
					border = Nw.BorderStrong;
					text = Nw.Text;
					center = TextAlign is ContentAlignment.MiddleCenter or ContentAlignment.TopCenter or ContentAlignment.BottomCenter;
					break;
			}

			if (!Enabled)
				text = Nw.Subtle;

			Nw.FillRound(g, bounds, 8, back, border);

			SvgIcon icon = _display == ButtonDisplay.Text ? null : SvgIcon.FromResource(_imageSource);
			bool iconOnly = _display == ButtonDisplay.Icon && icon is not null;
			if (iconOnly)
				center = true;

			Size textSize = iconOnly || string.IsNullOrEmpty(Text) ? Size.Empty : TextRenderer.MeasureText(g, Text, font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
			int gap = icon is not null && textSize.Width > 0 ? (_appearanceKey is "nw-search" or "nw-nav" or "nw-nav-active" ? 8 : 6) : 0;
			int iconSize = icon is null ? 0 : IconSize;
			int content = iconSize + gap + textSize.Width;
			int x = center ? bounds.X + (bounds.Width - content) / 2 : bounds.X + padding;

			if (icon is not null)
				icon.Draw(g, new RectangleF(x, bounds.Y + (bounds.Height - iconSize) / 2f, iconSize, iconSize), text);

			if (textSize.Width > 0)
			{
				Rectangle textBounds = new(x + iconSize + gap, bounds.Y, Math.Max(0, bounds.Right - padding - (x + iconSize + gap)), bounds.Height);
				TextRenderer.DrawText(g, Text, font, textBounds, text,
					TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
			}

			if (!iconOnly && !string.IsNullOrEmpty(ShortcutText))
			{
				Rectangle shortcut = new(bounds.X, bounds.Y, bounds.Width - padding, bounds.Height);
				TextRenderer.DrawText(g, ShortcutText, Nw.Small, shortcut, Nw.Subtle,
					TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
			}
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
				_toolTip?.Dispose();

			base.Dispose(disposing);
		}
	}

	/// <summary>What a <see cref="StyledButton"/> shows (the Wisej Display enumeration).</summary>
	public enum ButtonDisplay
	{
		/// <summary>Icon and text.</summary>
		Both,

		/// <summary>The icon only.</summary>
		Icon,

		/// <summary>The text only.</summary>
		Text
	}

	/// <summary>
	///  The AppearanceKey of the other Wisej controls of the designer files (labels): the mixin font and text color.
	/// </summary>
	public static class AppearanceExtensions
	{
		private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, string> s_keys = new();

		extension(Control control)
		{
			/// <summary>Applies a label appearance of the mixin ("nw-caption", "nw-strong", "nw-metric"...).</summary>
			public string AppearanceKey
			{
				get => s_keys.TryGetValue(control, out string key) ? key : null;
				set
				{
					s_keys.AddOrUpdate(control, value);
					Apply(control, value);
				}
			}
		}

		private static void Apply(Control control, string key)
		{
			(Font font, Color color) = key switch
			{
				"nw-brand" => (Nw.Brand, Nw.Text),
				"nw-page-title" => (Nw.PageTitle, Nw.Text),
				"nw-subtitle" => (Nw.Small, Nw.Muted),
				"nw-caption" => (Nw.Caption, Nw.Muted),
				"nw-overline" => (Nw.Overline, Nw.Subtle),
				"nw-text" => (Nw.Body, Nw.TextSecondary),
				"nw-strong" => (Nw.BodyStrong, Nw.Text),
				"nw-metric" => (Nw.Metric, Nw.Text),
				_ => (null, Color.Empty)
			};

			if (font is null)
				return;

			control.Font = font;
			control.ForeColor = color;
			if (control is Label label)
				label.UseMnemonic = false;
		}
	}
}
