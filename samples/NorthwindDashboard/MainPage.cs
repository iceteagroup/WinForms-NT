///////////////////////////////////////////////////////////////////////////////
//
// (C) 2026 ICE TEA GROUP LLC - ALL RIGHTS RESERVED
//
//
//
// ALL INFORMATION CONTAINED HEREIN IS, AND REMAINS
// THE PROPERTY OF ICE TEA GROUP LLC AND ITS SUPPLIERS, IF ANY.
// THE INTELLECTUAL PROPERTY AND TECHNICAL CONCEPTS CONTAINED
// HEREIN ARE PROPRIETARY TO ICE TEA GROUP LLC AND ITS SUPPLIERS
// AND MAY BE COVERED BY U.S. AND FOREIGN PATENTS, PATENT IN PROCESS, AND
// ARE PROTECTED BY TRADE SECRET OR COPYRIGHT LAW.
//
// DISSEMINATION OF THIS INFORMATION OR REPRODUCTION OF THIS MATERIAL
// IS STRICTLY FORBIDDEN UNLESS PRIOR WRITTEN PERMISSION IS OBTAINED
// FROM ICE TEA GROUP LLC.
//

///////////////////////////////////////////////////////////////////////////////

using System;
using System.Collections.Generic;
using System.Linq;
using NorthwindDashboard.Data;
using NorthwindDashboard.Dialogs;
using NorthwindDashboard.Controls;
using NorthwindDashboard.Views;
using System.Windows.Forms;

namespace NorthwindDashboard
{

	/// <summary>
	/// Application shell with sidebar navigation, the period selector, global search (Ctrl+K) and the dashboard views.
	/// </summary>
	/// <example>
	/// <code>
	/// Application.MainPage = new MainPage();
	/// </code>
	/// </example>
	public partial class MainPage : Form
	{

		#region Constructors

		/// <summary>
		/// Creates the shell and shows the overview.
		/// </summary>
		public MainPage()
		{
			InitializeComponent();

			navigation = new Dictionary<DashboardArea, StyledButton>
			{
				[DashboardArea.Overview] = overviewButton,
				[DashboardArea.Sales] = salesButton,
				[DashboardArea.Orders] = ordersButton,
				[DashboardArea.Fulfillment] = fulfillmentButton,
				[DashboardArea.Products] = productsButton,
				[DashboardArea.Customers] = customersButton,
				[DashboardArea.Team] = teamButton
			};
			foreach (var pair in navigation)
				pair.Value.Tag = pair.Key;

			// Responsive properties of the shell (the Wisej MainPage.resx profiles): the Tablet profile turns the
			// sidebar into an icon rail, the Phone profile hides it behind the menu button.
			responsive = new ResponsiveLayout(this, nameof(MainPage), OnResponsiveProfileChanged);
			Responsive.Update(ClientSize.Width);

			dashboard = new DashboardContext(NorthwindDatabase.Instance);
			dashboard.NavigationRequested += dashboard_NavigationRequested;
			dashboard.PeriodChanged += dashboard_PeriodChanged;

			sourceCaption.Text = "Orders " + DashboardStyle.Date(dashboard.Database.FirstOrderDate) + Environment.NewLine +
				"to " + DashboardStyle.Date(dashboard.AsOf);
			periodSelector.SelectedIndex = (int)dashboard.Period.Kind;

			BuildCommands();
			ShowArea(DashboardArea.Overview);

			// The theme button and a palette command switch between the light and the dark theme of the sample.
			Nw.PaletteChanged += Nw_PaletteChanged;
			UpdateThemeButton();
		}

		#endregion

		#region Methods

		/// <summary>Shows a view (command line and snapshots).</summary>
		public void ShowView(DashboardArea area) => ShowArea(area);

		/// <summary>Clicks the menu button of the Phone profile, which shows the sidebar as a drawer (snapshots).</summary>
		public void OpenMenu() => menuButton_Click(menuButton, EventArgs.Empty);

		/// <summary>The scrim behind the open drawer, or <see langword="null"/> when the drawer is closed (tests).</summary>
		public Control DrawerScrimControl => drawer;

		/// <summary>The current view (snapshots).</summary>
		public ScrollableControl CurrentView => current;

		/// <summary>The area of the current view.</summary>
		public DashboardArea CurrentArea { get; private set; }

		/// <summary>Occurs after another view was shown.</summary>
		public event EventHandler ViewChanged;

		/// <summary>The controls that drive the shell, by name (the browser scenario clicks them).</summary>
		public IEnumerable<(string Name, Control Control)> LayoutTargets()
		{
			foreach (var pair in navigation)
				yield return (pair.Key.ToString(), pair.Value);

			yield return ("menu", menuButton);
			yield return ("search", searchButton);
			yield return ("theme", themeButton);
			yield return ("period", periodSelector);
		}

		/// <summary>Opens the search palette with a query (command line).</summary>
		public void ShowSearch(string query) => commandPalette.Show(query ?? "");

		/// <summary>The details dialog of the most recent order (snapshots).</summary>
		public Form CreateOrderDialog() => new OrderDialog(dashboard, dashboard.Database.Orders[dashboard.Database.Orders.Count - 1]);

		/// <summary>
		///  Shows a state of the screenshot set (<see cref="ShotState"/>): a view, and for <paramref name="dialog"/> the
		///  Orders view with the most recent order selected and its details dialog open over the page (not modal, so that
		///  the caller keeps running; the previous one is closed). Returns the dialog, or <see langword="null"/>.
		/// </summary>
		public Form ShowState(DashboardArea area, bool dialog)
		{
			stateDialog?.Close();
			stateDialog = null;
			ShowArea(dialog ? DashboardArea.Orders : area);
			if (current is OrdersView orders)
				orders.ShowTarget(null);

			if (!dialog)
				return null;

			Order order = SelectLastOrder();
			// Centered on the page's client area: the same place whatever frame the platform gives the page (the Phone
			// profile then makes the dialog cover the page).
			stateDialog = new OrderDialog(dashboard, order) { StartPosition = FormStartPosition.Manual };
			System.Drawing.Rectangle client = RectangleToScreen(ClientRectangle);
			stateDialog.Location = new System.Drawing.Point(client.X + (client.Width - stateDialog.Width) / 2, client.Y + (client.Height - stateDialog.Height) / 2);
			stateDialog.Show(this);
			return stateDialog;
		}

		private Form stateDialog;

		/// <summary>Selects the most recent order (the one of <see cref="CreateOrderDialog"/>) in the Orders view, when it is the current view.</summary>
		public Order SelectLastOrder()
		{
			Order order = dashboard.Database.Orders[dashboard.Database.Orders.Count - 1];
			(current as OrdersView)?.SelectOrder(order);
			return order;
		}

		/// <summary>Draws the client area into <paramref name="bitmap"/> (the --snapshot mode).</summary>
		public void DrawClient(System.Drawing.Bitmap bitmap)
		{
			using var whole = new System.Drawing.Bitmap(Width, Height);
			DrawToBitmap(whole, new System.Drawing.Rectangle(0, 0, Width, Height));
			var client = RectangleToScreen(ClientRectangle);
			using var g = System.Drawing.Graphics.FromImage(bitmap);
			g.DrawImage(whole, -(client.X - Bounds.X), -(client.Y - Bounds.Y));
		}

		#endregion

		#region Implementation

		private readonly DashboardContext dashboard;
		private readonly Dictionary<DashboardArea, StyledButton> navigation;
		private readonly Dictionary<DashboardArea, DashboardView> views = new Dictionary<DashboardArea, DashboardView>();
		private readonly List<PaletteCommand> pageCommands = new List<PaletteCommand>();
		private readonly List<PaletteCommand> periodCommands = new List<PaletteCommand>();
		private readonly List<PaletteCommand> recordCommands = new List<PaletteCommand>();
		private readonly Dictionary<int, PaletteCommand> orderCommands = new Dictionary<int, PaletteCommand>();
		private DashboardView current;
		private readonly ResponsiveLayout responsive;
		private DrawerScrim drawer;

		/// <summary>The client width chooses the client profile (Phone, Tablet or Default), on every resize.</summary>
		protected override void OnResize(EventArgs e)
		{
			base.OnResize(e);
			if (WindowState == FormWindowState.Minimized || responsive is null)
				return;

			if (Responsive.ProfileForWidth(ClientSize.Width) != Responsive.ActiveProfile)
				HideDrawer();

			Responsive.Update(ClientSize.Width);
		}

		/// <summary>
		/// Completes what the responsive properties cannot express.
		/// </summary>
		/// <param name="e">Event data.</param>
		/// <remarks>
		/// The responsive properties set each profile's layout: the Tablet profile turns the sidebar into a 64 px icon
		/// rail, and the Phone profile hides it behind the menu button and moves the period selector and the search
		/// button to a second row. Tooltips name the icons while they have no text, and the command palette narrows to
		/// the screen.
		/// </remarks>
		private void OnResponsiveProfileChanged(ResponsiveProfileChangedEventArgs e)
		{
			bool iconRail = e.IsTablet;
			foreach (var pair in navigation)
				pair.Value.ToolTipText = iconRail ? pair.Key.ToString() : null;

			// CommandPalette.Width accepts 240 to 1600: a page narrower than 264 pixels keeps the narrowest palette.
			commandPalette.Width = e.IsPhone ? Math.Clamp(ClientSize.Width - 24, 240, 640) : 640;
		}

		private void ShowArea(DashboardArea area, object target = null)
		{
			HideDrawer();

			var view = GetView(area);
			foreach (var other in views.Values)
			{
				if (other != view)
					other.Visible = false;
			}

			view.Visible = true;
			bool changed = current != view;
			current = view;
			CurrentArea = area;

			foreach (var pair in navigation)
				pair.Value.AppearanceKey = pair.Key == area ? "nw-nav-active" : "nw-nav";

			UpdateHeader();

			if (target != null)
				view.ShowTarget(target);

			if (changed)
				ViewChanged?.Invoke(this, EventArgs.Empty);
		}

		// Views are created on first use and kept, so selections and scroll positions survive navigation.
		private DashboardView GetView(DashboardArea area)
		{
			if (views.TryGetValue(area, out var view))
				return view;

			view = area switch
			{
				DashboardArea.Sales => new SalesView(),
				DashboardArea.Orders => new OrdersView(),
				DashboardArea.Fulfillment => new FulfillmentView(),
				DashboardArea.Products => new ProductsView(),
				DashboardArea.Customers => new CustomersView(),
				DashboardArea.Team => new TeamView(),
				_ => new OverviewView()
			};

			view.Dock = DockStyle.Fill;
			view.Visible = false;
			contentPanel.Controls.Add(view);
			view.Dashboard = dashboard;
			views.Add(area, view);
			return view;
		}

		private void UpdateHeader()
		{
			var period = dashboard.Period;
			titleLabel.Text = current.Title;
			subtitleLabel.Text = current.UsesPeriod
				? period.Name + " · " + period.RangeText + " · " + period.ComparisonText
				: "Snapshot as of " + DashboardStyle.Date(dashboard.AsOf) + ", the last recorded order date";
			periodSelector.Visible = current.UsesPeriod;
			Text = "Northwind · " + current.Title;
		}

		private void BuildCommands()
		{
			var db = dashboard.Database;
			foreach (var area in Enum.GetValues<DashboardArea>())
			{
				pageCommands.Add(new PaletteCommand
				{
					Text = "Go to " + area,
					Description = AreaDescription(area),
					Category = "Pages",
					Icon = DashboardStyle.AreaIcon(area),
					Tag = area
				});
			}

			themeCommand = new PaletteCommand
			{
				Description = "Switch between the light and the dark theme",
				Category = "Appearance",
				Keywords = "theme dark light mode night appearance",
				Tag = ThemeCommandTag
			};
			UpdateThemeCommand();
			pageCommands.Add(themeCommand);

			foreach (var kind in Enum.GetValues<PeriodKind>())
			{
				var period = DashboardPeriod.Create(kind, db.AsOfDate, db.FirstOrderDate);
				periodCommands.Add(new PaletteCommand
				{
					Text = "Show " + period.Name.ToLowerInvariant(),
					Description = period.RangeText,
					Category = "Reporting period",
					Icon = DashboardStyle.Icon("calendar"),
					Keywords = "period range date filter",
					Tag = kind
				});
			}

			recordCommands.AddRange(db.Customers.Select(c => new PaletteCommand
			{
				Text = c.Company,
				Description = c.Contact + " · " + c.Place,
				Category = "Customers",
				Icon = DashboardStyle.Icon("customers"),
				Keywords = c.Id + " " + c.ContactTitle,
				Tag = c
			}));

			recordCommands.AddRange(db.Products.Select(p => new PaletteCommand
			{
				Text = p.Name,
				Description = p.Category.Name + " · " + p.Supplier.Company + " · " + DashboardStyle.MoneyCents(p.UnitPrice),
				Category = "Products",
				Icon = DashboardStyle.Icon("products"),
				Keywords = p.QuantityPerUnit,
				Tag = p
			}));

			recordCommands.AddRange(db.Employees.Select(e => new PaletteCommand
			{
				Text = e.FullName,
				Description = e.Title + " · " + e.City,
				Category = "Team",
				Icon = DashboardStyle.Icon("team"),
				Tag = e
			}));
		}

		// Server-side search: every word must match; numbers also find orders by number.
		private IEnumerable<PaletteCommand> Search(string query)
		{
			var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			bool Matches(PaletteCommand command) => words.All(word =>
				(command.Text + " " + command.Description + " " + command.Keywords).Contains(word, StringComparison.CurrentCultureIgnoreCase));

			foreach (var command in pageCommands.Where(Matches).Concat(periodCommands.Where(Matches)))
				yield return command;

			foreach (var group in recordCommands.Where(Matches).GroupBy(c => c.Category))
			{
				foreach (var command in group.Take(6))
					yield return command;
			}

			string number = query.TrimStart('#');
			if (number.Length >= 2 && number.All(char.IsDigit))
			{
				foreach (var order in dashboard.Database.Orders.Where(o => o.Id.ToString().StartsWith(number, StringComparison.Ordinal)).Take(6))
					yield return OrderCommand(order);
			}
		}

		// Reuses command objects so recent history recognizes the same order.
		private PaletteCommand OrderCommand(Order order)
		{
			if (!orderCommands.TryGetValue(order.Id, out var command))
			{
				command = new PaletteCommand
				{
					Text = "Order " + order.Number,
					Description = order.Customer.Company + " · " + DashboardStyle.Date(order.OrderDate) + " · " + DashboardStyle.MoneyCents(order.Subtotal),
					Category = "Orders",
					Icon = DashboardStyle.Icon("orders"),
					Tag = order
				};
				orderCommands.Add(order.Id, command);
			}

			return command;
		}

		private static string AreaDescription(DashboardArea area) => area switch
		{
			DashboardArea.Sales => "Revenue by category, country and product",
			DashboardArea.Orders => "Search and filter every order",
			DashboardArea.Fulfillment => "Open orders, delivery calendar and lead times",
			DashboardArea.Products => "Catalog, stock levels and reorder suggestions",
			DashboardArea.Customers => "Customer map and account history",
			DashboardArea.Team => "Organization chart and sales performance",
			_ => "Headline metrics and recent activity"
		};

		private void navButton_Click(object sender, EventArgs e) => ShowArea((DashboardArea)((StyledButton)sender).Tag);

		// The Phone profile hides the sidebar and shows the menu button, which shows the sidebar over the page (a
		// drawer) until an area is chosen or the page is touched outside it. A scrim dims the page behind the drawer
		// and closes it when tapped (Material navigation drawer).
		private void menuButton_Click(object sender, EventArgs e)
		{
			if (drawer is not null)
			{
				HideDrawer();
				return;
			}

			sidebar.Dock = DockStyle.None;
			sidebar.Bounds = new System.Drawing.Rectangle(0, 0, 232, ClientSize.Height);
			drawer = new DrawerScrim
			{
				Bounds = ClientRectangle,
				Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
			};
			drawer.MouseDown += (s, e) => BeginInvoke(HideDrawer);
			Controls.Add(drawer);
			drawer.BringToFront();
			sidebar.Visible = true;
			sidebar.BringToFront();
		}

		private void HideDrawer()
		{
			if (drawer is null)
				return;

			DrawerScrim scrim = drawer;
			drawer = null;
			Controls.Remove(scrim);
			scrim.Dispose();

			// Back in the dock order (docked first, under the top bar), hidden again by the Phone profile.
			sidebar.Visible = false;
			sidebar.Dock = DockStyle.Left;
			sidebar.SendToBack();
		}

		// The scrim of the drawer: a translucent layer over the page, under the sidebar. A press on it closes the drawer
		// (and is consumed: the page behind does not get it).
		private sealed class DrawerScrim : Control
		{
			public DrawerScrim()
			{
				SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
				SetStyle(ControlStyles.Selectable, false);
				BackColor = System.Drawing.Color.FromArgb(0x66, 0, 0, 0);
				TabStop = false;
			}
		}

		private void periodSelector_SelectionChanged(object sender, EventArgs e)
		{
			if (dashboard != null && periodSelector.SelectedIndex >= 0)
				dashboard.SetPeriod((PeriodKind)periodSelector.SelectedIndex);
		}

		private void searchButton_Click(object sender, EventArgs e) => commandPalette.Show();

		private const string ThemeCommandTag = "theme";
		private PaletteCommand themeCommand;

		private void themeButton_Click(object sender, EventArgs e) => Nw.ToggleTheme();

		private void UpdateThemeButton()
		{
			string text = Nw.IsDark ? "Light theme" : "Dark theme";
			themeButton.ImageSource = DashboardStyle.Icon(Nw.IsDark ? "sun" : "moon");
			themeButton.ToolTipText = text;
			themeButton.AccessibleName = text;
		}

		private void UpdateThemeCommand()
		{
			themeCommand.Text = Nw.IsDark ? "Use the light theme" : "Use the dark theme";
			themeCommand.Icon = DashboardStyle.Icon(Nw.IsDark ? "sun" : "moon");
		}

		// The shell colors changed (Nw.UseTheme): every control that keeps a color of the palette takes it again; the
		// theme change that follows repaints the windows.
		private void Nw_PaletteChanged(object sender, EventArgs e)
		{
			UpdateThemeButton();
			UpdateThemeCommand();
			ApplyPalette(this);
			foreach (var view in views.Values)
			{
				if (view.Parent is null)
					ApplyPalette(view);
			}
		}

		/// <summary>Applies the shell colors of <see cref="Nw"/> again to <paramref name="root"/> and its children.</summary>
		public static void ApplyPalette(Control root)
		{
			switch (root)
			{
				case CardPanel card:
					if (card.AppearanceKey is string cardKey)
						card.AppearanceKey = cardKey;
					break;

				case DataGridView grid:
					NwGrid.ApplyColors(grid);
					break;

				default:
					if (root.AppearanceKey is string key)
						root.AppearanceKey = key;
					break;
			}

			foreach (Control child in root.Controls)
				ApplyPalette(child);
		}

		private void userAvatar_Click(object sender, EventArgs e) =>
			ShowArea(DashboardArea.Team, dashboard.Database.Employees.First(emp => emp.ReportsTo == null));

		private void commandPalette_QueryChanged(object sender, CommandQueryEventArgs e)
		{
			string query = e.Query.Trim();
			e.Results = query.Length == 0 ? pageCommands.Concat(periodCommands).ToArray() : Search(query).ToArray();
		}

		private void commandPalette_CommandExecuted(object sender, CommandEventArgs e)
		{
			switch (e.Command.Tag)
			{
				case DashboardArea area:
					ShowArea(area);
					break;

				case PeriodKind kind:
					periodSelector.SelectedIndex = (int)kind;
					break;

				case Customer customer:
					ShowArea(DashboardArea.Customers, customer);
					break;

				case Product product:
					ShowArea(DashboardArea.Products, product);
					break;

				case Employee employee:
					ShowArea(DashboardArea.Team, employee);
					break;

				case Order order:
					OrderDialog.ShowOrder(dashboard, order);
					break;

				case ThemeCommandTag:
					Nw.ToggleTheme();
					break;
			}
		}

		private void dashboard_NavigationRequested(object sender, NavigationRequestEventArgs e) => ShowArea(e.Area, e.Target);

		private void dashboard_PeriodChanged(object sender, EventArgs e)
		{
			if (periodSelector.SelectedIndex != (int)dashboard.Period.Kind)
				periodSelector.SelectedIndex = (int)dashboard.Period.Kind;

			UpdateHeader();
		}

		#endregion

	}
}
