// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace RelayCrm.Controls
{
	/// <summary>
	///  The buttons of the shell, drawn by their <see cref="AppearanceKey"/>: "nav" / "nav-active" (the items of the
	///  navigation bar, with an <see cref="InfoText"/> badge: Wisej's NavigationBarItem), "secondary" (relay.css
	///  relay-secondary), "primary" (relay-primary), "icon" (a round icon button) and "search" (the search box of the
	///  header, which opens the command palette). The icon is an SVG (<see cref="ImageSource"/>) tinted with the text
	///  color, as Wisej does. The StyledButton of the Northwind dashboard sample with the Relay keys.
	/// </summary>
	public class RcButton : Button
	{
		private string _appearanceKey = "secondary";
		private string _infoText;
		private string _imageSource;
		private string _toolTipText;
		private ToolTip _toolTip;
		private bool _hot;
		private bool _pressed;

		public RcButton()
		{
			SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
				ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
			BackColor = Color.Transparent;
			Cursor = Cursors.Hand;
		}

		[DefaultValue("secondary")]
		public string AppearanceKey
		{
			get => _appearanceKey;
			set
			{
				_appearanceKey = value;
				Invalidate();
			}
		}

		/// <summary>The badge drawn at the right of a navigation item (the overdue tasks); null for none.</summary>
		[DefaultValue(null)]
		public string InfoText
		{
			get => _infoText;
			set
			{
				_infoText = value;
				Invalidate();
			}
		}

		/// <summary>The SVG icon (a Bootstrap icon name, "Assets/Icons/name.svg").</summary>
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

		/// <summary>The text of the badge of an icon-only button (the notifications count), drawn after the icon.</summary>
		protected override void OnTextChanged(EventArgs e)
		{
			base.OnTextChanged(e);
			Invalidate();
		}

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
			Font font = Rc.Body;
			int padding = 12;
			bool center = false;
			switch (_appearanceKey)
			{
				case "nav":
					back = _hot ? Rc.Hover : Color.Empty;
					text = _hot ? Rc.Text : Rc.TextSecondary;
					font = Rc.Nav;
					break;

				case "nav-active":
					back = Rc.PrimarySoft;
					text = Rc.Primary;
					font = Rc.Nav;
					break;

				case "primary":
					back = _hot || _pressed ? Rc.PrimaryHover : Rc.Primary;
					border = back;
					text = Color.White;
					font = Rc.BodyStrong;
					padding = 14;
					center = true;
					break;

				case "icon":
					back = _hot ? Rc.Hover : Color.Empty;
					text = _hot ? Rc.Text : Rc.TextSecondary;
					padding = 0;
					center = true;
					break;

				case "search":
					back = _hot ? Rc.Surface : Rc.Page;
					border = _hot ? Rc.BorderStrong : Rc.Border;
					text = Rc.Muted;
					padding = 10;
					break;

				default: // secondary
					back = _hot || _pressed ? Rc.Hover : Rc.Surface;
					border = Rc.BorderStrong;
					text = Rc.Text;
					center = TextAlign is ContentAlignment.MiddleCenter or ContentAlignment.TopCenter or ContentAlignment.BottomCenter;
					break;
			}

			if (!Enabled)
				text = Rc.Subtle;

			Rc.FillRound(g, bounds, _appearanceKey is "nav" or "nav-active" ? 6 : 8, back, border);

			SvgIcon icon = _display == ButtonDisplay.Text ? null : SvgIcon.FromResource(_imageSource);
			bool iconOnly = _display == ButtonDisplay.Icon && icon is not null;
			if (iconOnly)
				center = true;

			// "&Save": the mnemonic of the Wisej and WinForms buttons is hidden, Alt+S still clicks the button.
			TextFormatFlags prefix = UseMnemonic ? TextFormatFlags.HidePrefix : TextFormatFlags.NoPrefix;
			Size textSize = iconOnly || string.IsNullOrEmpty(Text) ? Size.Empty : TextRenderer.MeasureText(g, Text, font, Size.Empty, TextFormatFlags.NoPadding | prefix);
			int gap = icon is not null && textSize.Width > 0 ? (_appearanceKey is "search" ? 8 : _appearanceKey is "nav" or "nav-active" ? 12 : 6) : 0;
			int iconSize = icon is null ? 0 : IconSize;
			int content = iconSize + gap + textSize.Width;
			int x = center ? bounds.X + (bounds.Width - content) / 2 : bounds.X + padding;

			if (icon is not null)
				icon.Draw(g, new RectangleF(x, bounds.Y + (bounds.Height - iconSize) / 2f, iconSize, iconSize), text);

			if (textSize.Width > 0)
			{
				Rectangle textBounds = new(x + iconSize + gap, bounds.Y, Math.Max(0, bounds.Right - padding - (x + iconSize + gap)), bounds.Height);
				TextRenderer.DrawText(g, Text, font, textBounds, text,
					TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | prefix);
			}

			if (iconOnly && !string.IsNullOrEmpty(_infoText))
			{
				// Without its text (the icon rail of a narrow window), the badge is a dot at the top right of the icon.
				int dx = x + iconSize - 2, dy = bounds.Y + (bounds.Height - iconSize) / 2 - 3;
				using SolidBrush dot = new(Rc.Primary);
				g.FillEllipse(dot, dx, dy, 8, 8);
			}

			if (!iconOnly && !string.IsNullOrEmpty(_infoText))
			{
				Rectangle badge = new(bounds.X, bounds.Y, bounds.Width - padding, bounds.Height);
				TextRenderer.DrawText(g, _infoText, Rc.Small, badge, text,
					TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
			}

			if (!iconOnly && !string.IsNullOrEmpty(ShortcutText))
			{
				Rectangle shortcut = new(bounds.X, bounds.Y, bounds.Width - padding, bounds.Height);
				TextRenderer.DrawText(g, ShortcutText, Rc.Small, shortcut, Rc.Subtle,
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

	/// <summary>What a <see cref="RcButton"/> shows (the Wisej Display enumeration).</summary>
	public enum ButtonDisplay
	{
		/// <summary>Icon and text.</summary>
		Both,

		/// <summary>The icon only.</summary>
		Icon,

		/// <summary>The text only.</summary>
		Text
	}
}
