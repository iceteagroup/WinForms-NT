// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms;
using RelayCrm.Controls;

namespace RelayCrm
{
	partial class MainForm
	{
		private System.ComponentModel.IContainer components;
		private NavigationBar navigationBar;
		private Panel panelHeader;
		private Label labelTitle;
		private RcButton buttonMenu;
		private RcButton buttonBack;
		private RcButton buttonSearch;
		private RcButton buttonNew;
		private RcButton buttonNotifications;
		private Avatar avatarUser;
		private Panel panelMain;
		private CommandPalette commandPalette;
		private ContextMenuStrip menuNew;
		private ContextMenuStrip menuUser;
		private ToolStripMenuItem menuTheme;
		private ToolTip toolTip;

		protected override void Dispose(bool disposing)
		{
			if (disposing)
				this.components?.Dispose();
			base.Dispose(disposing);
		}

		private void InitializeComponent()
		{
			this.components = new System.ComponentModel.Container();
			this.toolTip = new ToolTip(this.components);
			SuspendLayout();

			// navigationBar: the pages (Wisej NavigationBar).
			this.navigationBar = new NavigationBar { Name = "navigationBar", Dock = DockStyle.Left, Text = "Relay CRM" };
			foreach ((string view, string text, string icon) in Pages)
				this.navigationBar.AddItem("nav" + text, text, icon, view);
			this.navigationBar.SelectedItemChanged += navigationBar_SelectedItemChanged;
			this.navigationBar.TitleClick += (s, e) => SelectPage("DashboardView");

			// panelHeader (relay-header): back, title; search, New, notifications and the user on the right.
			this.panelHeader = new Panel { Name = "panelHeader", Dock = DockStyle.Top, Height = 64 };
			this.panelHeader.Look = "surface";
			this.panelHeader.Paint += (s, e) =>
			{
				using Pen pen = new(Rc.Border);
				e.Graphics.DrawLine(pen, 0, this.panelHeader.Height - 1, this.panelHeader.Width, this.panelHeader.Height - 1);
			};

			// buttonMenu: in a phone-wide window, the navigation bar is a drawer this button opens (MainForm.Responsive.cs).
			this.buttonMenu = new RcButton { Name = "buttonMenu", ImageSource = "list", IconSize = 20, AppearanceKey = "icon", Size = new Size(40, 40), AccessibleName = "Menu", ToolTipText = "Menu", Visible = false };
			this.buttonMenu.Click += buttonMenu_Click;

			this.buttonBack = Ui.Button("buttonBack", "Back", "arrow-left", "secondary", buttonBack_Click);
			this.buttonBack.Size = new Size(96, 36);
			this.buttonBack.Visible = false;
			this.buttonBack.ToolTipText = "Back to the list (Alt+B)";

			this.labelTitle = Ui.Label("labelTitle", "Dashboard", "title");
			this.labelTitle.AutoSize = false;
			this.labelTitle.Size = new Size(400, 40);

			this.buttonSearch = new RcButton
			{
				Name = "buttonSearch",
				AppearanceKey = "search",
				ImageSource = "search",
				Text = "Search…",
				ShortcutText = "Ctrl+K",
				TextAlign = ContentAlignment.MiddleLeft,
				Size = new Size(260, 36),
				AccessibleName = "Search",
				ToolTipText = "Search pages, contacts, companies and deals (Ctrl+K)",
			};
			this.buttonSearch.Click += (s, e) => this.commandPalette.Show();

			this.menuNew = new ContextMenuStrip(this.components) { Name = "menuNew" };
			this.menuNew.Items.AddRange(new ToolStripItem[]
			{
				MenuItem("menuNewContact", "New contact...", "person", "Alt+N", menuNewContact_Click),
				MenuItem("menuNewCompany", "New company...", "building", null, menuNewCompany_Click),
				MenuItem("menuNewDeal", "New deal...", "briefcase", null, menuNewDeal_Click),
				MenuItem("menuNewTask", "New task...", "check2-square", "Alt+T", menuNewTask_Click),
				new ToolStripSeparator(),
				MenuItem("menuLogActivity", "Log activity...", "journal-plus", "Alt+L", menuLogActivity_Click),
			});
			this.menuNew.Look = "menu";

			this.buttonNew = Ui.Button("buttonNew", "New", "plus", "primary", buttonNew_Click);
			this.buttonNew.Size = new Size(92, 36);
			this.buttonNew.ToolTipText = "New contact, company, deal or task";

			this.buttonNotifications = new RcButton { Name = "buttonNotifications", ImageSource = "bell", AppearanceKey = "secondary", Size = new Size(56, 36), TextAlign = ContentAlignment.MiddleCenter, AccessibleName = "Notifications" };
			this.buttonNotifications.Click += buttonNotifications_Click;

			this.avatarUser = new Avatar { Name = "avatarUser", Size = new Size(36, 36), AvatarSize = 36, Cursor = Cursors.Hand, Text = "?" };
			this.avatarUser.Click += avatarUser_Click;

			this.menuTheme = MenuItem("menuTheme", "Dark theme", "moon", null, (s, e) => ToggleTheme());
			this.menuUser = new ContextMenuStrip(this.components) { Name = "menuUser" };
			this.menuUser.Items.AddRange(new ToolStripItem[]
			{
				MenuItem("menuUserProfile", "Profile", "person", null, menuUserProfile_Click),
				MenuItem("menuUserSettings", "Settings", "gear", null, (s, e) => SelectPage("SettingsView")),
				this.menuTheme,
				MenuItem("menuAbout", "About Relay...", "info-circle", null, menuAbout_Click),
				new ToolStripSeparator(),
				MenuItem("menuUserSignOut", "Sign out", "box-arrow-right", null, (s, e) => BeginInvoke(SignOut)),
			});
			this.menuUser.Look = "menu";

			this.panelHeader.Controls.AddRange(new Control[] { this.buttonMenu, this.buttonBack, this.labelTitle, this.buttonSearch, this.buttonNew, this.buttonNotifications, this.avatarUser });
			this.panelHeader.Resize += (s, e) => LayoutHeader();

			// panelMain (relay-page): the current page.
			this.panelMain = new Panel { Name = "panelMain", Dock = DockStyle.Fill };
			this.panelMain.Look = "page";

			// commandPalette: Ctrl+K.
			this.commandPalette = new CommandPalette(this.components)
			{
				PlaceholderText = "Search pages, contacts, companies and deals",
				Shortcut = Keys.Control | Keys.K,
				// the results come from QueryChanged (SearchService), not from the commands registered in the palette.
				FilterMode = CommandFilterMode.Server,
				Width = 640,
			};
			this.commandPalette.QueryChanged += commandPalette_QueryChanged;
			this.commandPalette.CommandExecuted += commandPalette_CommandExecuted;

			Name = "MainForm";
			Text = "Relay CRM";
			ClientSize = new Size(1440, 900);
			// Narrower windows (a phone, a tablet, a browser window) get the compact layouts of MainForm.Responsive.cs.
			MinimumSize = new Size(320, 480);
			Font = Rc.Body;
			KeyPreview = true;
			Controls.Add(this.panelMain);
			Controls.Add(this.panelHeader);
			Controls.Add(this.navigationBar);
			this.Look = "page";
			ResumeLayout(false);
			BuildCommands();
			LayoutHeader();
		}

		private static ToolStripMenuItem MenuItem(string name, string text, string icon, string shortcut, System.EventHandler click)
		{
			ToolStripMenuItem item = new(text) { Name = name, Tag = icon, ShortcutKeyDisplayString = shortcut };
			item.Click += click;
			return item;
		}

		// the header: back and title on the left, the tools on the right (Wisej FlexLayoutPanel).
		private void LayoutHeader()
		{
			if (this.panelHeader is null)
				return;

			// A phone-wide window has narrower margins and gaps.
			int h = this.panelHeader.Height, margin = this.buttonMenu.Visible ? 12 : 24, gap = this.buttonMenu.Visible ? 6 : 12, x = margin;
			if (this.buttonMenu.Visible)
			{
				this.buttonMenu.Location = new Point(x - 4, (h - this.buttonMenu.Height) / 2);
				x = this.buttonMenu.Right + 4;
			}

			if (this.buttonBack.Visible)
			{
				this.buttonBack.Location = new Point(x, (h - this.buttonBack.Height) / 2);
				x = this.buttonBack.Right + gap + 4;
			}

			int right = this.panelHeader.Width - margin;
			foreach (Control tool in new Control[] { this.avatarUser, this.buttonNotifications, this.buttonNew, this.buttonSearch })
			{
				tool.Location = new Point(right - tool.Width, (h - tool.Height) / 2);
				right = tool.Left - gap;
			}

			this.labelTitle.Location = new Point(x, (h - this.labelTitle.Height) / 2);
			this.labelTitle.Width = System.Math.Max(40, right - x - gap);
		}
	}
}
