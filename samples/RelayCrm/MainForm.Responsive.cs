// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Drawing;
using System.Windows.Forms;
using System.Windows.Forms.Automation;
using RelayCrm.Controls;

namespace RelayCrm
{
	/// <summary>
	///  The layouts of narrower windows (a phone, a tablet, a browser window), as the Northwind dashboard sample has
	///  them: up to <see cref="TabletMaxWidth"/> pixels the navigation bar is an icon rail; up to
	///  <see cref="PhoneMaxWidth"/> it is hidden behind the menu button of the header, which opens it over the page (a
	///  drawer, closed by choosing a page, by a press on the page around it or by Escape), and the search and New
	///  buttons show only their icons.
	/// </summary>
	partial class MainForm
	{
		/// <summary>The widest client width (inclusive) of the phone layout.</summary>
		public const int PhoneMaxWidth = 767;

		/// <summary>The widest client width (inclusive) of the tablet layout (the icon rail).</summary>
		public const int TabletMaxWidth = 1199;

		private enum WidthClass { Phone, Tablet, Default }

		private WidthClass widthClass = WidthClass.Default;
		private DrawerScrim drawer;

		/// <summary>Whether the navigation bar is open as a drawer (the phone layout).</summary>
		public bool IsMenuOpen => this.drawer is not null;

		/// <summary>Opens or closes the navigation drawer of the phone layout (the menu button).</summary>
		[AutomationAction("Opens or closes the navigation menu of a phone-wide window.")]
		public void ToggleMenu() => buttonMenu_Click(this.buttonMenu, EventArgs.Empty);

		protected override void OnResize(EventArgs e)
		{
			base.OnResize(e);
			if (WindowState != FormWindowState.Minimized && this.navigationBar is not null)
				ApplyWidthClass();
		}

		private void ApplyWidthClass()
		{
			int width = ClientSize.Width;
			WidthClass next = width <= PhoneMaxWidth ? WidthClass.Phone : width <= TabletMaxWidth ? WidthClass.Tablet : WidthClass.Default;
			if (next == this.widthClass)
			{
				if (next == WidthClass.Phone)
					this.commandPalette.Width = Math.Clamp(width - 24, 240, 640);
				return;
			}

			HideMenu();
			this.widthClass = next;
			bool phone = next == WidthClass.Phone;
			SuspendLayout();
			this.navigationBar.Compact = next == WidthClass.Tablet;
			this.navigationBar.Visible = !phone;
			this.buttonMenu.Visible = phone;
			this.buttonSearch.Display = phone ? ButtonDisplay.Icon : ButtonDisplay.Both;
			this.buttonSearch.Size = phone ? new Size(40, 36) : new Size(260, 36);
			this.buttonNew.Display = phone ? ButtonDisplay.Icon : ButtonDisplay.Both;
			this.buttonNew.Size = phone ? new Size(40, 36) : new Size(92, 36);
			this.commandPalette.Width = phone ? Math.Clamp(width - 24, 240, 640) : 640;
			ResumeLayout(true);
			LayoutHeader();
		}

		private void buttonMenu_Click(object sender, EventArgs e)
		{
			if (this.drawer is not null)
			{
				HideMenu();
				return;
			}

			if (this.widthClass != WidthClass.Phone)
				return;

			// Over the page, under nothing: out of the dock order, the full height, the full navigation bar.
			this.navigationBar.Dock = DockStyle.None;
			this.navigationBar.Bounds = new Rectangle(0, 0, 220, ClientSize.Height);
			this.drawer = new DrawerScrim
			{
				Bounds = ClientRectangle,
				Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
			};
			this.drawer.MouseDown += (s, e) => BeginInvoke(HideMenu);
			Controls.Add(this.drawer);
			this.drawer.BringToFront();
			this.navigationBar.Visible = true;
			this.navigationBar.BringToFront();
		}

		private void HideMenu()
		{
			if (this.drawer is null)
				return;

			DrawerScrim scrim = this.drawer;
			this.drawer = null;
			Controls.Remove(scrim);
			scrim.Dispose();

			// Back in the dock order (docked first: left of the header and the page), hidden again in a phone-wide window.
			this.navigationBar.Visible = this.widthClass != WidthClass.Phone;
			this.navigationBar.Dock = DockStyle.Left;
			this.navigationBar.SendToBack();
		}

		// The scrim of the drawer: a translucent layer over the page, under the navigation bar. A press on it closes the
		// drawer (and is consumed: the page behind does not get it).
		private sealed class DrawerScrim : Control
		{
			public DrawerScrim()
			{
				SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
				SetStyle(ControlStyles.Selectable, false);
				BackColor = Color.FromArgb(0x66, 0, 0, 0);
				TabStop = false;
			}
		}
	}
}
