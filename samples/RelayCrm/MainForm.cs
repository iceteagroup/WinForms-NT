// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Windows.Forms.Automation;
using RelayCrm.Controls;
using RelayCrm.Dialogs;
using RelayCrm.Services;
using RelayCrm.Views;

namespace RelayCrm
{
	/// <summary>
	///  The main window: the navigation bar on the left, the header with the page title, the search box (Ctrl+K
	///  command palette), the New menu, the notifications and the user menu, and the current page.
	/// </summary>
	/// <remarks>
	///  As the main form of the Wisej app (step 2 of its migration): the menu bar, toolbar, page tree and status bar of
	///  the WinForms window are the navigation bar, a header and the command palette; status messages are toasts
	///  (<see cref="Notify"/>) and the overdue counter is the badge of Tasks. The keyboard shortcuts of the WinForms app
	///  (Ctrl+N, Ctrl+T, Ctrl+L, F5, Ctrl+1…8) work, and the Alt ones of the Wisej app (Alt+N, Alt+T, Alt+L, Alt+B,
	///  Alt+R, Alt+1…8) too.
	/// </remarks>
	public partial class MainForm : Form
	{
		/// <summary>The pages in the order of the navigation bar: view name, text, icon.</summary>
		public static readonly (string View, string Text, string Icon)[] Pages =
		{
			("DashboardView", "Dashboard", "speedometer2"),
			("ContactsView", "Contacts", "person"),
			("CompaniesView", "Companies", "building"),
			("DealsView", "Deals", "briefcase"),
			("ActivitiesView", "Activities", "calendar-event"),
			("TasksView", "Tasks", "check2-square"),
			("ReportsView", "Reports", "bar-chart"),
			("SettingsView", "Settings", "gear"),
		};

		private readonly StartOptions options;

		// the list page a detail page was opened from, to go back to it with its filters.
		private Control listView;

		public MainForm()
			: this(null)
		{
		}

		public MainForm(StartOptions options)
		{
			this.options = options ?? new StartOptions();
			Instance = this;
			InitializeComponent();
			CurrentUser.Changed += CurrentUser_Changed;
			Rc.PaletteChanged += Rc_PaletteChanged;
		}

		/// <summary>The main window of the application.</summary>
		public static MainForm Instance { get; private set; }

		/// <summary>The page or detail page shown in the content area.</summary>
		public Control CurrentView => this.panelMain.Controls.Count > 0 ? this.panelMain.Controls[0] : null;

		/// <summary>The name of the selected page of the navigation bar ("DashboardView"...).</summary>
		public string CurrentPage => this.navigationBar.SelectedItem?.Tag as string;

		/// <summary>The command palette (Ctrl+K).</summary>
		public CommandPalette CommandPalette => this.commandPalette;

		protected override void OnLoad(EventArgs e)
		{
			base.OnLoad(e);
			ApplyWidthClass();
			UpdateUser();
			RefreshBadges();
			if (CurrentView is null)
				SelectPage(string.IsNullOrEmpty(this.options.Page) ? "DashboardView" : this.options.Page);
		}

		protected override void OnShown(EventArgs e)
		{
			base.OnShown(e);
			// development switches: open a record directly.
			if (this.options.ContactId != null)
				Navigator.OpenContact(this.options.ContactId.Value);
			if (this.options.CompanyId != null)
				Navigator.OpenCompany(this.options.CompanyId.Value);
			if (this.options.DealId != null)
				BeginInvoke(() => Navigator.OpenDeal(this.options.DealId.Value));
		}

		protected override void OnFormClosed(FormClosedEventArgs e)
		{
			CurrentUser.Changed -= CurrentUser_Changed;
			Rc.PaletteChanged -= Rc_PaletteChanged;
			if (Instance == this)
				Instance = null;
			base.OnFormClosed(e);
		}

		#region Navigation

		/// <summary>Selects the navigation item of a page and returns the view it shows.</summary>
		[AutomationAction("Shows a page: DashboardView, ContactsView, CompaniesView, DealsView, ActivitiesView, TasksView, ReportsView or SettingsView.")]
		public Control SelectPage(string viewName)
		{
			RcButton item = this.navigationBar.Find(viewName);
			if (item == null)
				return null;

			if (this.navigationBar.SelectedItem == item)
				ShowView(viewName);
			else
				this.navigationBar.SelectedItem = item;

			return CurrentView;
		}

		/// <summary>Shows a detail page (a contact, a company) in place of the list it belongs to.</summary>
		public void ShowDetail(Control detail, string listViewName)
		{
			RcButton item = this.navigationBar.Find(listViewName);
			if (item != null && this.navigationBar.SelectedItem != item)
			{
				// coming from another page: select the list's item without loading the list.
				this.navigationBar.SelectedItemChanged -= navigationBar_SelectedItemChanged;
				this.navigationBar.SelectedItem = item;
				this.navigationBar.SelectedItemChanged += navigationBar_SelectedItemChanged;
				UpdateTitle(item);
				this.listView?.Dispose();
				this.listView = null;
			}
			else if (CurrentView != null && this.listView == null)
			{
				this.listView = CurrentView;
				this.panelMain.Controls.Remove(this.listView);
			}

			ClearContent();
			Mount(detail);
		}

		/// <summary>Returns from a detail page to its list.</summary>
		[AutomationAction("Goes back from a contact or company page to the list it was opened from (the Back button).")]
		public void GoBack()
		{
			if (this.listView != null)
			{
				Control list = this.listView;
				this.listView = null;
				ClearContent();
				Mount(list);
				(list as IRefreshable)?.RefreshData();
			}
			else if (this.navigationBar.SelectedItem != null)
			{
				ShowView((string)this.navigationBar.SelectedItem.Tag);
			}
		}

		/// <summary>Shows the dashboard again with fresh data (after the demo data was reset).</summary>
		public void Reload()
		{
			this.listView?.Dispose();
			this.listView = null;
			UpdateUser();
			RefreshBadges();
			BuildCommands();
			SelectPage("DashboardView");
		}

		private void ShowView(string viewName)
		{
			this.listView?.Dispose();
			this.listView = null;
			ClearContent();
			Control view = CreateView(viewName);
			if (view != null)
				Mount(view);
		}

		/// <summary>A new page by its view name (the Wisej app creates it from the type name).</summary>
		public static Control CreateView(string viewName) => viewName switch
		{
			"DashboardView" => new DashboardView(),
			"ContactsView" => new ContactsView(),
			"CompaniesView" => new CompaniesView(),
			"DealsView" => new DealsView(),
			"ActivitiesView" => new ActivitiesView(),
			"TasksView" => new TasksView(),
			"ReportsView" => new ReportsView(),
			"SettingsView" => new SettingsView(),
			_ => null
		};

		private void ClearContent()
		{
			while (this.panelMain.Controls.Count > 0)
			{
				Control child = this.panelMain.Controls[0];
				this.panelMain.Controls.Remove(child);
				if (child != this.listView)
					child.Dispose();
			}
		}

		private void Mount(Control view)
		{
			view.Dock = DockStyle.Fill;
			this.panelMain.Controls.Add(view);
			view.Focus();
			this.buttonBack.Visible = this.listView != null;
			LayoutHeader();
		}

		private void UpdateTitle(RcButton item)
		{
			this.labelTitle.Text = item.Text;
			Text = "Relay CRM - " + item.Text;
		}

		#endregion

		#region User and badges

		/// <summary>Updates the overdue tasks badge of the navigation bar and the notifications button.</summary>
		public void RefreshBadges()
		{
			if (!CurrentUser.IsSignedIn)
				return;

			int overdue = 0;
			Notify.Try(() => overdue = TaskService.OverdueCount(CurrentUser.Id), "Loading the overdue tasks");
			this.navigationBar.Find("TasksView").InfoText = overdue > 0 ? overdue.ToString(Fmt.Culture) : null;
			this.buttonNotifications.Text = overdue > 0 ? overdue.ToString(Fmt.Culture) : "";
			this.buttonNotifications.ToolTipText = overdue > 0 ? overdue + " overdue tasks" : "No new notifications";
		}

		private void UpdateUser()
		{
			if (!CurrentUser.IsSignedIn)
				return;

			UserItem user = null;
			Notify.Try(() => user = LookupService.User(CurrentUser.Id), "Loading the user");
			this.avatarUser.Text = CurrentUser.Initials;
			this.avatarUser.Image = Avatars.Picture(CurrentUser.Name, user?.AvatarColor);
			this.avatarUser.AccessibleName = CurrentUser.Name + " · " + CurrentUser.Role;
			this.toolTip.SetToolTip(this.avatarUser, CurrentUser.Name + " · " + CurrentUser.Role + "\n" + CurrentUser.Email);
		}

		private void CurrentUser_Changed(object sender, EventArgs e)
		{
			if (CurrentUser.IsSignedIn)
				UpdateUser();
		}

		private void SignOut()
		{
			Hide();
			CurrentUser.SignOut();
			if (!SignInDialog.SignIn())
			{
				Close();
				return;
			}

			Reload();
			Show();
		}

		#endregion

		#region Theme

		/// <summary>Switches between the light and the dark theme.</summary>
		[AutomationAction("Switches between the light and the dark theme of the application.")]
		public void ToggleTheme() => Rc.ToggleTheme();

		// the shell colors changed: every control that keeps a color of the palette takes it again.
		private void Rc_PaletteChanged(object sender, EventArgs e)
		{
			ApplyPalette(this);
			if (this.listView != null)
				ApplyPalette(this.listView);
			this.menuTheme.Text = Rc.IsDark ? "Light theme" : "Dark theme";
			BuildCommands();
		}

		/// <summary>Applies the colors of the theme again to a control tree (the style keys, the navigation bar).</summary>
		public static void ApplyPalette(Control root)
		{
			Styles.Restyle(root);
			foreach (NavigationBar bar in Descendants(root).OfType<NavigationBar>())
				bar.ApplyColors();
			foreach (IThemed themed in Descendants(root).OfType<IThemed>())
				themed.ApplyTheme();
			root.Invalidate(true);
		}

		private static IEnumerable<Control> Descendants(Control root)
		{
			yield return root;
			foreach (Control child in root.Controls)
			{
				foreach (Control descendant in Descendants(child))
					yield return descendant;
			}
		}

		#endregion

		#region Search (command palette)

		private List<PaletteCommand> commands = new List<PaletteCommand>();

		// the commands shown before typing: the pages, the New commands and the theme.
		private void BuildCommands()
		{
			this.commands = new List<PaletteCommand>();
			foreach ((string view, string text, string icon) in Pages)
				this.commands.Add(new PaletteCommand { Text = text, Description = "Go to page", Category = "Pages", Icon = Glyphs.Uri(icon, 16), Tag = new SearchResult { Kind = SearchKind.Page, Target = view, Text = text } });

			this.commands.Add(new PaletteCommand { Text = "New contact", Description = "Alt+N", Category = "Actions", Icon = Glyphs.Uri("person-plus", 16), Tag = "new-contact" });
			this.commands.Add(new PaletteCommand { Text = "New deal", Category = "Actions", Icon = Glyphs.Uri("briefcase", 16), Tag = "new-deal" });
			this.commands.Add(new PaletteCommand { Text = "New task", Description = "Alt+T", Category = "Actions", Icon = Glyphs.Uri("check2-square", 16), Tag = "new-task" });
			this.commands.Add(new PaletteCommand { Text = "Log activity", Description = "Alt+L", Category = "Actions", Icon = Glyphs.Uri("journal-plus", 16), Tag = "log-activity" });
			this.commands.Add(new PaletteCommand { Text = Rc.IsDark ? "Use the light theme" : "Use the dark theme", Category = "Appearance", Keywords = "theme dark light mode night", Icon = Glyphs.Uri(Rc.IsDark ? "sun" : "moon", 16), Tag = "theme" });
		}

		/// <summary>Opens the command palette (Ctrl+K) with a query.</summary>
		[AutomationAction("Opens the search palette (Ctrl+K) with a query: pages, contacts, companies and deals.")]
		public void ShowSearch(string query) => this.commandPalette.Show(query ?? "");

		private void commandPalette_QueryChanged(object sender, CommandQueryEventArgs e)
		{
			string query = e.Query?.Trim() ?? "";
			if (query.Length == 0)
			{
				e.Results = this.commands.ToArray();
				return;
			}

			List<SearchResult> found = new();
			Notify.Try(() => found = SearchService.Search(query, 40), "Searching");
			e.Results = found.Select(r => new PaletteCommand
			{
				Text = r.Text,
				Description = r.Description,
				Icon = Glyphs.Uri(r.Icon, 16),
				Category = r.Kind == SearchKind.Page ? "Pages" : r.Kind == SearchKind.Company ? "Companies" : r.Kind + "s",
				Tag = r,
			}).Concat(this.commands.Where(c => c.Tag is string && (c.Text + " " + c.Keywords).Contains(query, StringComparison.OrdinalIgnoreCase))).ToArray();
		}

		private void commandPalette_CommandExecuted(object sender, CommandEventArgs e)
		{
			switch (e.Command?.Tag)
			{
				case SearchResult result:
					switch (result.Kind)
					{
						case SearchKind.Page: Navigator.ShowPage(result.Target); break;
						case SearchKind.Contact: Navigator.OpenContact(result.Id); break;
						case SearchKind.Company: Navigator.OpenCompany(result.Id); break;
						case SearchKind.Deal: BeginInvoke(() => RefreshAfter(Navigator.OpenDeal(result.Id))); break;
					}

					break;

				case "new-contact": BeginInvoke(() => menuNewContact_Click(this, EventArgs.Empty)); break;
				case "new-deal": BeginInvoke(() => menuNewDeal_Click(this, EventArgs.Empty)); break;
				case "new-task": BeginInvoke(() => menuNewTask_Click(this, EventArgs.Empty)); break;
				case "log-activity": BeginInvoke(() => menuLogActivity_Click(this, EventArgs.Empty)); break;
				case "theme": ToggleTheme(); break;
			}
		}

		#endregion

		#region Handlers

		// reloads the current page after a dialog changed data.
		private void RefreshAfter(bool changed)
		{
			if (changed && CurrentView is IRefreshable refreshable)
				refreshable.RefreshData();
			if (changed)
				RefreshBadges();
		}

		private void navigationBar_SelectedItemChanged(object sender, EventArgs e)
		{
			RcButton item = this.navigationBar.SelectedItem;
			HideMenu();
			if (item == null)
				return;

			ShowView((string)item.Tag);
			UpdateTitle(item);
		}

		private void buttonBack_Click(object sender, EventArgs e)
		{
			if (this.listView != null)
				GoBack();
		}

		private void RefreshPage()
		{
			if (CurrentView is IRefreshable refreshable)
			{
				refreshable.RefreshData();
				RefreshBadges();
				Notify.Info("Refreshed.");
			}
		}

		protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
		{
			switch (keyData)
			{
				case Keys.Alt | Keys.N:
				case Keys.Control | Keys.N:
					menuNewContact_Click(this, EventArgs.Empty);
					return true;
				case Keys.Alt | Keys.T:
				case Keys.Control | Keys.T:
					menuNewTask_Click(this, EventArgs.Empty);
					return true;
				case Keys.Alt | Keys.L:
				case Keys.Control | Keys.L:
					menuLogActivity_Click(this, EventArgs.Empty);
					return true;
				case Keys.Alt | Keys.B:
				case Keys.Alt | Keys.Left:
					buttonBack_Click(this, EventArgs.Empty);
					return true;
				case Keys.Alt | Keys.R:
				case Keys.F5:
					RefreshPage();
					return true;
				case Keys.Escape when IsMenuOpen:
					HideMenu();
					return true;
			}

			// Alt+1 ... Alt+8 (Ctrl+1 ... Ctrl+8 in the WinForms app): the pages in the order of the navigation bar.
			Keys modifiers = keyData & Keys.Modifiers;
			int index = (int)(keyData & Keys.KeyCode) - (int)Keys.D1;
			if ((modifiers == Keys.Alt || modifiers == Keys.Control) && index >= 0 && index < Pages.Length)
			{
				SelectPage(Pages[index].View);
				return true;
			}

			return base.ProcessCmdKey(ref msg, keyData);
		}

		private void menuNewContact_Click(object sender, EventArgs e) => RefreshAfter(ContactEditDialog.Edit(null));

		private void menuNewCompany_Click(object sender, EventArgs e) => RefreshAfter(CompanyEditDialog.Edit(null));

		private void menuNewDeal_Click(object sender, EventArgs e) => RefreshAfter(DealEditDialog.Edit(null));

		private void menuNewTask_Click(object sender, EventArgs e) => RefreshAfter(TaskEditDialog.Edit(null));

		private void menuLogActivity_Click(object sender, EventArgs e) => RefreshAfter(LogActivityDialog.Show());

		private void buttonNew_Click(object sender, EventArgs e) =>
			this.menuNew.Show(this.buttonNew, new Point(this.buttonNew.Width - this.menuNew.Width, this.buttonNew.Height + 4));

		private void avatarUser_Click(object sender, EventArgs e) =>
			this.menuUser.Show(this.avatarUser, new Point(this.avatarUser.Width - this.menuUser.Width, this.avatarUser.Height + 4));

		private void menuUserProfile_Click(object sender, EventArgs e) => (Navigator.ShowPage("SettingsView") as SettingsView)?.ShowProfile();

		private void menuAbout_Click(object sender, EventArgs e) =>
			MessageBox.Show(this,
				"Relay CRM\n\nThe Relay sample CRM of Windows Forms and Wisej.NET 4.2, rebuilt with WinForms-NT and its modern controls.\n"
				+ "Data: in memory (the demo data of RelayCrm.Core).\n\nAll names and companies are fictional.",
				"About Relay", MessageBoxButtons.OK, MessageBoxIcon.Information);

		private void buttonNotifications_Click(object sender, EventArgs e)
		{
			int overdue = 0;
			if (!Notify.Try(() => overdue = TaskService.OverdueCount(CurrentUser.Id), "Loading the notifications"))
				return;

			if (overdue == 0)
			{
				Notify.Info("No new notifications.");
				return;
			}

			DialogResult answer = MessageBox.Show(this,
				$"You have {overdue} overdue task{(overdue == 1 ? "" : "s")}.\n\nOpen your tasks now?",
				"Notifications", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
			if (answer == DialogResult.Yes)
				Navigator.ShowPage("TasksView");
		}

		#endregion
	}

	/// <summary>A control with colors of its own that it sets again after the theme changed.</summary>
	public interface IThemed
	{
		void ApplyTheme();
	}
}
